// What the carried-over engine tests share: a run with its snapshots, the bundled demo sites, and comparisons of runs.
using Fs.Explain;
using Fs.Scenario;
using Fs.Scenario.Data;
using Fs.Solver.Core;
using Fs.Solver.Sim;

namespace Fs.Solver.Tests.SimRuns;

/// <summary>A simulation with its snapshots (by time) and rewound notices collected.</summary>
internal sealed class Run
{
    public required Simulation Sim { get; init; }
    public readonly SortedDictionary<double, SimSnapshot> Snaps = [];
    public readonly List<double> Rewound = [];
    public readonly List<Insight> Insights = [];

    /// <param name="keep">What is kept of each snapshot (all of it when null).</param>
    public static Run Start(ScenarioData sc, SimulationOptions? o = null, Func<SimSnapshot, SimSnapshot>? keep = null)
    {
        SimulationOptions options = o ?? new SimulationOptions();
        Run? run = null;
        options.ExplainFactory ??= InsightEngine.Create;
        options.Hooks = new SimulationHooks
        {
            Snapshot = s =>
            {
                run!.Snaps[s.Time] = keep?.Invoke(s) ?? s;
                run.Insights.AddRange(s.Insights);
            },
            Rewound = t => run!.Rewound.Add(t),
        };
        run = new Run { Sim = new Simulation(sc, options) };
        return run;
    }

    public static Run To(ScenarioData sc, double until, SimulationOptions? o = null)
    {
        Run r = Start(sc, o);
        r.Sim.SpinUp();
        r.Sim.Advance(until);
        return r;
    }

    public SimStats Stats(double t) => Snaps[t].Stats;

    public static double[] Every(double from, double to, double step = 60) =>
        [.. Enumerable.Range(0, (int)Math.Floor((to - from) / step) + 1).Select(i => from + i * step)];

    /// <summary>The names of the parts of two snapshots that differ.</summary>
    public static string[] Parts(SimSnapshot a, SimSnapshot b)
    {
        var pa = Hash.SnapshotPartHashes(a);
        var pb = Hash.SnapshotPartHashes(b);
        return [.. pa.Keys.Union(pb.Keys).Where(k => !pa.TryGetValue(k, out uint x) || !pb.TryGetValue(k, out uint y) || x != y)];
    }

    /// <summary>The parts of a snapshot that describe the display window, not the physics.</summary>
    public static readonly string[] Windowed = ["insights", "layers", "layers.landing"];

    /// <summary>The two runs hold the same snapshots (every part but <paramref name="ignore"/>, bitwise) at each of <paramref name="times"/>.</summary>
    public static void AssertSame(Run a, Run b, IEnumerable<double> times, string label, string[]? ignore = null)
    {
        foreach (double t in times)
        {
            Assert.IsTrue(a.Snaps.ContainsKey(t) && b.Snaps.ContainsKey(t), $"{label} snapshot at {t}");
            Assert.AreEqual("", string.Join(",", Parts(a.Snaps[t], b.Snaps[t]).Where(k => ignore == null || !ignore.Contains(k))), $"{label} t={t}");
        }
    }

    /// <summary><c>time:hash</c> of every snapshot.</summary>
    public string Trace() => string.Join(' ', Snaps.Select(s => $"{s.Key}:{Hash.SnapshotHash(s.Value)}"));
}

/// <summary>src/sim/testing/scenarios.ts, the demo sites through the scenario builder, offline.</summary>
internal static class DemoScenarios
{
    static readonly Dictionary<string, ScenarioData> Cache = [];
    static readonly Lock Gate = new();

    static string PublicFolder()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "public", "demo"))) return Path.Combine(d.FullName, "public") + Path.DirectorySeparatorChar;
        throw new DirectoryNotFoundException("public/demo was not found above the test folder");
    }

    /// <summary>The returned object is shared: do not change it.</summary>
    public static ScenarioData Demo(string site = "katoomba", string preset = "hot-nw-sw-change", string? replay = null, (int Y, int M, int D, int H)? startCivil = null,
        double duration = 3 * 3600, double extent = 9000, TierRequest? tier = null, SimOptionsPatch? options = null)
    {
        SimOptionsPatch patch = options ?? new SimOptionsPatch();
        patch.Tier ??= tier;
        var (y, m, d, h) = startCivil ?? (2025, 12, 20, 11);
        string key = System.Text.Json.JsonSerializer.Serialize(new { site, preset, replay, y, m, d, h, duration, extent, patch });
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out ScenarioData? s)) return s;
            Assets.SetNodePublicDir(PublicFolder());
            DemoSite demo = DemoSites.All.FirstOrDefault(x => x.Id == site) ?? DemoSites.All[0];
            WeatherMode weather = replay != null
                ? new WeatherMode.Replay { ReplayId = replay }
                : new WeatherMode.Preset { PresetId = preset, Start = Time.CivilToUtc(y, m, d, h) };
            s = Build.BuildScenario(new ScenarioRequest
            {
                Centre = demo.Centre, Extent = extent, DemoSiteId = site, Weather = weather, Duration = duration, Online = false, Options = patch,
            }).GetAwaiter().GetResult();
            Cache[key] = s;
            return s;
        }
    }

    /// <summary>A shallow copy with other ignitions and options (the arrays are shared; the engine never changes them).</summary>
    public static ScenarioData WithIgnitions(ScenarioData s, Ignition[] ignitions, Action<SimOptions>? options = null)
    {
        ScenarioData c = s.Copy();
        c.Ignitions = ignitions;
        c.Options = s.Options.Copy();
        options?.Invoke(c.Options);
        return c;
    }

    /// <summary>Local coordinates (m) of cell k.</summary>
    public static (double X, double Y) CellXY(Fs.Solver.Core.Terrain t, int k)
    {
        GridSpec g = t.Grid;
        int i = k % g.Nx;
        int j = (k - i) / g.Nx;
        return (g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize);
    }

    /// <summary>Cell index of local (x, y): nearest, clamped.</summary>
    public static int CellOf(Fs.Solver.Core.Terrain t, double x, double y)
    {
        GridSpec g = t.Grid;
        int i = (int)Math.Clamp(FsConv.Round((x - g.X0) / g.CellSize), 0, g.Nx - 1);
        int j = (int)Math.Clamp(FsConv.Round((y - g.Y0) / g.CellSize), 0, g.Ny - 1);
        return j * g.Nx + i;
    }
}
