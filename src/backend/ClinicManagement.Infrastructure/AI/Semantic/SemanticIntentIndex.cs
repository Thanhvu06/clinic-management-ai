using System.Numerics;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Planning;

namespace ClinicManagement.Infrastructure.AI.Semantic;

internal sealed class SemanticIntentIndex
{
    internal const double MinimumEvidence = 0.28;
    internal const double MinimumSeparation = 0.065;
    private const double RidgePenalty = 0.045;
    private const double ForeignCosine = 0.77;
    private const double ForeignMargin = 0.075;
    private const double StaffNeighborWeight = 0.22;
    private const double PatientNeighborWeight = 0.18;
    private const double RevenueConflictPenalty = 0.12;

    private readonly (ClinicSemanticRoute Route, float[][] Vectors)[] _routes;
    private readonly Dictionary<AiActorRole, (Kernel Raw, Kernel Folded)> _byRole;

    internal SemanticIntentIndex(IReadOnlyList<ClinicSemanticRoute> entries, IReadOnlyDictionary<string, float[]> vectors)
        : this(Prepare(entries), vectors)
    {
    }

    internal SemanticIntentIndex(IReadOnlyList<SemanticTrainingRoute> entries, IReadOnlyDictionary<string, float[]> vectors)
    {
        var basis = vectors.ToDictionary(pair => pair.Key, pair => Unit(pair.Value), StringComparer.Ordinal);
        // Patient-only training examples must not change the shared domain and role evidence.
        _routes = entries.Select(entry => (entry.Route, entry.Examples.Take(entry.Route.Examples.Length).Select(example => basis[example.Raw]).ToArray())).ToArray();
        Dimension = basis.Values.First().Length;
        _byRole = entries.GroupBy(entry => entry.Route.Role).ToDictionary(group => group.Key, group =>
        {
            var routes = group.ToArray();
            return (new Kernel(routes, basis, example => example.Raw), new Kernel(routes, basis, example => example.Folded));
        });
    }

    internal int Dimension { get; }

    internal static string Raw(string text) => KnowledgePrivacyMask.Mask(text).Trim();
    internal static SemanticTrainingRoute[] Prepare(IReadOnlyList<ClinicSemanticRoute> entries)
    {
        var texts = entries.SelectMany(entry => entry.Examples.Concat(entry.TrainingExtras)).Distinct(StringComparer.Ordinal)
            .ToDictionary(example => example, example =>
            {
                var raw = Raw(example);
                return new SemanticTrainingText(raw, AiTextNormalizer.NormalizeForComparison(raw));
            }, StringComparer.Ordinal);
        return entries.Select(entry => new SemanticTrainingRoute(entry,
            entry.Examples.Concat(entry.TrainingExtras).Select(example => texts[example]).Where(example => example.Raw.Length > 0).ToArray())).ToArray();
    }

    internal static string[] TrainingTexts(IReadOnlyList<ClinicSemanticRoute> entries) =>
        TrainingTexts(Prepare(entries));

    internal static string[] TrainingTexts(IReadOnlyList<SemanticTrainingRoute> entries) =>
        entries.SelectMany(entry => entry.Examples)
            .SelectMany(example => new[] { example.Raw, example.Folded })
            .Distinct(StringComparer.Ordinal).ToArray();

    internal static string[] QueryTexts(string text)
    {
        var folded = AiTextNormalizer.NormalizeForComparison(text);
        return folded == text ? [text] : [text, folded];
    }

