using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClinicManagement.AI.RagEval;

internal static class RecallExperiment
{
    private const string Digest = "9D2F70ED0B9F5B66E4A653AABF03DA02770B66222DB56A36118C308DB47727BD";
    private sealed record Item(string Question, string? DocId, string? ExpectedDocId, string? Split, string? Type);
    private sealed record Observation(int Id, string Mode, bool Gate, double GateMs, double Ms,
        string[] Docs, double? Evidence, string[] Chunks, double[] Scores);

    private static Item[] Read(string set)
    {
        var suffix = set switch { "v1" => "", "v2" => "-v2", "tune" or "check" => "-v3", _ => throw new ArgumentException() };
        var path = Path.Combine(AppContext.BaseDirectory, "AI", "Knowledge", "Eval", $"rag-dev-questions{suffix}.json");
        var json = File.ReadAllText(path).ReplaceLineEndings("\n");
        if (suffix == "-v3" && Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))) != Digest)
            throw new InvalidDataException("Dev v3 changed.");
        return JsonSerializer.Deserialize<Item[]>(json, JsonSerializerOptions.Web)!;
    }

    public static async Task RunAsync(string[] args)
    {
        if (args is ["sample", var input, var output])
        {
            await SampleAsync(input, output);
            return;
        }
        var set = args[0];
        var items = Read(set);
        if (set != "tune" && args[2] != "Dense") throw new ArgumentException("Locked selection: Dense");
        var modes = set == "tune" ? Enum.GetValues<RetrievalMode>() :
            [RetrievalMode.Legacy, Enum.Parse<RetrievalMode>(args[2])];
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        var classifier = new VietnameseIntentClassifier();
        classifier.Classify("Chuẩn bị trước khi khám?", new IntentClassificationContext());
        var catalog = new MarkdownKnowledgeCatalog();
        using var file = new StreamWriter(File.Open(args[1], FileMode.CreateNew)) { AutoFlush = true };
        var engines = new List<ClinicKnowledgeRetriever>();
        try
        {
            foreach (var mode in modes)
            {
                var settings = new OllamaOptions { IsEnabled = true, RetrievalMode = mode };
                if (set == "tune") settings.MinEvidence = 0;
                var options = Options.Create(settings);
                var engine = new ClinicKnowledgeRetriever(catalog, new OllamaKnowledgeClient(http, options),
                    options, new EvaluationEnvironment(), NullLogger<ClinicKnowledgeRetriever>.Instance);
                engines.Add(engine);
                await engine.BuildEmbeddingsAsync();
                if (!engine.EmbeddingsReady || !(await engine.RetrieveAsync("Đi khám lần đầu cần chuẩn bị gì?")).HybridUsed)
                    throw new InvalidOperationException("Missing local embeddings");
            }
            for (var id = 0; id < items.Length; id++)
            {
                if (items[id].Split is { } split && split != set) continue;
                var text = items[id].Question;
                for (var j = 0; j < modes.Length; j++)
                {
                    var index = (j + id) % modes.Length;
                    var mode = modes[index];
                    var clock = Stopwatch.StartNew();
                    var intent = classifier.Classify(text, new IntentClassificationContext());
                    var safety = new AiSafetyGuard().Inspect(text);
                    var gate = !safety.IsEmergency && !safety.IsPromptInjection &&
                        !AiMedicalScopeGuard.IsPrescriptionRequest(text) &&
                        KnowledgeQuestionPolicy.IsCandidate(text, intent.Intent, false, intent);
                    var gateMs = clock.Elapsed.TotalMilliseconds;
                    clock.Restart();
                    var result = await engines[index].RetrieveAsync(text);
                    var ms = clock.Elapsed.TotalMilliseconds;
                    if (!result.HybridUsed && (mode != RetrievalMode.Legacy || result.EmbeddingWasCalled))
                        throw new InvalidOperationException($"Unexpected fallback {id} {mode}");
                    var hits = result.Hits;
                    file.WriteLine(JsonSerializer.Serialize(new Observation(id, mode.ToString(), gate, gateMs, ms,
                        hits.Select(h => h.Chunk.Source.DocId).Distinct().ToArray(), result.Evidence,
                        hits.Select(h => h.Chunk.Id).ToArray(), hits.Select(h => h.Score).ToArray())));
                }
            }
        }
        finally { foreach (var engine in engines) engine.Dispose(); }
    }

    private sealed class Snapshot : IClinicKnowledgeRetriever
    {
        public KnowledgeRetrieval Result { get; set; } = new([]);
        public Task<KnowledgeRetrieval> RetrieveAsync(string question, CancellationToken ct = default) =>
            Task.FromResult(Result);
    }

    private static async Task SampleAsync(string input, string output)
    {
        var items = Read("check");
        var chunks = new MarkdownKnowledgeCatalog().Chunks.ToDictionary(c => c.Id);
        var rows = File.ReadLines(input).Select(line => JsonSerializer.Deserialize<Observation>(line)!).ToLookup(r => r.Id);
        var ids = Enumerable.Range(0, items.Length).Where(i => items[i].Split == "check").ToArray();
        new Random(597797).Shuffle(ids);
        var snapshot = new Snapshot();
        using var runtime = await BlindAnswerRuntime.CreateAsync(retriever: snapshot);
        using var file = new StreamWriter(File.Open(output, FileMode.CreateNew)) { AutoFlush = true };
        foreach (var id in ids.Take(20))
        {
            var question = items[id].Question;
            file.WriteLine($"## {id + 1}. {question}\n");
            foreach (var row in rows[id].OrderBy(r => r.Mode != "Legacy"))
            {
                snapshot.Result = new(row.Chunks.Select((key, i) => new KnowledgeHit(chunks[key], row.Scores[i])).ToArray());
                var reply = await runtime.AnswerAsync(question, true);
                file.WriteLine($"### {row.Mode} · {reply.ExecutionMode} · {reply.DialogueOutcome ?? "—"}\n\n{reply.Message}\n");
            }
        }
    }
}
