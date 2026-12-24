// src/sim/client.ts: the controllers of the simulation. There is no Web Worker in C#: SimClient runs the host on a thread
// of its own in this process. Messages are delivered asynchronously in both directions, as postMessage does.
namespace Fs.Solver.Sim;

public abstract class ProtocolController : ISimController
{
    protected volatile bool Disposed;

    // Listeners: each list is replaced, never changed, so an emit walks the listeners there were when it began.
    Action<Insight[]>[] _ready = [];
    Action<SimSnapshot>[] _snapshot = [];
    Action<SimStatus>[] _status = [];
    Action<string>[] _error = [];
    Action<double>[] _rewound = [];

    /// <summary>Guards the listeners and the waiting calls.</summary>
    readonly object _gate = new();
    readonly Dictionary<double, TaskCompletionSource<CellExplanation>> _pendingExplain = new();
    double _reqId = 1;
    TaskCompletionSource<Insight[]>? _readyWaiter;

    protected abstract void Send(ToWorker msg);

    /// <summary>Handle one message from the simulation.</summary>
    protected virtual void Receive(FromWorker msg)
    {
        if (Disposed) return;
        switch (msg)
        {
            case FromWorker.Ready ready:
                Emit(_ready, ready.ForecastInsights);
                TakeReadyWaiter()?.TrySetResult(ready.ForecastInsights);
                break;
            case FromWorker.Snapshot snapshot:
                Emit(_snapshot, snapshot.SimSnapshot);
                break;
            case FromWorker.Status status:
                Emit(_status, new SimStatus { Time = status.Time, Running = status.Running, Speed = status.Speed, Until = status.Until });
                break;
            case FromWorker.Rewound rewound:
                Emit(_rewound, rewound.Time);
                break;
            case FromWorker.Explain explain:
            {
                TaskCompletionSource<CellExplanation>? p;
                lock (_gate)
                {
                    if (!_pendingExplain.Remove(explain.ReqId, out p)) break;
                }
                p.TrySetResult(explain.Explanation);
                break;
            }
            case FromWorker.Error error:
                Emit(_error, error.Message);
                TakeReadyWaiter()?.TrySetException(new InvalidOperationException(error.Message));
                RejectExplains(error.Message);
                break;
        }
    }

    TaskCompletionSource<Insight[]>? TakeReadyWaiter()
    {
        lock (_gate)
        {
            TaskCompletionSource<Insight[]>? w = _readyWaiter;
            _readyWaiter = null;
            return w;
        }
    }

    void RejectExplains(string message)
    {
        TaskCompletionSource<CellExplanation>[] waiting;
        lock (_gate)
        {
            waiting = [.. _pendingExplain.Values];
            _pendingExplain.Clear();
        }
        foreach (TaskCompletionSource<CellExplanation> p in waiting) p.TrySetException(new InvalidOperationException(message));
    }

    static void Emit<T>(Action<T>[] listeners, T value)
    {
        foreach (Action<T> cb in listeners)
        {
            try
            {
                cb(value);
            }
            catch (Exception e)
            {
                // A failing listener must not break the others or the message pump.
                Console.Error.WriteLine($"[FireSim] sim listener failed: {e}");
            }
        }
    }

