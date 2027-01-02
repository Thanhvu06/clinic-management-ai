using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClinicManagement.Application.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

public sealed class ClinicKnowledgeRetriever(MarkdownKnowledgeCatalog catalog, OllamaKnowledgeClient ollama,
    IOptions<OllamaOptions> options, IHostEnvironment environment, ILogger<ClinicKnowledgeRetriever> logger)
    : BackgroundService, IClinicSemanticKnowledgeRetriever
{
    // The intent fallback requires stronger evidence than the normal hybrid reranker (0.20).
    // Fresh clinic paraphrases exceeded 0.60; six fresh far-out-of-scope controls stayed below 0.42.
    public const double SemanticIntentGateMinCosine = 0.55;
    private readonly Bm25KnowledgeIndex _bm25 = new(catalog.Chunks);
    private float[][]? _embeddings;
    public bool EmbeddingsReady => Volatile.Read(ref _embeddings) is not null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        if (!options.Value.IsEnabled) return;
        while (!stoppingToken.IsCancellationRequested && !EmbeddingsReady)
        {
            try { await BuildEmbeddingsAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { logger.LogWarning("RAG embedding cache unavailable; lexical retrieval remains available."); }
            if (!EmbeddingsReady) await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
        if (EmbeddingsReady && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                var warmup = await ollama.WarmChatModelAsync(stoppingToken);
                if (warmup.Value is null) logger.LogWarning("RAG chat model warm-up failed; extractive answers remain available.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }
    }

    public async Task BuildEmbeddingsAsync(CancellationToken ct = default)
    {
        if (!options.Value.IsEnabled || catalog.Chunks.Count == 0) return;
        var content = catalog.Chunks.Select(c => c.Source.Title + " — " + c.Source.Heading + "\n" + c.Text).ToArray();
        var mode = options.Value.RetrievalMode;
        if (mode == RetrievalMode.HybridFolded)
            content = [.. content, .. content.Select(text => KnowledgeText.Normalize(text))];
        var version = mode == RetrievalMode.Legacy ? "rag-v1" : $"rag-v2-{mode}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            version + "|" + options.Value.EmbeddingModel + "|" + string.Join('\n', content))));
        var directory = Path.Combine(environment.ContentRootPath, "App_Data", "rag");
        var path = Path.Combine(directory, hash + ".json");
        try
        {
            if (File.Exists(path))
            {
                var cached = JsonSerializer.Deserialize<float[][]>(await File.ReadAllTextAsync(path, ct));
                if (ValidVectors(cached, content.Length)) { Volatile.Write(ref _embeddings, cached); return; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { logger.LogWarning("RAG cache could not be read; rebuilding public document embeddings."); }
        if (!await ollama.IsAvailableAsync(ct)) return;
        var vectors = new List<float[]>();
        foreach (var batch in content.Chunk(2))
        {
            var result = await ollama.EmbedAsync(batch, ct);
            if (!ValidVectors(result.Value, batch.Length)) return;
            vectors.AddRange(result.Value!);
        }
        if (!ValidVectors(vectors.ToArray(), content.Length)) return;
        Volatile.Write(ref _embeddings, vectors.ToArray());
        try
        {
            Directory.CreateDirectory(directory);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(vectors), ct);
            File.Move(temporary, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { logger.LogWarning("RAG cache could not be saved; using the in-memory index."); }
    }

    public async Task<KnowledgeRetrieval> RetrieveAsync(string question, CancellationToken ct = default)
    {
        var maskedQuestion = KnowledgePrivacyMask.Mask(question);
        if (string.IsNullOrWhiteSpace(maskedQuestion)) return new([]);
        var mode = options.Value.RetrievalMode;
        var vectors = Volatile.Read(ref _embeddings);
        var pending = mode is not (RetrievalMode.Legacy or RetrievalMode.Cascade) && options.Value.IsEnabled && vectors is not null
            ? ollama.EmbedAsync([maskedQuestion], ct) : null;
        var medication = CascadeMedicationPolicy.IsUseQuestion(maskedQuestion);
        var lexical = _bm25.Search(maskedQuestion);
        var min = Math.Clamp(options.Value.MinScore, 0, 1);
        var minCoverage = Math.Clamp(options.Value.MinQueryCoverage, 0, 1);
        var minTermIdf = Math.Max(0, options.Value.MinTermIdf);
        var visitPreparation = KnowledgeQuestionPolicy.IsVisitPreparationQuestion(KnowledgeText.Normalize(maskedQuestion));
        var called = false;
        if (pending is not null)
        {
            var query = await pending;
            called = query.WasCalled;
            if (ValidVectors(query.Value, 1) && query.Value![0].Length == vectors![0].Length)
                return RankCandidates(maskedQuestion, visitPreparation, lexical, vectors, query.Value[0], mode);
        }
        async Task<KnowledgeRetrieval> OnLegacyMissAsync(KnowledgeRetrieval miss)
        {
            if (mode != RetrievalMode.Cascade || !options.Value.IsEnabled || vectors is null || medication)
                return miss;

            pending ??= ollama.EmbedAsync([maskedQuestion], ct);
            var query = await pending;
            if (!ValidVectors(query.Value, 1) || query.Value![0].Length != vectors[0].Length)
                return miss;
            return RankCandidates(maskedQuestion, visitPreparation, lexical, vectors, query.Value[0], mode);
        }

        var accepted = lexical.Where(h => h.Score >= min && (!visitPreparation || h.Chunk.Source.DocId == "prepare-visit")).ToArray();
        if (accepted.Length == 0) return await OnLegacyMissAsync(new([], called));
        var bestLexical = accepted[0].Chunk;
        var passedLexical = _bm25.MeetsCoverage(maskedQuestion, bestLexical, minCoverage, visitPreparation ? 0 : minTermIdf);
        var fallbackCosine = passedLexical ? null : options.Value.LowIdfFallbackCosine;
        if (!passedLexical && pending is not null) return new([], called);
        if (!passedLexical && (fallbackCosine is null || !options.Value.IsEnabled || vectors is null ||
            !_bm25.MeetsCoverage(maskedQuestion, bestLexical, minCoverage, 0)))
            return await OnLegacyMissAsync(new([]));
        var hybridUsed = false;
        IReadOnlyList<KnowledgeHit> ranked = accepted;
        if (pending is null && options.Value.IsEnabled && vectors is not null)
        {
            pending = ollama.EmbedAsync([maskedQuestion], ct);
            var query = await pending;
            called = query.WasCalled;
            if (ValidVectors(query.Value, 1) && query.Value![0].Length == vectors[0].Length)
            {
                var minCosine = Math.Clamp(options.Value.MinCosine, 0, 1);
                var cosines = catalog.Chunks.Select((chunk, i) => (chunk, Score: Bm25KnowledgeIndex.Cosine(query.Value[0], vectors[i])))
                    .ToDictionary(x => x.chunk.Id, x => x.Score, StringComparer.Ordinal);
                if (cosines[bestLexical.Id] < minCosine ||
                    fallbackCosine is { } threshold && accepted.Max(hit => cosines[hit.Chunk.Id]) < threshold)
                    return await OnLegacyMissAsync(new([], called, true));
                var semantic = accepted.Select(a => new KnowledgeHit(a.Chunk, cosines[a.Chunk.Id]))
                    .Where(h => h.Score >= Math.Max(0.55, minCosine))
                    .OrderByDescending(h => h.Score).ThenBy(h => h.Chunk.Id, StringComparer.Ordinal).ToArray();
                ranked = Bm25KnowledgeIndex.Fuse(accepted, semantic);
                hybridUsed = true;
            }
        }
        if (fallbackCosine.HasValue && !hybridUsed) return new([], called);
        if (medication && CascadeMedicationPolicy.RestrictLexicalSources(maskedQuestion))
        {
            if (ranked[0].Chunk.Source.DocId != "prescriptions") return new([], called, hybridUsed);
            ranked = ranked.Where(hit => hit.Chunk.Source.DocId == "prescriptions").ToArray();
        }
        return new(ranked.Take(Math.Clamp(options.Value.TopK, 1, 10)).ToArray(), called, hybridUsed);
    }

    private KnowledgeRetrieval RankCandidates(string question, bool visit, IReadOnlyList<KnowledgeHit> lexical,
        float[][] vectors, float[] query, RetrievalMode mode)
    {
        var folded = mode == RetrievalMode.HybridFolded &&
            KnowledgeText.Normalize(question, false) == KnowledgeText.Normalize(question);
        bool Eligible(KnowledgeHit hit) => !visit || hit.Chunk.Source.DocId == "prepare-visit";
        var dense = catalog.Chunks.Select((chunk, i) =>
        {
            var cosine = Bm25KnowledgeIndex.Cosine(query, vectors[i]);
            if (folded)
                cosine = Math.Max(cosine, Bm25KnowledgeIndex.Cosine(query, vectors[i + catalog.Chunks.Count]));
            return new KnowledgeHit(chunk, cosine);
        }).Where(Eligible).OrderByDescending(hit => hit.Score).ThenBy(hit => hit.Chunk.Id, StringComparer.Ordinal).ToArray();
        if (dense.Length == 0) return new([], true, true);
        var best = dense[0];
        var gap = dense.Length > 1 ? best.Score - dense[1].Score : 0;
        var coverage = _bm25.EvaluateCoverage(question, best.Chunk).Coverage;
        var evidence = best.Score + 0.5 * gap + 0.2 * coverage;
        var ranked = mode is RetrievalMode.Dense or RetrievalMode.Cascade ? dense :
            Bm25KnowledgeIndex.Fuse(lexical.Where(Eligible).ToArray(), dense);
        var minimum = mode == RetrievalMode.Cascade ? options.Value.CascadeMinEvidence : options.Value.MinEvidence;
        var hits = evidence >= minimum
            ? ranked.Take(Math.Clamp(options.Value.TopK, 1, 10)).ToArray() : [];
        return new(hits, true, true) { Evidence = evidence };
    }

    private static bool ValidVectors(float[][]? vectors, int count) => vectors is { Length: > 0 } && vectors.Length == count &&
        vectors[0] is { Length: > 0 } && vectors.All(vector => vector is not null && vector.Length == vectors[0].Length &&
            vector.All(float.IsFinite) && vector.Any(v => v != 0));

    public async Task<KnowledgeRetrieval> RetrieveSemanticAsync(string question, CancellationToken ct = default)
    {
        if (!options.Value.IsEnabled || CascadeMedicationPolicy.IsUseQuestion(question) ||
            !ClinicKnowledgeGatePolicy.CanUseSemanticFallback(question)) return new([]);
        var vectors = Volatile.Read(ref _embeddings);
        if (vectors is null) return new([]);
        var masked = KnowledgePrivacyMask.Mask(ClinicQuestionNormalizer.Expand(question));
        if (string.IsNullOrWhiteSpace(masked)) return new([]);
        var query = await ollama.EmbedAsync([masked], ct);
        if (!ValidVectors(query.Value, 1) || query.Value![0].Length != vectors[0].Length)
            return new([], query.WasCalled);
        var minimum = Math.Max(SemanticIntentGateMinCosine, Math.Clamp(options.Value.MinCosine, 0, 1));
        var hits = catalog.Chunks.Select((chunk, i) => new KnowledgeHit(chunk, Bm25KnowledgeIndex.Cosine(query.Value[0], vectors[i])))
            .Where(hit => hit.Score >= minimum)
            .OrderByDescending(hit => hit.Score).ThenBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .Take(Math.Clamp(options.Value.TopK, 1, 10)).ToArray();
        return new(hits, query.WasCalled, true);
    }
}
