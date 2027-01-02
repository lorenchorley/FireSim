// src/sim/host.ts: the message loop that runs a simulation in chunks. Every handler is guarded: an exception becomes an
// 'error' message and stops the run. snapshotTransferables has no C# equivalent (no buffer transfer between threads).
using System.Diagnostics;

namespace Fs.Solver.Sim;

public interface IHostPort
{
    void Post(FromWorker msg);
}

public sealed class SimHostOptions
{
    /// <summary>Yield and call the action later.</summary>
    public Action<Action>? Schedule { get; set; }
    /// <summary>Wall clock (ms).</summary>
    public Func<double>? Clock { get; set; }
    public bool? Transfer { get; set; }
    /// <summary>Extra Simulation options. Its hooks and clock are replaced by the host.</summary>
    public SimulationOptions? Simulation { get; set; }
    public double? ChunkMs { get; set; }
}

public sealed class SimHost
{
    readonly IHostPort _port;
    readonly SimHostOptions _o;
    readonly Action<Action> _schedule;
    readonly Func<double> _clock;
    readonly double _chunkMs;
    /// <summary>One handler at a time, whatever thread the schedule uses.</summary>
    readonly object _gate = new();

    Simulation? _sim;
    Queue<ToWorker> _queue = new();
    double _until;
    bool _running;
    bool _scheduled;
    volatile bool _disposed;
    double _lastStatus = double.NegativeInfinity;
    /// <summary>Whether the last 'status' posted said the host was busy (so an idle report is owed when it stops).</summary>
    bool _postedBusy;
    double _speed;

    public SimHost(IHostPort port, SimHostOptions? o = null)
    {
        _port = port;
        _o = o ?? new SimHostOptions();
        _schedule = _o.Schedule ?? DefaultSchedule();
        _clock = _o.Clock ?? (() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        _chunkMs = _o.ChunkMs ?? SimParams.ChunkMs;
    }

    static Action<Action> DefaultSchedule()
    {
        SynchronizationContext? context = SynchronizationContext.Current;
        if (context is not null) return fn => context.Post(static s => ((Action)s!)(), fn);
        return fn => ThreadPool.QueueUserWorkItem(static f => f(), fn, preferLocal: false);
    }

    /// <summary>The simulation (after init), for tests and the developer panel.</summary>
    public Simulation? Simulation => _sim;

    public void Dispose()
    {
        _disposed = true;
        lock (_gate)
        {
            _running = false;
            _sim = null;
            _queue.Clear();
        }
    }

    public void Handle(ToWorker msg)
    {
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                Dispatch(msg);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }
    }

    void Dispatch(ToWorker msg)
    {
        switch (msg)
        {
            case ToWorker.Init init:
                Init(init.Scenario);
                return;
            case ToWorker.Run run:
                _until = Math.Max(0, run.Until);
                if (_sim is null) return;
                _running = true;
                Status(true);
                Kick();
                return;
            case ToWorker.Pause:
                _running = false;
                // Idle now: make sure the receiver holds a picture of exactly the time reached.
                _sim?.EmitRunEnd();
                if (_sim is not null) Status(true);
                return;
        }
        Simulation? sim = _sim;
        if (sim is null || !sim.IsReady)
        {
            _queue.Enqueue(msg);
            if (sim is not null) Kick();
            return;
        }
        Apply(sim, msg);
    }

    void Apply(Simulation sim, ToWorker msg)
    {
        switch (msg)
        {
            case ToWorker.Ignite ignite:
                sim.Ignite(ignite.Ignition);
                break;
            case ToWorker.Edit edit:
                sim.Edit(edit.ScenarioEdit, edit.Time);
                break;
            case ToWorker.RemoveEdit remove:
                sim.RemoveEdit(remove.Id);
                break;
            case ToWorker.RemoveIgnition remove:
                sim.RemoveIgnition(remove.Id);
                break;
            case ToWorker.SetOption option:
                sim.SetOption(option.Key, option.Value);
                break;
            case ToWorker.SetQuality quality:
                sim.SetQuality(quality.Tier);
                break;
            case ToWorker.Rewind rewind:
                sim.Rewind(rewind.Time);
                // Run again to the rewind point (the receiver asks for more with 'run').
                _until = Math.Max(sim.Time, rewind.Time);
                break;
            case ToWorker.Explain explain:
            {
                CellExplanation ex = sim.Explain(explain.X, explain.Y, explain.Time);
                _port.Post(new FromWorker.Explain { ReqId = explain.ReqId, Explanation = ex });
                return;
            }
            default:
                return;
        }
        // Replays (rewind, edits in the past) run even while paused: the state must reach the logical "now".
        if (sim.Time < sim.LogicalNow - 1e-6) _until = Math.Max(_until, sim.LogicalNow);
        if (sim.Time < _until - 1e-6) Kick();
    }

