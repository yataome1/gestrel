using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Recognition;

namespace Gestrel.Replay;

/// <summary>
/// Corpus files (tests/corpus/**.json):
/// { "gesture": "Up" | null, "source": "synthetic" | "recorded", "device": "...", "samples": [[x0,y0,x1,y1,...], ...] }
/// gesture null = negative samples (ordinary drags, jitter, scribbles) that must NOT trigger.
/// </summary>
internal static class Corpus
{
    public static int Generate(string[] args)
    {
        if (args.Length < 1) return Commands.Fail("corpus generate <dir> [--seed N] [--per-gesture N] [--negatives N]");
        var dir = args[0];
        var seed = (int)Commands.DoubleOption(args, "--seed", 20261122);
        var per = (int)Commands.DoubleOption(args, "--per-gesture", 30);
        var negatives = (int)Commands.DoubleOption(args, "--negatives", 400);
        Directory.CreateDirectory(dir);
        var syn = new StrokeSynthesizer(seed);
        foreach (var (name, samples) in BuiltInGestures.Create())
        {
            var list = Enumerable.Range(0, per).Select(i => syn.Perturb(samples[i % samples.Count])).ToList();
            Write(Path.Combine(dir, $"synthetic-{SafeFileName(name)}.json"), name, list);
        }

        Write(Path.Combine(dir, "synthetic-negatives.json"), null, Enumerable.Range(0, negatives).Select(_ => syn.NonGesture()).ToList());
        Console.WriteLine($"synthetic corpus written to {dir} (seed {seed})");
        return 0;
    }

    private static string SafeFileName(string name) =>
        name.ToLowerInvariant()
            .Replace("/", "slash-", StringComparison.Ordinal)
            .Replace("\\", "backslash-", StringComparison.Ordinal)
            .Replace("?", "question", StringComparison.Ordinal)
            .Replace(' ', '-')
            .Replace("--", "-", StringComparison.Ordinal)
            .Trim('-');

    private static void Write(string path, string? gesture, List<Point2[]> strokes)
    {
        var samples = new JsonArray();
        foreach (var s in strokes)
        {
            var arr = new JsonArray();
            foreach (var p in s)
            {
                arr.Add((JsonNode)JsonValue.Create((int)Math.Round(p.X)));
                arr.Add((JsonNode)JsonValue.Create((int)Math.Round(p.Y)));
            }

            samples.Add((JsonNode)arr);
        }

        var doc = new JsonObject
        {
            ["gesture"] = gesture,
            ["source"] = "synthetic",
            ["device"] = "StrokeSynthesizer",
            ["samples"] = samples,
        };
        File.WriteAllText(path, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    public static int Evaluate(string[] args)
    {
        if (args.Length < 1) return Commands.Fail("eval <corpusDir> [--config <file>] [--min-accept 0.97] [--max-false 0.01]");
        var minAccept = Commands.DoubleOption(args, "--min-accept", 0.97);
        var maxFalse = Commands.DoubleOption(args, "--max-false", 0.01);
        var config = Commands.Option(args, "--config") is { } p ? ConfigSerializer.Parse(File.ReadAllText(p)).Config! : DefaultConfig.Create();
        var recognizer = Recognizer.FromSamples(
            config.Gestures.Select(g => (g.Name, g.Samples.Select(s => (IReadOnlyList<Point2>)StrokeMath.FromFlat(s)))),
            new RecognizerOptions { MinScore = config.Settings.Recognition.MinScore, RotationToleranceDegrees = config.Settings.Recognition.RotationToleranceDegrees });
        var known = config.Gestures.Select(g => g.Name).ToHashSet(StringComparer.Ordinal);

        int pos = 0, correct = 0, wrong = 0, neg = 0, falseTriggers = 0;
        var perGesture = new SortedDictionary<string, (int Ok, int Total)>(StringComparer.Ordinal);
        var bySource = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(args[0], "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            if (!root.TryGetProperty("samples", out var samples)) continue;
            var gesture = root.TryGetProperty("gesture", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() : null;
            var source = root.TryGetProperty("source", out var src) ? src.GetString() ?? "?" : "?";
            if (gesture is not null && !known.Contains(gesture))
            {
                Console.WriteLine($"skip {Path.GetFileName(file)}: gesture '{gesture}' is not in the library");
                continue;
            }

            foreach (var s in samples.EnumerateArray())
            {
                var flat = s.EnumerateArray().Select(v => v.GetDouble()).ToArray();
                if (flat.Length < 4) continue;
                bySource[source] = bySource.GetValueOrDefault(source) + 1;
                var r = recognizer.Recognize(StrokeMath.FromFlat(flat));
                if (gesture is null)
                {
                    neg++;
                    if (r.Accepted) falseTriggers++;
                    continue;
                }

                pos++;
                var (ok, total) = perGesture.GetValueOrDefault(gesture);
                if (r.Accepted && r.Name == gesture)
                {
                    correct++;
                    ok++;
                }
                else if (r.Accepted)
                {
                    wrong++; // accepted as a DIFFERENT gesture: also a false trigger
                }

                perGesture[gesture] = (ok, total + 1);
            }
        }

        var accept = pos == 0 ? 0 : correct / (double)pos;
        var falseRate = (neg + pos) == 0 ? 0 : (falseTriggers + wrong) / (double)(neg + pos);
        Console.WriteLine($"samples: {pos} gesture, {neg} non-gesture  ({string.Join(", ", bySource.Select(kv => $"{kv.Key}={kv.Value}"))})");
        foreach (var (name, (ok, total)) in perGesture)
            Console.WriteLine($"  {name,-12} {ok,4}/{total,-4} {ok / (double)total:P1}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"FR-11 correct acceptance {accept:P2} (min {minAccept:P0}); false triggers {falseRate:P2} (max {maxFalse:P0}) " +
            $"= {falseTriggers} non-gestures accepted + {wrong} gestures accepted as another gesture"));

        var conflicts = GestureConflicts.FindPairs(recognizer);
        foreach (var (a, b, sim) in conflicts) Console.WriteLine($"FR-13 conflict: {a} ~ {b} ({sim:F3})");

        var pass = pos > 0 && accept >= minAccept && falseRate <= maxFalse && conflicts.Count == 0;
        Console.WriteLine(pass ? "corpus evaluation PASSED" : "corpus evaluation FAILED");
        return pass ? 0 : 1;
    }
}
