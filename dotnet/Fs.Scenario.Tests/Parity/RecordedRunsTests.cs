// The start messages of the recorded TypeScript runs (FIX/<name>/init.bin, made by dotnet/ts-export) against the C# builder's scenario
// for the same request. Not compared: the key order of the objects; the ignitions and the option overrides of a run (seed, snapshot
// interval, embers: ts-export sets them after the build). Allowed to differ: the measured durations of the build (durationMs,
// buildDurationMs), and clock stamps that both lie within one minute of the recorded build time. Skipped when FIX is not set.
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;

namespace Fs.Scenario.Tests.Parity;

[TestClass]
[DoNotParallelize]
public sealed class RecordedRunsTests
{
    private static string? Folder => Environment.GetEnvironmentVariable("FIX") is { Length: > 0 } f && Directory.Exists(f) ? f : null;

    public static IEnumerable<object[]> Runs() =>
        Folder is { } f
            ? [.. Directory.GetDirectories(f).Where(d => File.Exists(Path.Combine(d, "init.bin"))).Select(Path.GetFileName).Order(StringComparer.Ordinal).Select(n => new object[] { n! })]
            : [["(FIX not set)"]];

    private static IDictionary<string, object?> Object(object? v) => (IDictionary<string, object?>)v!;

    private static void Differences(object? want, object? got, string path, double builtAt, List<string> found)
    {
        string key = path[(path.LastIndexOf('.') + 1)..];
        switch (want)
        {
            case IDictionary<string, object?> w when got is IDictionary<string, object?> g:
                foreach (string k in w.Keys.Union(g.Keys).Order(StringComparer.Ordinal))
                {
                    if (!w.ContainsKey(k) || !g.ContainsKey(k)) found.Add($"{path}.{k}: only in the {(w.ContainsKey(k) ? "TypeScript" : "C#")}");
                    else Differences(w[k], g[k], $"{path}.{k}", builtAt, found);
                }
                break;
            case Array w when w.GetType().GetElementType()!.IsPrimitive:
                if (got is not Array g2 || g2.GetType() != w.GetType() || g2.Length != w.Length || !Bytes(w).SequenceEqual(Bytes(g2)))
                    found.Add($"{path}: typed array differs");
                break;
            case System.Collections.IList w when got is System.Collections.IList g:
                if (w.Count != g.Count) found.Add($"{path}: {w.Count} items in the TypeScript, {g.Count} in C#");
                for (int i = 0; i < Math.Min(w.Count, g.Count); i++) Differences(w[i], g[i], $"{path}.{i}", builtAt, found);
                break;
            case double w when got is double g:
                if (BitConverter.DoubleToInt64Bits(w) == BitConverter.DoubleToInt64Bits(g) || key is "durationMs" or "buildDurationMs") break;
                if (Math.Abs(w - builtAt) <= 60_000 && Math.Abs(g - builtAt) <= 60_000) break;
                found.Add($"{path}: {w:R} in the TypeScript, {g:R} in C#");
                break;
            default:
                if (!Equals(want, got)) found.Add($"{path}: {want ?? "null"} in the TypeScript, {got ?? "null"} in C#");
                break;
        }
    }

    private static byte[] Bytes(Array a)
    {
        var bytes = new byte[Buffer.ByteLength(a)];
        Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    /// What:  the start message of a recorded run against the scenario the C# builds for the same request.
    /// Why:   the comparisons of whole runs would start from two different places.
    /// ELI18: The new program builds the same start as the old one did for the runs we keep.
    [TestMethod]
    [DynamicData(nameof(Runs))]
    [TestCategory("Parity")]
    public async Task BuildScenario_ARecordedRun_HasTheTypeScriptStart(string run)
    {
        // Arrange
        if (Folder is not { } folder)
        {
            Assert.Inconclusive("FIX is not set: the recorded runs are not on this machine.");
            return;
        }
        var recorded = Object(Object(Codec.DecodeValue(File.ReadAllBytes(Path.Combine(folder, run, "init.bin"))))["scenario"]);
        using JsonDocument meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, run, "meta.json")));
        JsonElement m = meta.RootElement;
        double[] civil = [.. m.GetProperty("startCivil").EnumerateArray().Select(v => v.GetDouble())];
        string site = m.GetProperty("scenario").GetString()!.StartsWith("warrumbungles", StringComparison.Ordinal) ? "warrumbungles" : "katoomba";
        string tier = m.GetProperty("gridMode").GetString() == "tier-only" ? "standard" : m.GetProperty("tier").GetString()!;
        double builtAt = (double)Object(recorded["datasetSummary"])["builtAt"]!;
        var request = new ScenarioRequest
        {
            Centre = DemoSites.All.Single(s => s.Id == site).Centre,
            Extent = m.GetProperty("extentM").GetDouble(),
            DemoSiteId = site,
            Duration = m.GetProperty("durationS").GetDouble(),
            Online = false,
            Weather = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Time.CivilToUtc(civil[0], civil[1], civil[2], civil[3]) },
            Options = new SimOptionsPatch { Tier = Enum.GetValues<TierRequest>().Single(t => Wire<TierRequest>.Name(t) == tier) },
        };
        Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

        // Act
        Data.Cache.SetDefaultCache(Data.Cache.CreateMemoryKV());
        Func<double> clock = Fs.Scenario.Build.Clock, stopclock = Fs.Scenario.Build.Stopclock;
        Fs.Scenario.Build.Clock = () => builtAt;
        Fs.Scenario.Build.Stopclock = () => 0;
        ScenarioData built;
        try
        {
            built = await Fs.Scenario.Build.BuildScenario(request);
        }
        finally
        {
            Fs.Scenario.Build.Clock = clock;
            Fs.Scenario.Build.Stopclock = stopclock;
            Data.Cache.SetDefaultCache(null);
        }
        ScenarioData sent = built.Copy();
        sent.Context = null;
        var got = Object(Object(Codec.DecodeValue(Codec.EncodeValue(new OrderedDictionary<string, object?> { ["type"] = "init", ["scenario"] = sent })))["scenario"]);

        // Assert
        foreach (var tree in new[] { recorded, got })
        {
            tree.Remove("ignitions");
            var options = Object(tree["options"]);
            options.Remove("seed");
            options.Remove("snapshotInterval");
            options.Remove("embers");
        }
        // The seed the run chose is also written in the data summary.
        Object(Object(got["datasetSummary"])["reproduce"])["seed"] = Object(Object(recorded["datasetSummary"])["reproduce"])["seed"];
        var found = new List<string>();
        Differences(recorded, got, "scenario", builtAt, found);
        Assert.AreEqual(0, found.Count, $"{found.Count} differences:\n{string.Join('\n', found.Take(40))}");
    }
}