    void Init(ScenarioData scenario)
    {
        _running = false;
        _queue.Clear();
        _sim = null;
        SimulationOptions extra = _o.Simulation ?? new SimulationOptions();
        var sim = new Simulation(scenario, new SimulationOptions
        {
            Tier = extra.Tier,
            SkipSpinUp = extra.SkipSpinUp,
            PerfStats = extra.PerfStats,
            MinSnapshotWallMs = extra.MinSnapshotWallMs ?? SimParams.SnapshotMinWallMs,
            TestHooks = extra.TestHooks,
            Spread = extra.Spread,
            Threads = extra.Threads,
            HeadFire = extra.HeadFire,
            Derived = extra.Derived,
            ExplainFactory = extra.ExplainFactory,
            Clock = _clock,
            Hooks = new SimulationHooks
            {
                Snapshot = PostSnapshot,
                Rewound = time => _port.Post(new FromWorker.Rewound { Time = time }),
            },
        });
        _sim = sim;
        _port.Post(new FromWorker.Ready { ForecastInsights = sim.ForecastInsights });
        PostSnapshot(sim.Snapshot());
        Kick();
    }

    void PostSnapshot(SimSnapshot s) => _port.Post(new FromWorker.Snapshot { SimSnapshot = s });

    void Kick()
    {
        if (_scheduled || _disposed) return;
        _scheduled = true;
        _schedule(() =>
        {
            lock (_gate)
            {
                _scheduled = false;
                try
                {
                    Loop();
                }
                catch (Exception e)
                {
                    Fail(e);
                }
            }
        });
    }

    /// <summary>One chunk: spin-up, queued messages, then whole steps until the wall budget is used.</summary>
    void Loop()
    {
        Simulation? sim = _sim;
        if (sim is null || _disposed) return;
        double start = _clock();
        double deadline = start + _chunkMs;
        if (!sim.IsReady)
        {
            sim.SpinUp(deadline);
            if (!sim.IsReady)
            {
                Kick();
                return;
            }
            // The first picture was made before the spin-up. This one replaces it (same time): it has the settled air and
            // the tier that Auto chose.
            PostSnapshot(sim.Snapshot());
        }
        while (_queue.Count > 0 && sim.IsReady) Apply(sim, _queue.Dequeue());
        bool replaying = sim.Time < sim.LogicalNow - 1e-6;
        // A replay that nobody asked to run on (paused: an edit or rewind in the past) stops at the logical now.
        double target = Math.Min(sim.Duration, _running ? (replaying ? Math.Max(_until, sim.LogicalNow) : _until) : sim.LogicalNow);
        bool active = (_running || replaying) && sim.Time < target - 1e-6;
        if (!active)
        {
            // Throttled reports can drop the one that says "stopped": make sure the last report is the idle one.
            if (_postedBusy && !_running && !replaying) Status(true);
            if (_running && sim.Time >= Math.Min(_until, sim.Duration) - 1e-6)
            {
                _running = false;
                sim.EmitRunEnd();
                Status(true);
            }
            return;
        }
        double t0 = sim.Time;
        bool reached = sim.Advance(target, _clock() > deadline ? _clock() + 1 : deadline);
        double wall = Math.Max(1e-3, _clock() - start);
        double sp = (sim.Time - t0) / (wall / 1000);
        _speed = _speed > 0 ? 0.7 * _speed + 0.3 * sp : sp;
        if (reached && sim.Time >= Math.Min(_until, sim.Duration) - 1e-6 && sim.Time >= sim.LogicalNow - 1e-6)
        {
            _running = false;
            sim.EmitRunEnd();
            Status(true);
            return;
        }
        Status(false);
        Kick();
    }

    void Status(bool force)
    {
        Simulation? sim = _sim;
        if (sim is null) return;
        double now = _clock();
        if (!force && now - _lastStatus < SimParams.StatusIntervalMs) return;
        _lastStatus = now;
        bool replaying = sim.Time < sim.LogicalNow - 1e-6;
        _postedBusy = _running || replaying;
        _port.Post(new FromWorker.Status { Time = sim.Time, Running = _postedBusy, Speed = _speed, Until = _until });
    }

    void Fail(Exception e)
    {
        _running = false;
        string message = e.Message;
        if (e.StackTrace is { } stack) message += "\n" + string.Join('\n', stack.Split('\n').Take(3).Select(l => l.TrimEnd('\r')));
        _port.Post(new FromWorker.Error { Message = message });
    }
}
