using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI;

public sealed class PatientEmergencySemanticGate(
    OllamaKnowledgeClient embeddings, IOptions<OllamaOptions> options, ILogger<PatientEmergencySemanticGate> logger) : BackgroundService
{
    private static readonly TimeSpan QueryBudget = TimeSpan.FromSeconds(1);
    private float[][]? _index;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled) return;
        while (!await BuildIndexAsync(stoppingToken))
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        logger.LogInformation("Patient emergency embedding index ready with {Model}.", options.Value.EmbeddingModel);
    }

    internal async Task<bool> BuildIndexAsync(CancellationToken ct)
    {
        var vectors = new List<float[]>();
        var examples = PatientEmergencyExamples.Emergency.Concat(PatientEmergencyExamples.Routine);
        foreach (var batch in examples.Chunk(16))
        {
            var response = await embeddings.EmbedAsync(batch, ct);
            var dimension = vectors.Count == 0 ? response.Value?.FirstOrDefault()?.Length ?? 0 : vectors[0].Length;
            if (!ValidVectors(response.Value, batch.Length, dimension)) return false;
            vectors.AddRange(response.Value!);
        }

        Volatile.Write(ref _index, vectors.ToArray());
        return true;
    }

    internal async Task<bool> IsEmergencyAsync(string? message, CancellationToken ct) =>
        await ClassifyAsync(message, ct) == SemanticUrgency.Emergency;

    internal async Task<SemanticUrgency> ClassifyAsync(string? message, CancellationToken ct) =>
        await ScoreAsync(message, ct) is { } score ? Classify(score, message) : SemanticUrgency.None;

    internal async Task<(double Emergency, double Routine)?> ScoreAsync(string? message, CancellationToken ct)
    {
        var index = Volatile.Read(ref _index);
        if (index is null) return null;
        var text = KnowledgePrivacyMask.Mask(message).Trim();
        if (text.Length == 0) return null;
        var response = await embeddings.EmbedAsync([text], ct, QueryBudget);
        return ValidVectors(response.Value, 1, index[0].Length) ? Score(index, response.Value![0]) : null;
    }

    internal static (double Emergency, double Routine) Score(float[][] index, float[] query)
    {
        var boundary = PatientEmergencyExamples.Emergency.Length;
        var emergency = -1.0;
        var routine = -1.0;
        for (var i = 0; i < index.Length; i++)
        {
            var similarity = Bm25KnowledgeIndex.Cosine(query, index[i]);
            if (i < boundary) emergency = Math.Max(emergency, similarity);
            else routine = Math.Max(routine, similarity);
        }
        return (emergency, routine);
    }

    internal static bool IsEmergency((double Emergency, double Routine) score) =>
        score.Emergency >= 0.62 && score.Emergency - score.Routine >= 0.03;

    // Between the base threshold and HighThreshold the nearest example is often an ordinary
    // complaint worded like an emergency, so that band only escalates with a danger cue.
    // 0.66 is the highest value that kept every emergency in the training leave-one-out run and
    // the #231 split; 0.68 already loses two #231 emergencies that carry no cue word.
    internal const double HighThreshold = 0.66;

    // A bare headache scored 0.672; every headache red flag written for the new checks either carries a
    // cue word or scores at least 0.70, so the cue-free headache band stops below that.
    internal const double HeadacheCueCeiling = 0.70;

    internal static SemanticUrgency Classify((double Emergency, double Routine) score, string? message) =>
        !IsEmergency(score) ? SemanticUrgency.None
        : AiSafetyGuard.HasDangerCue(message) ? SemanticUrgency.Emergency
        : score.Emergency >= HighThreshold &&
          !(score.Emergency < HeadacheCueCeiling && AiSafetyGuard.IsHeadacheWithoutDangerCue(message)) ? SemanticUrgency.Emergency
        : SemanticUrgency.Watch;

    internal static bool ValidVectors(float[][]? vectors, int count, int dimension) =>
        dimension > 0 && vectors?.Length == count && vectors.All(vector =>
            vector?.Length == dimension && vector.All(float.IsFinite) && vector.Any(value => value != 0));
}

internal enum SemanticUrgency
{
    None,
    Watch,
    Emergency
}
