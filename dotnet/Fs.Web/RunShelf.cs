// The runs of the test pages under /dev/: recorded runs in a folder (--runs=FOLDER, one folder per run with init.bin and
// snap-SECONDS.bin) and two runs of the demo engine. Test host only.
using System.Collections.Concurrent;
using Fs.App;
using Fs.App.Analysis;
using Fs.App.Contracts;
using Fs.App.Mock;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;

namespace Fs.Web;

public sealed class RunShelf(IConfiguration configuration, IFrameEncoder frames)
{
    public const string Demo = "demo";
    public const string DemoMoved = "demo-moved";
    private readonly string? _folder = configuration["runs"];
    private readonly ConcurrentDictionary<string, Lazy<Task<(ScenarioData Scenario, IStoredRun Run)>>> _made = [];

    public IReadOnlyList<string> Names =>
        [.. _folder is not null && Directory.Exists(_folder) ? Directory.GetDirectories(_folder).Where(d => File.Exists(Path.Combine(d, "init.bin"))).Select(d => Path.GetFileName(d)!).Order().ToArray() : Array.Empty<string>(), Demo, DemoMoved];

    /// <summary>Only a name of the list opens a run: the name comes from the address of the page.</summary>
    public Task<(ScenarioData Scenario, IStoredRun Run)> Open(string? name)
    {
        var known = Names.Contains(name) ? name! : Names[0];
        return _made.GetOrAdd(known, n => new(() => n is Demo or DemoMoved ? Calculate(n, n == Demo ? 0 : 400) : Recorded(n))).Value;
    }

    /// <summary>The solver's codec: the screens' own encoder refuses a member of the recorded scenarios.</summary>
    public static byte[] ScenarioFrame(ScenarioData scenario) => Codec.EncodeValue(new OrderedDictionary<string, object?> { ["scenario"] = scenario });

    private async Task<(ScenarioData, IStoredRun)> Recorded(string name)
    {
        var run = new FolderRun(Path.Combine(_folder!, name));
        return (await run.Scenario(), run);
    }

    /// <summary>Two hours of the demo engine; the second run starts its fire further east.</summary>
    private async Task<(ScenarioData, IStoredRun)> Calculate(string name, double east)
    {
        const double end = 7200;
        var scenario = await new MockScenarioBuilder(new SystemClock()) { Pace = 0 }.BuildScenario(new ScenarioRequest
        {
            Name = "Katoomba", Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba",
            Weather = new WeatherMode.Preset("hot-nw-sw-change", Format.ZonedTime("2026-01-15", 11)), Duration = end,
        }, _ => { });
        var run = new MemoryRun(name, frames);
        var done = new TaskCompletionSource();
        using var sim = new MockSimController();
        sim.OnSnapshot(s =>
        {
            run.Add(s);
            if (s.Time >= end) done.TrySetResult();
        });
        await sim.Init(scenario);
        sim.Ignite(new Ignition { Id = "i1", Kind = IgnitionKind.Point, Points = [(-800 + east, -600)], Time = 0, Origin = IgnitionOrigin.Observed, Radius = 60 });
        sim.Run(end);
        await done.Task;
        return (scenario, run);
    }
}
