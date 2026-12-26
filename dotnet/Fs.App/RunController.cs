// The controller of a run started on the desktop engine. The session holds it for the whole run; what it forwards to can change
// once, from the desktop link to this device's engine ("Continue on this device"), with no listener to move. It keeps the order
// the person's marks were sent in, holds the standby engine made while the host was up, and starts a new engine on the side:
// only Commit makes it the target. From src/ui/runController.ts.
namespace Fs.App;

/// <summary>
/// Is a standby engine still any use? One that reported an error before it was asked anything is not: a restart then makes a
/// fresh engine at once instead of waiting for one that cannot answer.
/// </summary>
public sealed class StandbyWatch
{
    private volatile bool _bad;
    private readonly Action _stop;

    internal StandbyWatch(ISimController engine) => _stop = engine.OnError(_ => _bad = true);

    public bool Bad() => _bad;

    public void Stop() => _stop();
}

public sealed class SwitchableController : ISimController
{
    private sealed class Listeners<T>
    {
        private readonly List<Action<T>> _all = [];

        public Action Add(Action<T> cb)
        {
            _all.Add(cb);
            return () => _all.Remove(cb);
        }

        public void Emit(T value)
        {
            foreach (var cb in _all.ToArray()) cb(value);
        }

        public void Clear() => _all.Clear();
    }

    private sealed class Staged
    {
        public required ISimController Engine { get; init; }
        public List<Action> Stops { get; } = [];
        /// <summary>What the engine said while it was on the side, in order.</summary>
        public List<Action> Heard { get; } = [];
    }

    private readonly Listeners<Insight[]> _ready = new();
    private readonly Listeners<SimSnapshot> _snapshot = new();
    private readonly Listeners<SimStatus> _status = new();
    private readonly Listeners<string> _error = new();
    private readonly Listeners<double> _rewound = new();
    private ISimController _target;
    private Action[] _stops;
    private Staged? _staged;
    private StandbyWatch? _watch;
    private int _calls;
    private readonly Dictionary<string, int> _order = [];

    /// <param name="standby">This device's own engine, idle, made in advance (null: there is none).</param>
    public SwitchableController(ISimController target, ISimController? standby = null)
    {
        _target = target;
        Standby = standby;
        _stops = Attach(target);
        _watch = standby is null ? null : WatchStandby(standby);
    }

    public static StandbyWatch WatchStandby(ISimController engine) => new(engine);

    public ISimController? Standby { get; private set; }

    /// <summary>Id of an ignition or an edit to the number of the call that sent it (the newest call for an edit sent again).</summary>
    public IReadOnlyDictionary<string, int> Order => _order;

    /// <summary>What the calls go to now.</summary>
    public ISimController Inner => _target;

    /// <summary>The standby, handed over; null when there is none, or when it reported a failure (it is finished with).</summary>
    public ISimController? TakeStandby()
    {
        var s = Standby;
        var bad = _watch?.Bad() ?? false;
        _watch?.Stop();
        _watch = null;
        Standby = null;
        if (s is not null && bad)
        {
            s.Dispose();
            return null;
        }

        return s;
    }

    private Action[] Attach(ISimController engine) =>
    [
        engine.OnReady(_ready.Emit),
        engine.OnSnapshot(_snapshot.Emit),
        engine.OnStatus(_status.Emit),
        engine.OnError(_error.Emit),
        engine.OnRewound(_rewound.Emit),
    ];

    /// <summary>Start <paramref name="next"/> on the side: the listeners hear nothing from it until <see cref="Commit"/>.</summary>
    public void Stage(ISimController next)
    {
        Abandon();
        var staged = new Staged { Engine = next };
        _staged = staged;
        staged.Stops.Add(next.OnReady(v => staged.Heard.Add(() => _ready.Emit(v))));
        staged.Stops.Add(next.OnSnapshot(v => staged.Heard.Add(() => _snapshot.Emit(v))));
        staged.Stops.Add(next.OnStatus(v => staged.Heard.Add(() => _status.Emit(v))));
        staged.Stops.Add(next.OnError(v => staged.Heard.Add(() => _error.Emit(v))));
        staged.Stops.Add(next.OnRewound(v => staged.Heard.Add(() => _rewound.Emit(v))));
    }

    /// <summary>The staged engine has started: the calls go to it, and the listeners hear what it said, then what it says.</summary>
    public void Commit()
    {
        var s = _staged;
        if (s is null) return;
        _staged = null;
        foreach (var stop in _stops.Concat(s.Stops)) stop();
        var old = _target;
        _target = s.Engine;
        _stops = Attach(_target);
        old.Dispose();
        foreach (var say in s.Heard) say();
    }

    /// <summary>The staged engine could not start: it is finished with, and the controller is as it was.</summary>
    public void Abandon()
    {
        var s = _staged;
        if (s is null) return;
        _staged = null;
        foreach (var stop in s.Stops) stop();
        s.Engine.Dispose();
    }

    /// <summary>The target is gone for a reason it did not report as an engine error (the link's end): heard as one.</summary>
    public void Fail(string message) => _error.Emit(message);

    public Task<Insight[]> Init(ScenarioData scenario) => _target.Init(scenario);
    public void Run(double until) => _target.Run(until);
    public void Pause() => _target.Pause();

    public void Ignite(Ignition ignition)
    {
        _order[ignition.Id] = _calls++;
        _target.Ignite(ignition);
    }

    public void Edit(ScenarioEdit edit, double time)
    {
        _order[edit.Id] = _calls++;
        _target.Edit(edit, time);
    }

    public void RemoveEdit(string id)
    {
        _order.Remove(id);
        _target.RemoveEdit(id);
    }

    public void RemoveIgnition(string id)
    {
        _order.Remove(id);
        _target.RemoveIgnition(id);
    }

    public void Rewind(double time) => _target.Rewind(time);
    public void SetOption(SimOptionKey key, SimOptionValue value) => _target.SetOption(key, value);
    public void SetQuality(QualityTier tier) => _target.SetQuality(tier);
    public Task<CellExplanation> Explain(double x, double y, double? time = null) => _target.Explain(x, y, time);
    public Action OnReady(Action<Insight[]> cb) => _ready.Add(cb);
    public Action OnSnapshot(Action<SimSnapshot> cb) => _snapshot.Add(cb);
    public Action OnStatus(Action<SimStatus> cb) => _status.Add(cb);
    public Action OnError(Action<string> cb) => _error.Add(cb);
    public Action OnRewound(Action<double> cb) => _rewound.Add(cb);

    public void Dispose()
    {
        foreach (var stop in _stops) stop();
        Abandon();
        _ready.Clear();
        _snapshot.Clear();
        _status.Clear();
        _error.Clear();
        _rewound.Clear();
        _watch?.Stop();
        _watch = null;
        Standby?.Dispose();
        Standby = null;
        _target.Dispose();
    }
}
