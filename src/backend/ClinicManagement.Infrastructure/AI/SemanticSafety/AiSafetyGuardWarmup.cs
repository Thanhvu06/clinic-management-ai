using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// The safety rules build a few hundred compiled regexes on first use, several seconds on a small machine. Building them
/// at startup keeps that cost off the first patient's chat turn.
/// </summary>
public sealed class AiSafetyGuardWarmup(ILogger<AiSafetyGuardWarmup> logger) : BackgroundService
{
    internal const string Sample = "tôi bị ho nhẹ và sổ mũi ba ngày nay";

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() =>
    {
        var timer = Stopwatch.StartNew();
        Warm();
        logger.LogInformation("Patient safety rules warmed up in {ElapsedMs} ms", timer.ElapsedMilliseconds);
    }, stoppingToken);

    internal static void Warm()
    {
        new AiSafetyGuard().Inspect(Sample);
        AiSafetyGuard.SafetyNet(Sample);
        SymptomSpecialtyRules.HasSymptom(Sample);
    }
}