    internal SemanticIntentScore Rank(float[][] vectors, AiActorRole role, string? foldedText = null, bool rawOnly = false)
    {
        var query = Unit(vectors[0]);
        var folded = vectors.Length == 1 ? query : Unit(vectors[1]);
        double ownCosine = -1, foreignCosine = -1, domain = -1;
        ClinicSemanticRoute? foreign = null;
        foreach (var (route, examples) in _routes)
        {
            var cosine = examples.Max(example => Dot(example, query));
            domain = Math.Max(domain, cosine);
            if (route.Role == role)
                ownCosine = Math.Max(ownCosine, cosine);
            else if (route.Restricted && cosine > foreignCosine)
            {
                foreign = route;
                foreignCosine = cosine;
            }
        }

        if (!_byRole.TryGetValue(role, out var kernels))
            return new(null, 0, 0, domain, foreign, foreignCosine, ownCosine);
        var neighborWeight = StaffCopilotLookupRouting.Applies(role) ? StaffNeighborWeight
            : role == AiActorRole.Patient ? PatientNeighborWeight : 0;
        var raw = kernels.Raw.Predict(query, neighborWeight);
        var plain = rawOnly ? raw : kernels.Folded.Predict(folded, neighborWeight);
        var revenueConflict = role == AiActorRole.Admin && foldedText is not null ? ConflictingRevenueRoute(foldedText) : null;
        var best = -1;
        var maximum = double.NegativeInfinity;
        var runnerUp = double.NegativeInfinity;
        for (var i = 0; i < raw.Length; i++)
        {
            var evidence = (raw[i] + plain[i]) / 2;
            if (kernels.Raw.Routes[i].Name == revenueConflict) evidence -= RevenueConflictPenalty;
            if (evidence > maximum)
            {
                runnerUp = maximum;
                maximum = evidence;
                best = i;
            }
            else
            {
                runnerUp = Math.Max(runnerUp, evidence);
            }
        }
        return new(kernels.Raw.Routes[best], maximum, maximum - runnerUp, domain, foreign, foreignCosine, ownCosine);
    }

    private static string? ConflictingRevenueRoute(string text)
    {
        var breakdown = StaffCopilotParameters.IsRevenueBreakdown(text);
        var compare = StaffCopilotParameters.RevenuePeriods(text) is not null;
        if (breakdown == compare) return null;
        return compare ? "admin.revenue_by_department" : "admin.compare_revenue";
    }

    internal static ClinicSemanticMatch Select(SemanticIntentScore rank, double evidence = MinimumEvidence,
        double separation = MinimumSeparation)
    {
        if (rank.ForeignCosine >= ForeignCosine && rank.ForeignCosine - rank.OwnCosine >= ForeignMargin)
            return new(rank.Foreign, rank.ForeignCosine, false, true);
        if (rank.Best is not null && rank.Evidence >= evidence && rank.Separation >= separation &&
            rank.DomainCosine >= ClinicSemanticRouter.DomainFloor)
            return new(rank.Best, rank.Evidence, false, false) { Separation = rank.Separation };
        return new(null, rank.Evidence, rank.DomainCosine < ClinicSemanticRouter.DomainFloor, false);
    }

    private static float[] Unit(float[] vector)
    {
        var norm = Math.Sqrt(Dot(vector, vector));
        if (norm == 0) return vector;
        return vector.Select(value => (float)(value / norm)).ToArray();
    }