    public virtual Task<Insight[]> Init(ScenarioData scenario)
    {
        var waiter = new TaskCompletionSource<Insight[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<Insight[]>? old;
        lock (_gate)
        {
            old = _readyWaiter;
            _readyWaiter = waiter;
        }
        old?.TrySetException(new InvalidOperationException("superseded by a new init"));
        Send(new ToWorker.Init { Scenario = scenario });
        return waiter.Task;
    }

    public virtual void Run(double until) => Send(new ToWorker.Run { Until = until });
    public virtual void Pause() => Send(new ToWorker.Pause());
    public virtual void Ignite(Ignition ignition) => Send(new ToWorker.Ignite { Ignition = ignition });
    public virtual void Edit(ScenarioEdit edit, double time) => Send(new ToWorker.Edit { ScenarioEdit = edit, Time = time });
    public virtual void RemoveEdit(string id) => Send(new ToWorker.RemoveEdit { Id = id });
    public virtual void RemoveIgnition(string id) => Send(new ToWorker.RemoveIgnition { Id = id });
    public virtual void Rewind(double time) => Send(new ToWorker.Rewind { Time = time });
    public virtual void SetOption(SimOptionKey key, SimOptionValue value) => Send(new ToWorker.SetOption { Key = key, Value = value });
    public virtual void SetQuality(QualityTier tier) => Send(new ToWorker.SetQuality { Tier = tier });

    /// <summary>time (s, optional): explain the state at that view time (&lt;= the simulation time).</summary>
    public virtual Task<CellExplanation> Explain(double x, double y, double? time = null)
    {
        var waiter = new TaskCompletionSource<CellExplanation>(TaskCreationOptions.RunContinuationsAsynchronously);
        double reqId;
        lock (_gate)
        {
            reqId = _reqId++;
            _pendingExplain[reqId] = waiter;
        }
        Send(new ToWorker.Explain { X = x, Y = y, ReqId = reqId, Time = time is double t && double.IsFinite(t) ? t : null });
        return waiter.Task;
    }

    public Action OnReady(Action<Insight[]> cb) => On(() => _ready, v => _ready = v, cb);
    public Action OnSnapshot(Action<SimSnapshot> cb) => On(() => _snapshot, v => _snapshot = v, cb);
    public Action OnStatus(Action<SimStatus> cb) => On(() => _status, v => _status = v, cb);
    public Action OnError(Action<string> cb) => On(() => _error, v => _error = v, cb);
    public Action OnRewound(Action<double> cb) => On(() => _rewound, v => _rewound = v, cb);

    /// <summary>Add a listener (once, as a set does) and give back the way to take it off.</summary>
    Action On<T>(Func<T[]> get, Action<T[]> set, T cb) where T : Delegate
    {
        lock (_gate)
        {
            if (!get().Contains(cb)) set([.. get(), cb]);
        }
        return () =>
        {
            lock (_gate) set([.. get().Where(x => !x.Equals(cb))]);
        };
    }

    public virtual void Dispose()
    {
        Disposed = true;
        RejectExplains("disposed");
        TakeReadyWaiter()?.TrySetException(new InvalidOperationException("disposed"));
    }
}

/// <summary>
/// The controller that runs the host in the caller's context: on its synchronisation context when it has one, else one
/// action at a time on the thread pool. Snapshot arrays are handed over without copying.
/// </summary>
public sealed class LocalSimController : ProtocolController, IHostPort
{
    readonly SimHost _host;
    readonly Action<Action> _task;
    readonly Action<Action> _microtask;
    readonly MessageLoop? _loop;

    public LocalSimController(SimHostOptions? opts = null)
    {
        SynchronizationContext? context = SynchronizationContext.Current;
        if (context is null)
        {
            var loop = _loop = new MessageLoop(ownThread: false);
            _task = loop.Post;
            _microtask = loop.PostMicro;
        }
        else
        {
            _task = fn => context.Post(static s => ((Action)s!)(), fn);
            _microtask = _task;
        }
        _host = new SimHost(this, new SimHostOptions
        {
            Schedule = opts?.Schedule ?? _task,
            Clock = opts?.Clock,
            Transfer = false,
            Simulation = opts?.Simulation,
            ChunkMs = opts?.ChunkMs,
        });
    }

    /// <summary>The simulation (tests, developer panel).</summary>
    public Simulation? Simulation => _host.Simulation;

    void IHostPort.Post(FromWorker msg) => _microtask(() => Receive(msg));

    // Asynchronous like postMessage, so callers never re-enter the simulation from a listener.
    protected override void Send(ToWorker msg)
    {
        if (Disposed) return;
        _task(() => _host.Handle(msg));
    }

    public override void Dispose()
    {
        base.Dispose();
        _host.Dispose();
        _loop?.Stop();
    }

    /// <summary>The scenario without the display-only places context, which the simulation never reads.</summary>
    public static ScenarioData WithoutContext(ScenarioData scenario)
    {
        if (scenario.Context is null) return scenario;
        ScenarioData rest = scenario.Copy();
        rest.Context = null;
        return rest;
    }
}

/// <summary>
/// The default controller. There is no Web Worker in C#: the host has its own thread (<see cref="InWorker"/>). Messages
/// from the simulation arrive on the synchronisation context of the thread that made the controller, else on that thread
/// of the host. The scenario is shared, not copied: do not change it after Init.
/// </summary>
public sealed class SimClient : ProtocolController, IHostPort
{
    readonly MessageLoop _worker = new(ownThread: true);
    readonly SynchronizationContext? _context = SynchronizationContext.Current;
    readonly SimHost _host;

    public SimClient(SimHostOptions? opts = null)
    {
        _host = new SimHost(this, new SimHostOptions
        {
            Schedule = opts?.Schedule ?? _worker.Post,
            Clock = opts?.Clock,
            Transfer = false,
            Simulation = opts?.Simulation,
            ChunkMs = opts?.ChunkMs,
        });
    }

    /// <summary>True when the simulation runs on a thread of its own.</summary>
    public bool InWorker => true;

    void IHostPort.Post(FromWorker msg)
    {
        if (_context is null) _worker.PostMicro(() => Receive(msg));
        else _context.Post(_ => Receive(msg), null);
    }

    protected override void Send(ToWorker msg)
    {
        if (Disposed) return;
        ToWorker sent = msg is ToWorker.Init init ? new ToWorker.Init { Scenario = LocalSimController.WithoutContext(init.Scenario) } : msg;
        _worker.Post(() => _host.Handle(sent));
    }

    public override void Dispose()
    {
        base.Dispose();
        // Stop first: the host's Dispose waits for the chunk in progress.
        _worker.Stop();
        _host.Dispose();
    }
}
