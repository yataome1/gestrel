using Gestrel.Core.Geometry;

namespace Gestrel.Core.Recognition;

public sealed record GestureConflict(string OtherGesture, double Similarity);

/// <summary>FR-13: detects when a new or edited gesture is too similar to existing ones.</summary>
public static class GestureConflicts
{
    /// <summary>
    /// Compares every candidate sample against the library (excluding <paramref name="ownName"/>)
    /// and returns gestures whose best similarity reaches the conflict threshold, most similar first.
    /// </summary>
    public static IReadOnlyList<GestureConflict> Find(
        IEnumerable<IReadOnlyList<Point2>> candidateSamples,
        Recognizer library,
        string? ownName = null)
    {
        var worst = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var sample in candidateSamples)
        {
            if (sample.Count < 2) continue;
            var v = StrokeFeatures.From(sample);
            foreach (var (name, score) in library.ScoresByGesture(v))
            {
                if (string.Equals(name, ownName, StringComparison.Ordinal)) continue;
                if (!worst.TryGetValue(name, out var cur) || score > cur) worst[name] = score;
            }
        }

        return worst
            .Where(kv => kv.Value >= library.Options.ConflictScore)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => new GestureConflict(kv.Key, kv.Value))
            .ToList();
    }

    /// <summary>All conflicting pairs inside one library (used by config validation and the corpus tool).</summary>
    public static IReadOnlyList<(string A, string B, double Similarity)> FindPairs(Recognizer library)
    {
        var best = new Dictionary<(string, string), double>();
        var t = library.Templates;
        for (var i = 0; i < t.Count; i++)
        {
            for (var j = i + 1; j < t.Count; j++)
            {
                if (string.Equals(t[i].Name, t[j].Name, StringComparison.Ordinal)) continue;
                var key = string.CompareOrdinal(t[i].Name, t[j].Name) < 0 ? (t[i].Name, t[j].Name) : (t[j].Name, t[i].Name);
                var s = library.Similarity(t[i].Features, t[j].Features);
                if (!best.TryGetValue(key, out var cur) || s > cur) best[key] = s;
            }
        }

        return best.Where(kv => kv.Value >= library.Options.ConflictScore)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value))
            .ToList();
    }
}
