// The scripted engine, the map and the animation clock of the session tests. From src/ui/session.timeline.test.ts.
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

/// <summary>
/// An engine the test drives: Run starts a run, Produce computes the next display step (or the run-end snapshot at the first
/// 10 s solver mark at or after the target), like the real host, then reports that it stopped.
/// </summary>
internal sealed class FakeEngine : ISimController
{
    public readonly List<(string Name, object[] Args)> Calls = [];
    public double Time;
    public double Until;
    public bool Running;
    public double Step = 60;
    public double Duration = 7200;
    public readonly Dictionary<double, Insight[]> InsightsAt = [];
    public Insight[] Forecast = [];
    /// <summary>Do not report the start of a run (the test sends the report itself).</summary>
    public bool DeferRunStatus;
    public bool Disposed;

    private event Action<Insight[]>? Ready;
    private event Action<SimSnapshot>? Snapshot;
    private event Action<SimStatus>? Status;
    private event Action<string>? Error;
    private event Action<double>? Rewound;

    /// <summary>Set it to decide when and how the engine's start ends.</summary>
    public TaskCompletionSource<Insight[]>? Starting { get; init; }

    public Task<Insight[]> Init(ScenarioData scenario) => Starting?.Task ?? Task.FromResult(Forecast);

    public void Run(double until)
    {
        Calls.Add(("run", [until]));
        Until = Math.Min(until, Duration);
        Running = true;
        if (!DeferRunStatus) EmitStatus(Time, true, 500, until);
    }

    public void Pause()
    {
        Calls.Add(("pause", []));
        Running = false;
        EmitStatus(Time, false, 0, Until);
    }

    public void Ignite(Ignition ignition) => Calls.Add(("ignite", [ignition]));
    public void Edit(ScenarioEdit edit, double time) => Calls.Add(("edit", [edit, time]));
    public void RemoveEdit(string id) => Calls.Add(("removeEdit", [id]));
    public void RemoveIgnition(string id) => Calls.Add(("removeIgnition", [id]));

    public void Rewind(double time)
    {
        Calls.Add(("rewind", [time]));
        Time = Math.Floor(time / Step) * Step;
        EmitRewound(time);
    }

    public void SetOption(SimOptionKey key, SimOptionValue value)
    {
        Calls.Add(("setOption", [key, value.Flag is { } flag ? (object)flag : value.Number]));
        if (key == SimOptionKey.SnapshotInterval) Step = value.Number;
    }

    public void SetQuality(QualityTier tier) => Calls.Add(("setQuality", [tier]));
    public Task<CellExplanation> Explain(double x, double y, double? time = null) => throw new NotSupportedException();

    public Action OnReady(Action<Insight[]> cb)
    {
        Ready += cb;
        return () => Ready -= cb;
    }

    public Action OnSnapshot(Action<SimSnapshot> cb)
    {
        Snapshot += cb;
        return () => Snapshot -= cb;
    }

    public Action OnStatus(Action<SimStatus> cb)
    {
        Status += cb;
        return () => Status -= cb;
    }

    public Action OnError(Action<string> cb)
    {
        Error += cb;
        return () => Error -= cb;
    }

    public Action OnRewound(Action<double> cb)
    {
        Rewound += cb;
        return () => Rewound -= cb;
    }

    public void EmitReady(Insight[] insights) => Ready?.Invoke(insights);
    public void EmitStatus(double time, bool running, double speed, double? until = null) =>
        Status?.Invoke(new SimStatus { Time = time, Running = running, Speed = speed, Until = until });
    public void EmitError(string message) => Error?.Invoke(message);
    public void EmitRewound(double time) => Rewound?.Invoke(time);
    public void Emit(SimSnapshot snapshot) => Snapshot?.Invoke(snapshot);

    public void Dispose() => Disposed = true;

    public List<string> Names() => Calls.Select(c => c.Name).ToList();
    public List<double> Runs() => Calls.Where(c => c.Name == "run").Select(c => (double)c.Args[0]).ToList();

    public void Produced(double time) => Emit(Make.Snapshot(time, InsightsAt.GetValueOrDefault(time, [])));

    /// <summary>Compute one more display step while running; ends the run at the target.</summary>
    public bool Produce()
    {
        if (!Running) return false;
        var nextMark = (Math.Floor(Time / Step + 1e-9) + 1) * Step;
        if (nextMark >= Until - 1e-9)
        {
            var reached = Math.Min(Duration, Math.Ceiling(Until / 10 - 1e-9) * 10);
            Time = Math.Max(Time, reached);
            Produced(Time);
            Running = false;
            EmitStatus(Time, false, 0, Until);
            return false;
        }

        Time = nextMark;
        Produced(nextMark);
        return true;
    }

