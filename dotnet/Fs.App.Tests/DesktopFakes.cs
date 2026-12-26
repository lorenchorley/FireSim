// Stand-ins for the desktop link's tests: a controller that records its calls, a link, and an environment of the host object.
using Fs.Solver.Sim.Remote;

namespace Fs.App.Tests;

internal sealed class FakeController : ISimController
{
    private readonly List<Action<string>> _errors = [];
    public List<string> Calls { get; } = [];
    public int Disposed { get; private set; }
    public int Listeners => _errors.Count;
    public ScenarioData? Initialised { get; private set; }
    public Func<Task<Insight[]>> Start { get; set; } = () => Task.FromResult(Array.Empty<Insight>());

    public void Emit(string message)
    {
        foreach (var cb in _errors.ToArray()) cb(message);
    }

    public Task<Insight[]> Init(ScenarioData scenario)
    {
        Initialised = scenario;
        Calls.Add("init");
        return Start();
    }

    public void Run(double until) => Calls.Add("run");
    public void Pause() => Calls.Add("pause");
    public void Ignite(Ignition ignition) => Calls.Add($"ignite {ignition.Id}");
    public void Edit(ScenarioEdit edit, double time) => Calls.Add(FormattableString.Invariant($"edit {edit.Id} {time}"));
    public void RemoveEdit(string id) => Calls.Add($"removeEdit {id}");
    public void RemoveIgnition(string id) => Calls.Add($"removeIgnition {id}");
    public void Rewind(double time) => Calls.Add("rewind");
    public void SetOption(SimOptionKey key, SimOptionValue value) => Calls.Add($"setOption {key}");
    public void SetQuality(QualityTier tier) => Calls.Add("setQuality");
    public Task<CellExplanation> Explain(double x, double y, double? time = null) => throw new NotSupportedException();
    public Action OnReady(Action<Insight[]> cb) => () => { };
    public Action OnSnapshot(Action<SimSnapshot> cb) => () => { };
    public Action OnStatus(Action<SimStatus> cb) => () => { };
    public Action OnRewound(Action<double> cb) => () => { };

    public Action OnError(Action<string> cb)
    {
        _errors.Add(cb);
        return () => _errors.Remove(cb);
    }

    public void Dispose() => Disposed++;
}

internal sealed class FakeLink
{
    private readonly List<Action<string>> _ended = [];
    public FakeController Controller { get; } = new();
    public int Closed { get; private set; }
    public DesktopLink Link { get; }

    public FakeLink(double? rtt = 4.2, bool withOnClosed = false, HostInfo? info = null)
    {
        Link = new DesktopLink
        {
            Controller = Controller,
            Info = info ?? Rig.INFO,
            RttMs = () => rtt,
            Close = () => Closed++,
            OnClosed = withOnClosed ? cb => { _ended.Add(cb); return () => _ended.Remove(cb); } : null,
        };
    }

    public void End(string reason)
    {
        foreach (var cb in _ended.ToArray()) cb(reason);
        _ended.Clear();
    }
}

/// <summary>A clock whose timers fire only when the test moves it on.</summary>
internal sealed class ManualTime : TimeProvider
{
    private sealed class Timer(ManualTime owner, TimerCallback callback, object? state) : ITimer
    {
        public TimeSpan Due;
        public readonly TimerCallback Callback = callback;
        public readonly object? State = state;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = owner._now + dueTime;
            return true;
        }

        public void Dispose() => owner._timers.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private readonly List<Timer> _timers = [];
    private TimeSpan _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var t = new Timer(this, callback, state);
        t.Change(dueTime, period);
        _timers.Add(t);
        return t;
    }

    public void Advance(TimeSpan by)
    {
        _now += by;
        foreach (var t in _timers.Where(t => t.Due <= _now).ToArray())
        {
            _timers.Remove(t);
            t.Callback(t.State);
        }
    }
}

internal sealed class Rig
{
    public static readonly HostInfo INFO = new("Studio PC", 8, "v22.11.0", 0, 3);
    public static readonly HostProbe PROBE = new("firesim-desktop-host", 2, true);
    public const string ORIGIN = "http://192.168.1.20:4300";

    public List<DetectRequest> Detects { get; } = [];
    public List<ConnectRequest> Connects { get; } = [];
    public List<string> Replaced { get; } = [];
    public List<DesktopRun?> Runs { get; } = [];
    public List<string?> Sites { get; } = [];
    public List<string> Saved { get; } = [];
    public HostProbe? Answer { get; set; } = PROBE;
    /// <summary>Taken one for each connection; when empty a new link is opened.</summary>
    public Queue<Func<Task<DesktopLink>>> Next { get; } = new();

    public string Origin { get; init; } = ORIGIN;
    public string Protocol { get; init; } = "http:";
    public bool Native { get; init; }
    public bool Typed { get; init; }
    public string Address { get; init; } = "";
    public string Hash { get; init; } = "";
    public DetectFn? Detect { get; init; }
    public Func<string, Task<bool>>? Reach { get; init; }
    public Func<ISimController?>? Standby { get; init; }
    public Action? Warm { get; init; }
    public Action<string?>? KeepSite { get; init; }
    public TimeProvider Time { get; init; } = TimeProvider.System;

    public void Then(DesktopLink link) => Next.Enqueue(() => Task.FromResult(link));
    public void Fails(Exception e) => Next.Enqueue(() => Task.FromException<DesktopLink>(e));

    public HostEnv Env() => new()
    {
        Origin = Origin,
        Protocol = Protocol,
        Native = Native,
        Typed = Typed,
        Address = Address,
        Hash = Hash,
        ReplaceHash = Replaced.Add,
        Detect = request =>
        {
            Detects.Add(request);
            return Detect is null ? Task.FromResult(Answer) : Detect(request);
        },
        Connect = request =>
        {
            Connects.Add(request);
            return Next.Count > 0 ? Next.Dequeue()() : Task.FromResult(new FakeLink().Link);
        },
        PublishRun = Runs.Add,
        SaveAddress = Saved.Add,
        Reach = Reach,
        Standby = Standby,
        Warm = Warm,
        KeepSite = KeepSite ?? Sites.Add,
        Time = Time,
    };

    public async Task<DesktopHost> Host() => (await DesktopHost.StartDesktopHost(Env()))!;

    /// <summary>A host reached with a code in the address: Desktop is chosen and one Build opens the link.</summary>
    public static Rig Linked(FakeLink? link = null)
    {
        var rig = new Rig { Hash = "#code=ABCD2345" };
        if (link is not null) rig.Then(link.Link);
        return rig;
    }
}
