// The six fixed scenarios of src/sim/validation/golden: each run against the summary that the TypeScript stored. The mark was written before the first
// recording (passMarks.json, "golden"): on another engine than the one of the file every number must be within 1 %, and the hashes are not compared.
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.SimRuns;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class FixedScenarioTests
{
    static Synth Katoomba(QualityTier tier)
    {
        ScenarioData s = DemoScenarios.Demo(startCivil: (2025, 12, 20, 14), duration: 4 * Hour, extent: 6000, tier: Enum.Parse<TierRequest>(tier.ToString()), options: new() { Seed = 1 });
        return new Synth { Given = DemoScenarios.WithIgnitions(s, [SimRuns.Scenarios.PointIgnition("escarpment", -2170, 900, 0, 60)]), Tier = tier };
    }

    static Synth Setup(string id)
    {
        Synth flat = new() { Duration = Hour, Ignitions = [Synth.Point(-600, 0, 45)], Options = o => (o.Embers, o.MaxEmbers, o.Seed) = (true, 1500, 7) };
        return id switch
        {
            "flat-uniform" => flat,
            "uniform-slope-15" => flat with { Elevation = (x, _) => 500 + Math.Tan(15 * SpreadKit.Deg) * x },
            "ridge" => flat with
            {
                Extent = 4000, Duration = 2 * Hour, Elevation = (x, _) => 500 + Math.Max(0, 300 - Math.Tan(25 * SpreadKit.Deg) * Math.Abs(x)), Ignitions = [Synth.Line((-750, -600), (-750, 600))],
            },
            "wind-change" => flat with { WindKmh = 36, Ignitions = [Synth.Point(-600, 0, 60)], Edits = [new WindDirectionEdit { Id = "south", Dir = 180, Time = 1200 }] },
            "katoomba-v20-fast" => Katoomba(QualityTier.Fast),
            "katoomba-v20-standard" => Katoomba(QualityTier.Standard),
            _ => throw new ArgumentException(id),
        };
    }

    /// <summary>The numbers of a run, by the names of the TypeScript (summaryOf in run.ts), and its hashes at the marks.</summary>
    static (Dictionary<string, double?> Numbers, uint[] Hashes) Summary(Synth setup, double until, double[] marks)
    {
        var numbers = new Dictionary<string, double?>();
        var hashes = new List<uint>();
        var landings = new List<(double Travel, double Weight)>();
        double fastest = 0;
        Simulation sim = (setup with
        {
            OnLanding = e => landings.Add((e.Travel, e.Weight)),
            OnSnapshot = s =>
            {
                fastest = Math.Max(fastest, 3.6 * s.Stats.HeadRos);
                if (!marks.Contains(s.Time)) return;
                numbers[$"burntAreaHa@{s.Time}s"] = s.Stats.BurntAreaHa;
                numbers[$"headRosKmh@{s.Time}s"] = 3.6 * s.Stats.HeadRos;
                hashes.Add(Hash.SnapshotHash(s, ["stats.msPerSimMinute", "insights", "layers.landing"])); // GOLDEN_HASH_SKIP of engines.ts
            },
        }).Start();
        sim.Advance(until);

        double[] arrival = [.. sim.StateView().Fire.ArrivalTime.Where(t => t <= until).Select(t => (double)t).Order()];
        numbers["headRosKmhMax"] = fastest;
        numbers["arrival.cells"] = arrival.Length;
        foreach (int p in new[] { 10, 25, 50, 75, 90 }) numbers[$"arrival.p{p}"] = arrival[(int)Math.Floor(p / 100.0 * (arrival.Length - 1))];
        var order = landings.OrderBy(x => x.Travel).ToList();
        double total = order.Sum(x => x.Weight);
        numbers["emberLanding.count"] = order.Count;
        numbers["emberLanding.weight"] = landings.Sum(x => x.Weight);
        foreach (int p in new[] { 50, 90, 99 })
        {
            double sum = 0;
            int i = order.FindIndex(x => (sum += x.Weight) >= p / 100.0 * total);
            numbers[$"emberLanding.p{p}"] = order.Count == 0 ? null : order[i < 0 ? ^1 : i].Travel;
        }
        return (numbers, [.. hashes]);
    }

    /// <summary>The same numbers, read from a stored file.</summary>
    static Dictionary<string, double?> Stored(JsonElement file)
    {
        var numbers = new Dictionary<string, double?>();
        double[] marks = Numbers(file.GetProperty("marks"));
        foreach (string name in new[] { "burntAreaHa", "headRosKmh" })
            foreach (var (mark, v) in marks.Zip(Numbers(file.GetProperty(name)))) numbers[$"{name}@{mark}s"] = v;
        numbers["headRosKmhMax"] = file.GetProperty("headRosKmhMax").GetDouble();
        foreach (string part in new[] { "arrival", "emberLanding" })
            foreach (JsonProperty p in file.GetProperty(part).EnumerateObject()) numbers[$"{part}.{p.Name}"] = p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.GetDouble();
        return numbers;
    }

    static double[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(x => x.GetDouble())];

    /// <summary>The numbers that are not within the tolerance.</summary>
    static string[] Differences(Dictionary<string, double?> stored, Dictionary<string, double?> now, double tolerance)
    {
        bool Near(string name) =>
            stored.TryGetValue(name, out double? a) && now.TryGetValue(name, out double? b)
            && (a == b || (a is double x && b is double y && Math.Abs(y - x) / Math.Max(Math.Abs(x), 1e-12) <= tolerance));
        return [.. stored.Keys.Union(now.Keys).Where(k => !Near(k)).Select(k => $"{k}: {stored.GetValueOrDefault(k)} stored, {now.GetValueOrDefault(k)} now")];
    }

    /// <summary>
    /// What:  a fixed scenario against the stored result of the TypeScript: areas, head speeds, arrival times and ember landings, each to 1 %.
    /// Why:   a change of the results would be found by a person, after the release.
    /// ELI18: We run the same fire again. It must give the saved result.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow("flat-uniform")]
    [DataRow("uniform-slope-15")]
    [DataRow("ridge")]
    [DataRow("wind-change")]
    [DataRow("katoomba-v20-fast")]
    [DataRow("katoomba-v20-standard")]
    public void Run_FixedScenario_GivesTheStoredResult(string id)
    {
        // Arrange
        JsonElement file = JsonDocument.Parse(File.ReadAllText(RepoFile("src", "sim", "validation", "golden", $"{id}.json"))).RootElement;
        double tolerance = Mark("golden", "toleranceCrossEngine").GetDouble();
        var stored = Stored(file);

        // Act
        var (now, hashes) = Summary(Setup(id), file.GetProperty("until").GetDouble(), Numbers(file.GetProperty("marks")));
        string[] different = Differences(stored, now, tolerance);
        Record($"golden {id}", new
        {
            outsideOnePercent = different.Length, notIdentical = Differences(stored, now, 0),
            equalHashes = hashes.Zip(file.GetProperty("hashes").EnumerateArray().Select(h => h.GetUInt32())).Count(p => p.First == p.Second), hashes = hashes.Length,
        });

        // Assert
        Assert.IsEmpty(different, string.Join('\n', different));
    }

    /// <summary>
    /// What:  a stored result with one number moved by 3 %, or left out, is reported by name.
    /// Why:   the comparison could pass whatever the fire does.
    /// ELI18: We change one saved number. The check must see it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [DataRow("burntAreaHa@600s", 1.03)]
    [DataRow("arrival.p50", 0.97)]
    [DataRow("emberLanding.p99", null)]
    public void Differences_OneChangedNumber_NamesIt(string name, double? factor)
    {
        // Arrange
        var stored = Stored(JsonDocument.Parse(File.ReadAllText(RepoFile("src", "sim", "validation", "golden", "flat-uniform.json"))).RootElement);
        var changed = new Dictionary<string, double?>(stored) { [name] = stored[name] * factor };

        // Act
        string[] different = Differences(stored, changed, Mark("golden", "toleranceCrossEngine").GetDouble());

        // Assert
        Assert.HasCount(1, different);
        StringAssert.StartsWith(different[0], name);
    }
}
