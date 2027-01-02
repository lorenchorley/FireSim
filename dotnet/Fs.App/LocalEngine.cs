// The real builder and engine in this program (the real modules of src/ui/modules.ts): Fs.Scenario builds on the thread
// pool, and each run of Fs.Solver has a thread of its own. Nothing of either runs on the thread of the screens.
using System.Diagnostics;
using Fs.App.Mock;
using Fs.Explain;
using Fs.Solver;
using Build = Fs.Scenario;

namespace Fs.App;

/// <summary>"?mock=1" gives the demo builder and engine, anything else the real ones.</summary>
public sealed class LocalServiceSource(IClock clock, LookNeeds? looks = null) : IServiceSource
{
    public Services Resolve(bool mock) => mock
        ? new MockServiceSource(clock).Resolve(true)
        : new Services(new ScenarioBuilder(), new LocalControllerFactory(looks: looks), "real", "real");
}

public sealed class ScenarioBuilder : IScenarioBuilder
{
    public Task<ScenarioData> BuildScenario(ScenarioRequest request, Action<BuildProgress> onProgress, CancellationToken cancel = default)
    {
        var asked = ToBuild(request);
        return Task.Run(() => Build.Build.BuildScenario(asked, p => onProgress(FromBuild(p)), cancel), cancel);
    }

    /// <summary>The request of the builder. Only the options that Setup chooses are given: the builder sets the others for the detail level.</summary>
    public static Build.ScenarioRequest ToBuild(ScenarioRequest r) => new()
    {
        Name = r.Name,
        Centre = r.Centre,
        Extent = r.Extent,
        DemoSiteId = r.DemoSiteId,
        Weather = r.Weather switch
        {
            WeatherMode.Now => new Build.WeatherMode.Now(),
            WeatherMode.Forecast f => new Build.WeatherMode.Forecast { Start = f.Start },
            WeatherMode.Past p => new Build.WeatherMode.Past { Start = p.Start },
            WeatherMode.Preset p => new Build.WeatherMode.Preset { PresetId = p.PresetId, Start = p.Start },
            WeatherMode.Replay p => new Build.WeatherMode.Replay { ReplayId = p.ReplayId, Start = p.Start },
            WeatherMode.Manual m => new Build.WeatherMode.Manual { Series = m.Series, Start = m.Start, CloudCover = m.CloudCover, Kbdi = m.Kbdi },
            _ => throw new ArgumentException($"Unknown weather choice {r.Weather.GetType().Name}.", nameof(r)),
        },
        Duration = r.Duration,
        Online = r.Online,
        Now = r.Now,
        BeltKit = r.BeltKit?.Select(b => new Build.BeltKitInput { DryBulb = b.DryBulb, WetBulb = b.WetBulb, WindKmh = b.WindKmh, WindDir = b.WindDir, Time = b.Time }).ToArray(),
        Options = r.Options is not { } o ? null : new Build.SimOptionsPatch
        {
            FireCellSize = o.FireCellSize,
            MaxEmbers = o.MaxEmbers,
            Tier = o.Tier,
            SnapshotInterval = o.SnapshotInterval,
            MaxStepS = o.MaxStepS,
            DesktopDetail = o.DesktopDetail,
        },
    };

    private static BuildProgress FromBuild(Build.BuildProgress p) => new(Wire<Build.BuildStep>.Name(p.Step), p.Fraction, p.Message, p.Warnings,
        p.Datasets?.Select(d => new BuildDatasetProgress(d.Id, d.Requests, d.Failures, d.Bytes, d.NetworkBytes, d.NetworkUnmeasuredBytes, d.CacheBytes, d.PackBytes, d.BundledBytes)).ToList());
}

public sealed class LocalControllerFactory(int? threads = null, LookNeeds? looks = null) : ISimControllerFactory
{
    /// <summary>Threads of one run: all cores but one, at most four. The results do not depend on it.</summary>
    public static int DefaultThreads => Math.Clamp(Environment.ProcessorCount - 1, 1, 4);

    public ISimController CreateController() => new LocalEngine(threads ?? DefaultThreads, looks: looks);
    public ISimController CreateLocalController() => CreateController();
}

/// <summary>
/// SimClient, with an end that does not make the screen wait. SimClient.Dispose waits for the part in progress, which is many
/// seconds while a scenario starts. Here the clock of the simulation stops that part, and the wait is on another thread.
/// Events arrive on the synchronisation context of the maker, as those of SimClient do, and none after Dispose.
/// </summary>
public sealed class LocalEngine : ISimController
{
    /// <summary>From the end of a simulation until its memory is given back: the screen has let go of its pictures, and a pause does not show.</summary>
    private static readonly TimeSpan GiveBackAfter = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource _stop = new();
    private readonly PictureMemory _memory;
    private readonly SimClient _client;
    private readonly SimulationOptions _options;
    private readonly LookNeeds? _looks;

    public LocalEngine(int threads = 1, PictureMemory? memory = null, LookNeeds? looks = null)
    {
        _looks = looks;
        _options = new SimulationOptions { ExplainFactory = InsightEngine.Create, Threads = threads };
        _memory = memory ?? PictureMemory.Shared;
        _client = new SimClient(new SimHostOptions
        {
            Clock = Clock,
            Simulation = _options,
        });
        _memory.SessionStarted();
    }

    private double Clock()
    {
        _stop.Token.ThrowIfCancellationRequested();
        return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }

    public Task<Insight[]> Init(ScenarioData scenario)
    {
        // Asked now and not when the engine was made: an engine can wait for its run.
        _options.Derived = _looks?.Derived;
        return _client.Init(scenario);
    }

    public void Run(double until) => _client.Run(until);
    public void Pause() => _client.Pause();
    public void Ignite(Ignition ignition) => _client.Ignite(ignition);
    public void Edit(ScenarioEdit edit, double time) => _client.Edit(edit, time);
    public void RemoveEdit(string id) => _client.RemoveEdit(id);
    public void RemoveIgnition(string id) => _client.RemoveIgnition(id);
    public void Rewind(double time) => _client.Rewind(time);
    public void SetOption(SimOptionKey key, SimOptionValue value) => _client.SetOption(key, value);
    public void SetQuality(QualityTier tier) => _client.SetQuality(tier);
    public Task<CellExplanation> Explain(double x, double y, double? time = null) => _client.Explain(x, y, time);

    public Action OnReady(Action<Insight[]> cb) => _client.OnReady(Live(cb));
    public Action OnSnapshot(Action<SimSnapshot> cb) => _client.OnSnapshot(Live<SimSnapshot>(s =>
    {
        cb(s);
        _memory.PictureMade();
    }));
    public Action OnStatus(Action<SimStatus> cb) => _client.OnStatus(Live(cb));
    public Action OnError(Action<string> cb) => _client.OnError(Live(cb));
    public Action OnRewound(Action<double> cb) => _client.OnRewound(Live(cb));

    private Action<T> Live<T>(Action<T> cb) => value =>
    {
        if (!_stop.IsCancellationRequested) cb(value);
    };

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        _stop.Cancel();
        _ = Task.Run(async () =>
        {
            _client.Dispose();
            await Task.Delay(GiveBackAfter);
            _memory.SessionEnded();
        });
    }
}