    private static double Dot(float[] left, float[] right)
    {
        var i = 0;
        double sum = 0;
        for (; i <= left.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += Vector.Dot(new Vector<float>(left, i), new Vector<float>(right, i));
        for (; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    private sealed class Kernel
    {
        private const int NeighborCount = 7;
        private readonly float[][] _examples;
        private readonly int[] _labels;
        private readonly double[][] _coefficients;

        internal Kernel(SemanticTrainingRoute[] routes, Dictionary<string, float[]> basis, Func<SemanticTrainingText, string> preprocess)
        {
            Routes = routes.Select(route => route.Route).ToArray();
            var examples = routes.SelectMany((route, label) => route.Examples.Select(preprocess).Distinct(StringComparer.Ordinal)
                .Select(text => (Vector: basis[text], Label: label))).ToArray();
            _examples = examples.Select(example => example.Vector).ToArray();
            _labels = examples.Select(example => example.Label).ToArray();
            _coefficients = Fit(_examples, _labels, routes.Length);
        }

        internal ClinicSemanticRoute[] Routes { get; }

        internal double[] Predict(float[] query, double neighborWeight)
        {
            var scores = new double[Routes.Length];
            Span<Neighbor> nearest = stackalloc Neighbor[NeighborCount];
            var neighbors = 0;
            for (var row = 0; row < _examples.Length; row++)
            {
                var cosine = Dot(_examples[row], query);
                var weight = cosine * cosine;
                for (var label = 0; label < scores.Length; label++)
                    scores[label] += weight * _coefficients[row][label];
                if (neighborWeight > 0)
                    AddNeighbor(nearest, ref neighbors, new(_labels[row], cosine));
            }
            if (neighbors > 0) AddVotes(scores, nearest[..neighbors], neighborWeight);
            return scores;
        }

        private static void AddNeighbor(Span<Neighbor> nearest, ref int count, Neighbor candidate)
        {
            if (count == nearest.Length && candidate.Cosine <= nearest[^1].Cosine) return;
            var index = Math.Min(count, nearest.Length - 1);
            while (index > 0 && candidate.Cosine > nearest[index - 1].Cosine)
            {
                nearest[index] = nearest[index - 1];
                index--;
            }
            nearest[index] = candidate;
            count = Math.Min(count + 1, nearest.Length);
        }

        private static void AddVotes(double[] scores, ReadOnlySpan<Neighbor> nearest, double neighborWeight)
        {
            Span<double> weights = stackalloc double[nearest.Length];
            var total = 0d;
            for (var i = 0; i < nearest.Length; i++)
            {
                weights[i] = Math.Exp(16 * (nearest[i].Cosine - nearest[0].Cosine));
                total += weights[i];
            }
            for (var i = 0; i < nearest.Length; i++)
                scores[nearest[i].Label] += neighborWeight * weights[i] / total;
        }

        private readonly record struct Neighbor(int Label, double Cosine);

        private static double[][] Fit(float[][] vectors, int[] labels, int routeCount)
        {
            var count = vectors.Length;
            var lower = Enumerable.Range(0, count).Select(row => new double[row + 1]).ToArray();
            // Ridge regularization keeps the Gram matrix positive definite when phrases are nearly identical.
            for (var row = 0; row < count; row++)
                for (var col = 0; col <= row; col++)
                {
                    var cosine = Dot(vectors[row], vectors[col]);
                    var value = cosine * cosine + (row == col ? RidgePenalty : 0);
                    for (var k = 0; k < col; k++)
                        value -= lower[row][k] * lower[col][k];
                    lower[row][col] = row == col ? Math.Sqrt(value) : value / lower[col][col];
                }

            var weights = Enumerable.Range(0, count).Select(_ => new double[routeCount]).ToArray();
            for (var label = 0; label < routeCount; label++)
            {
                for (var row = 0; row < count; row++)
                {
                    var value = labels[row] == label ? 1d : 0d;
                    for (var col = 0; col < row; col++)
                        value -= lower[row][col] * weights[col][label];
                    weights[row][label] = value / lower[row][row];
                }
                for (var row = count - 1; row >= 0; row--)
                {
                    var value = weights[row][label];
                    for (var col = row + 1; col < count; col++)
                        value -= lower[col][row] * weights[col][label];
                    weights[row][label] = value / lower[row][row];
                }
            }
            return weights;
        }
    }
}

internal sealed record SemanticIntentScore(ClinicSemanticRoute? Best, double Evidence, double Separation,
    double DomainCosine, ClinicSemanticRoute? Foreign, double ForeignCosine, double OwnCosine);
internal sealed record SemanticTrainingRoute(ClinicSemanticRoute Route, SemanticTrainingText[] Examples);
internal readonly record struct SemanticTrainingText(string Raw, string Folded);
