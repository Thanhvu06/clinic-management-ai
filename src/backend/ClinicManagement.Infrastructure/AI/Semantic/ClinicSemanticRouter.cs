using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI.Semantic;

public sealed class ClinicSemanticRouter(
    OllamaKnowledgeClient embeddings, IOptions<OllamaOptions> options, ILogger<ClinicSemanticRouter> logger) : BackgroundService
{
    internal const double MinimumScore = 0.62;
    internal const double MinimumMargin = 0.050;
    internal const double DomainFloor = 0.590;
    private static readonly TimeSpan QueryBudget = TimeSpan.FromSeconds(1);
    private SemanticIntentIndex? _index;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled) return;
        while (!await BuildIndexAsync(stoppingToken))
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
    }

    internal async Task<bool> BuildIndexAsync(CancellationToken ct)
    {
        var entries = SemanticIntentIndex.Prepare(ClinicSemanticExamples.All);
        if (entries.Any(entry => entry.Examples.Length == 0)) return false;
        var examples = SemanticIntentIndex.TrainingTexts(entries);
        var vectors = new Dictionary<string, float[]>(examples.Length, StringComparer.Ordinal);
        var dimension = 0;
        foreach (var batch in examples.Chunk(16))
        {
            var response = await embeddings.EmbedAsync(batch, ct);
            if (dimension == 0) dimension = response.Value?.FirstOrDefault()?.Length ?? 0;
            if (!PatientEmergencySemanticGate.ValidVectors(response.Value, batch.Length, dimension)) return false;
            foreach (var (example, vector) in batch.Zip(response.Value!))
                vectors.Add(example, vector);
        }

        var index = new SemanticIntentIndex(entries, vectors);
        Volatile.Write(ref _index, index);
        logger.LogInformation("Clinic semantic routes ready with {Model}: {Routes} routes, {Examples} examples.",
            options.Value.EmbeddingModel, entries.Length, entries.Sum(entry => entry.Examples.Length));
        return true;
    }

    internal async Task<ClinicSemanticMatch?> MatchAsync(string? message, AiActorRole role, CancellationToken ct, bool rawOnly = false)
    {
        var index = Volatile.Read(ref _index);
        var text = KnowledgePrivacyMask.Mask(message).Trim();
        if (index is null || text.Length < 6 || text.Length > 500) return null;
        string[] queries = rawOnly ? [text] : SemanticIntentIndex.QueryTexts(text);
        var response = await embeddings.EmbedAsync(queries, ct, QueryBudget);
        return PatientEmergencySemanticGate.ValidVectors(response.Value, queries.Length, index.Dimension)
            ? SemanticIntentIndex.Select(index.Rank(response.Value!, role,
                rawOnly ? AiTextNormalizer.NormalizeForComparison(text) : queries[^1], rawOnly)) : null;
    }

    internal static ClinicSemanticMatch Select(IReadOnlyList<EmbeddedRoute> routes, float[] query, AiActorRole role)
    {
        return Select(Rank(routes, query, role), MinimumScore, MinimumMargin, DomainFloor);
    }

    internal static ClinicSemanticRanking Rank(IReadOnlyList<EmbeddedRoute> routes, float[] query, AiActorRole role) =>
        Rank(routes.Select(route => (Route: route.Route,
            Score: route.Vectors.Max(vector => Bm25KnowledgeIndex.Cosine(query, vector)))).ToArray(), role);

    private static ClinicSemanticRanking Rank((ClinicSemanticRoute Route, double Score)[] ranked, AiActorRole role)
    {
        var inRole = ranked.Where(r => r.Route.Role == role).OrderByDescending(r => r.Score).Take(2).ToArray();
        var best = inRole.FirstOrDefault();
        var next = inRole.Length > 1 ? inRole[1].Score : -1;
        var foreign = ranked.Where(r => r.Route.Role != role && r.Route.Restricted)
            .OrderByDescending(r => r.Score).FirstOrDefault();

        return new(best.Route, best.Score, next, foreign.Route, foreign.Score, ranked.Max(r => r.Score));
    }

    internal static ClinicSemanticMatch Select(ClinicSemanticRanking rank, double score, double margin, double domainFloor)
    {
        if (rank.ForeignScore >= score && rank.ForeignScore - rank.BestScore >= margin)
            return new(rank.Foreign, rank.ForeignScore, false, true);
        if (rank.BestScore >= score && rank.BestScore - rank.NextScore >= margin)
            return new(rank.Best, rank.BestScore, false, false);
        return new(null, rank.BestScore, rank.DomainScore < domainFloor, false);
    }

}

internal sealed record EmbeddedRoute(ClinicSemanticRoute Route, float[][] Vectors);
internal sealed record ClinicSemanticMatch(ClinicSemanticRoute? Route, double Score, bool OutsideDomain, bool OutsideRole)
{
    internal double Separation { get; init; }
}
internal sealed record ClinicSemanticRoute(AiActorRole Role, string Name, string[] Examples, bool Restricted)
{
    internal string[] TrainingExtras { get; init; } = [];
}
internal sealed record ClinicSemanticRanking(ClinicSemanticRoute? Best, double BestScore, double NextScore,
    ClinicSemanticRoute? Foreign, double ForeignScore, double DomainScore);
