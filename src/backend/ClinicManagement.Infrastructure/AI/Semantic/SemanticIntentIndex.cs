using System.Numerics;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI.Semantic;

internal sealed class SemanticIntentIndex
{
    internal const double MinimumEvidence = 0.28;
    internal const double MinimumSeparation = 0.065;
    private const double RidgePenalty = 0.045;
    private const double ForeignCosine = 0.77;
    private const double ForeignMargin = 0.075;

    private readonly (ClinicSemanticRoute Route, float[][] Vectors)[] _routes;
    private readonly Dictionary<AiActorRole, (Kernel Raw, Kernel Folded)> _byRole;

    internal SemanticIntentIndex(IReadOnlyList<ClinicSemanticRoute> entries, IReadOnlyDictionary<string, float[]> vectors)
    {
        var basis = vectors.ToDictionary(pair => pair.Key, pair => Unit(pair.Value), StringComparer.Ordinal);
        _routes = entries.Select(entry => (entry, entry.Examples.Select(example => basis[Raw(example)]).ToArray())).ToArray();
        Dimension = basis.Values.First().Length;
        _byRole = entries.GroupBy(entry => entry.Role).ToDictionary(
            group => group.Key, group => (new Kernel(group.ToArray(), basis, Raw), new Kernel(group.ToArray(), basis, Folded)));
    }

    internal int Dimension { get; }

    internal static string Raw(string text) => KnowledgePrivacyMask.Mask(text).Trim();
    internal static string Folded(string text) => AiTextNormalizer.NormalizeForComparison(Raw(text));

    internal static string[] TrainingTexts(IReadOnlyList<ClinicSemanticRoute> entries) =>
        entries.SelectMany(entry => entry.Examples)
            .SelectMany(example => new[] { Raw(example), Folded(example) })
            .Distinct(StringComparer.Ordinal).ToArray();

    internal static string[] QueryTexts(string text)
    {
        var folded = AiTextNormalizer.NormalizeForComparison(text);
        return folded == text ? [text] : [text, folded];
    }

    internal SemanticIntentScore Rank(float[][] vectors, AiActorRole role)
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
        var raw = kernels.Raw.Predict(query);
        var plain = kernels.Folded.Predict(folded);
        var best = -1;
        var maximum = double.NegativeInfinity;
        var runnerUp = double.NegativeInfinity;
        for (var i = 0; i < raw.Length; i++)
        {
            var evidence = (raw[i] + plain[i]) / 2;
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

    internal static ClinicSemanticMatch Select(SemanticIntentScore rank, double evidence = MinimumEvidence,
        double separation = MinimumSeparation)
    {
        if (rank.ForeignCosine >= ForeignCosine && rank.ForeignCosine - rank.OwnCosine >= ForeignMargin)
            return new(rank.Foreign, rank.ForeignCosine, false, true);
        if (rank.Best is not null && rank.Evidence >= evidence && rank.Separation >= separation &&
            rank.DomainCosine >= ClinicSemanticRouter.DomainFloor)
            return new(rank.Best, rank.Evidence, false, false);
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
        private readonly float[][] _examples;
        private readonly double[][] _coefficients;

        internal Kernel(ClinicSemanticRoute[] routes, Dictionary<string, float[]> basis, Func<string, string> preprocess)
        {
            Routes = routes;
            var examples = routes.SelectMany((route, label) => route.Examples.Select(preprocess).Distinct(StringComparer.Ordinal)
                .Select(text => (Vector: basis[text], Label: label))).ToArray();
            _examples = examples.Select(example => example.Vector).ToArray();
            _coefficients = Fit(_examples, examples.Select(example => example.Label).ToArray(), routes.Length);
        }

        internal ClinicSemanticRoute[] Routes { get; }

        internal double[] Predict(float[] query)
        {
            var scores = new double[Routes.Length];
            for (var row = 0; row < _examples.Length; row++)
            {
                var cosine = Dot(_examples[row], query);
                var weight = cosine * cosine;
                for (var label = 0; label < scores.Length; label++)
                    scores[label] += weight * _coefficients[row][label];
            }
            return scores;
        }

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
