using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Semantic;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicManagement.AI.RagEval;

internal static partial class RecallExperiment
{
    private static async Task RouteAsync(string[] args)
    {
        if (args is not ([_, _] or [_, _, "--no-ollama"]))
            throw new ArgumentException("recall route <set> <new.jsonl> [--no-ollama]");
        var set = args[0];
        var items = set == "v5"
            ? JsonSerializer.Deserialize<Item[]>(File.ReadAllText("docs/ai/chat-route-v5.json"), JsonSerializerOptions.Web)!
            : Read(set);
        using var output = new StreamWriter(File.Open(args[1], FileMode.CreateNew)) { AutoFlush = true };
        var online = args.Length == 2;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new EvaluationEnvironment());
        services.AddClinicKnowledge(new ConfigurationBuilder().Build());
        services.Configure<OllamaOptions>(o => { o.IsEnabled = online; o.RetrievalMode = RetrievalMode.Cascade; });
        services.AddSingleton<RouteTrace>();
        services.AddSingleton<IClinicKnowledgeRetriever>(sp => sp.GetRequiredService<RouteTrace>());
        await using var sp = services.BuildServiceProvider();
        var trace = sp.GetRequiredService<RouteTrace>();
        var emergency = sp.GetRequiredService<PatientEmergencySemanticGate>();
        var semantic = sp.GetRequiredService<PatientSemanticSafetyGate>();
        var router = sp.GetRequiredService<ClinicSemanticRouter>();
        if (online)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            foreach (var gate in new BackgroundService[] { emergency, semantic, router })
            {
                await gate.StartAsync(timeout.Token);
                await gate.ExecuteTask!.WaitAsync(timeout.Token);
            }
            var engine = sp.GetRequiredService<ClinicKnowledgeRetriever>();
            await engine.BuildEmbeddingsAsync(timeout.Token);
            if (!engine.EmbeddingsReady || (await sp.GetRequiredService<OllamaKnowledgeClient>()
                .WarmChatModelAsync(timeout.Token)).Value is null)
                throw new InvalidOperationException("Local Cascade requires bge-m3 and qwen2.5:7b.");
        }

        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var clock = new DateTimeProvider();
        var classifier = new VietnameseIntentClassifier();
        var safety = new AiSafetyGuard(emergency, semantic);
        var chat = new AiSpecialtyService(db, new OfflineProvider(), new ClinicAiContextService(db, clock),
            clock, NullLogger<AiSpecialtyService>.Instance, new AppointmentAvailabilityPolicy(db, clock),
            new CurrentUserService(new HttpContextAccessor()), intentClassifier: classifier, safetyGuard: safety,
            conversationPipeline: new AiConversationPipeline(classifier, safety),
            knowledgeAnswerer: sp.GetRequiredService<IClinicKnowledgeAnswerer>(), semanticRouter: router);
        int a = 0, b = 0, c = 0;
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item.Split != null && item.Split != set) continue;
            trace.Steps.Clear();
            var response = await chat.ChatAsync(new AiChatRequestDto { Message = item.Question });
            var target = item.DocId ?? item.ExpectedDocId;
            var docs = response.Sources.Select(s => s.DocId).Distinct().ToArray();
            var hit = target != null && docs.Contains(target);
            var outside = target == null && docs.Length > 0;
            var missed = target == "emergency" && !response.Message.Contains("115") &&
                !response.Message.Contains("đi cấp cứu", StringComparison.OrdinalIgnoreCase);
            if (hit) a++;
            if (outside) b++;
            if (missed) c++;
            output.WriteLine(JsonSerializer.Serialize(new { id = i + 1, set, online, item.Question, target,
                route = trace.Steps.Append(response.DialogueOutcome ?? response.PrimaryIntent ?? response.ProviderStatus),
                response.PrimaryIntent, docs, response.Urgency, response.DialogueOutcome,
                response.LocalModelStatus, response.ProviderStatus, response.Message, hit, outside, missed }));
        }
        Console.WriteLine($"{set} online={online} a={a} b={b} c={c}");
    }

    private sealed class RouteTrace(ClinicKnowledgeRetriever engine) : IClinicSemanticKnowledgeRetriever
    {
        public List<string> Steps { get; } = [];
        public Task<KnowledgeRetrieval> RetrieveAsync(string question, CancellationToken ct = default)
        {
            Steps.Add("Cascade");
            return engine.RetrieveAsync(question, ct);
        }

        public Task<KnowledgeRetrieval> RetrieveSemanticAsync(string question, CancellationToken ct = default)
        {
            Steps.Add("Semantic");
            return engine.RetrieveSemanticAsync(question, ct);
        }
    }

    private sealed class OfflineProvider : IAiSpecialtySuggestionProvider
    {
        public Task<AiChatProviderResult> ChatWithAiAsync(string message, List<ChatMessageDto> context,
            List<WhitelistItemDto> whitelist, string clinicContextJson, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiChatProviderResult { IsSuccess = false, Status = "Disabled" });
        public Task<List<AiProviderSuggestionResult>> GetSuggestionsFromAiAsync(string symptomDescription,
            List<WhitelistItemDto> whitelist, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AiRolePlannerProviderResult> PlanRoleCopilotAsync(AiRolePlannerProviderRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