    public void ProduceAll()
    {
        while (Produce())
        {
        }
    }

    /// <summary>The snapshot at 0 and a computed history up to t (paused).</summary>
    public void History(double t)
    {
        Produced(0);
        for (var x = Step; x <= t; x += Step)
        {
            Time = x;
            Produced(x);
        }

        Time = t;
    }
}

internal sealed class FakeView : ISessionView
{
    public readonly List<double> Updates = [];
    public List<Insight> Insights = [];
    public List<Ignition> Ignitions = [];
    public void Update(SimSnapshot snapshot) => Updates.Add(snapshot.Time);
    public void SetInsights(IReadOnlyList<Insight> insights) => Insights = [.. insights];
    public void SetIgnitions(IReadOnlyList<Ignition> ignitions, IReadOnlyList<SpotFire> spots) => Ignitions = [.. ignitions];
}

/// <summary>A manual animation-frame clock.</summary>
internal sealed class ManualFrames : IFrameClock
{
    private List<Action<double>?> _frames = [];
    public double Wall = 1000;

    public double Now() => Wall;

    public Action Request(Action<double> frame)
    {
        var list = _frames;
        var i = list.Count;
        list.Add(frame);
        return () => list[i] = null;
    }

    /// <summary>Run the pending frames after ms of wall time.</summary>
    public void Frame(double ms)
    {
        Wall += ms;
        var due = _frames;
        _frames = [];
        foreach (var f in due) f?.Invoke(Wall);
    }
}

internal static class Make
{
    public static readonly GridSpec Grid = new() { Nx = 2, Ny = 2, CellSize = 10, X0 = 0, Y0 = 0, Origin = new LatLon { Lat = 0, Lon = 0 } };

    public static WeatherHour Hour(double time) => new() { Time = time, Temperature = 30, RelativeHumidity = 20, WindSpeed10 = 30, WindDir10 = 315 };

    public static SimStats Stats(double time, double burnt = 0) => new()
    {
        Time = time, BurntAreaHa = burnt, BurningCells = 0, PerimeterKm = 0, MaxRos = 0, MaxIntensity = 0, HeadDir = 0, HeadRos = 0,
        ActiveEmbers = 0, SpotFires = 0, EmbersLeftDomain = 0, ConvectiveNumber = 0, Weather = Hour(0), DeadFuelMoistureMean = 8, Ffdi = 20, FireDangerRating = "High", MsPerSimMinute = 1,
    };

    public static SimSnapshot Snapshot(double time, Insight[]? insights = null) => new()
    {
        Time = time,
        Fire = new FireField
        {
            Grid = Grid, ArrivalTime = [], BurnState = [], Ros = [], Intensity = [], FlameHeight = [], SpreadDir = [], Driver = [], Phase = [],
        },
        Moisture = [],
        Embers = new EmberParticles { Count = 0, Data = [] },
        SpotFires = [],
        Stats = Stats(time, time / 60),
        Insights = insights ?? [],
    };

    public static ScenarioData Scenario(double duration = 7200, ScenarioEdit[]? edits = null) => new()
    {
        Id = "s",
        Name = "s",
        Origin = new LatLon { Lat = 0, Lon = 0 },
        Extent = 3000,
        Terrain = null!,
        Fuel = null!,
        Weather = new WeatherSeries { Kind = default, Source = "test", Location = new LatLon { Lat = 0, Lon = 0 }, Timezone = "Australia/Sydney", Hours = [Hour(0), Hour(86_400_000)] },
        StartTime = 0,
        Duration = duration,
        Ignitions = [],
        Edits = edits ?? [],
        Options = new SimOptions
        {
            Seed = 1, FireCellSize = 30, AtmosCellSize = 200, AtmosLevels = 20, AtmosTop = 3000, Coupling = 1, Embers = true, MaxEmbers = 1000,
            MountainPhenomena = true, SnapshotInterval = 60,
        },
    };

    public static Insight Card(string id, double time, InsightSeverity severity = InsightSeverity.Watch, InsightKind kind = InsightKind.General) =>
        new() { Id = id, Kind = kind, Severity = severity, Time = time, X = time * 7, Y = 0, Title = id, Body = "", Factors = [] };

    public static Ignition Mark(string id) => new() { Id = id, Kind = IgnitionKind.Point, Points = [(0, 0)], Origin = IgnitionOrigin.Observed, Time = 0 };
}
