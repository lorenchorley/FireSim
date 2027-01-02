// SimSession: glue between the engine, the map and the panels. From src/ui/session.ts.
//
// Time model: HeadTime is the newest snapshot received; ViewTime is the clock shown. While playing it advances at Speed simulated
// seconds per wall second, never past HeadTime. A time beyond HeadTime is a fast-forward (Seek). An ignition or edit made while
// viewing the past rewinds the engine there first. Only the user, the end of the scenario or the app going to the background
// stops playback; an engine error does too.
using Fs.App.Mock;
using Fs.App.Screens.Sim;
using static Fs.App.Core.Units;

using WindDirection = Fs.Solver.Scenario.WindDirection;

namespace Fs.App;

public sealed record WhatIfOptions(double Coupling, bool Embers, bool MountainPhenomena);

public sealed record StatsPoint(double Time, double BurntAreaHa, double PerimeterKm, double MaxIntensity, double SpotFires);

/// <param name="Since">Simulation time the what-if run starts from.</param>
/// <param name="Baseline">The previous run's stats after Since.</param>
public sealed record CompareInfo(string Label, double Since, IReadOnlyList<StatsPoint> Baseline);

public sealed record EditAt(ScenarioEdit Edit, double Time);

public sealed record SessionState
{
    public double ViewTime { get; init; }
    public double HeadTime { get; init; }
    public bool Playing { get; init; }
    /// <summary>Simulated seconds per wall second; infinity = as fast as possible.</summary>
    public double Speed { get; init; } = 60;
    /// <summary>The engine is running.</summary>
    public bool Computing { get; init; }
    public double WorkerSpeed { get; init; }
    /// <summary>Whether the simulation keeps up with the playback speed; null while there is nothing to judge.</summary>
    public PaceInfo? Pace { get; init; }
    public SimSnapshot? Snapshot { get; init; }
    /// <summary>The user went back to look at earlier results.</summary>
    public bool Reviewing { get; init; }
    /// <summary>The target of a fast-forward in progress; null when idle. Playing is false meanwhile.</summary>
    public double? SeekTarget { get; init; }
    public double SeekProgress { get; init; }
    public double TimeStep { get; init; }
    /// <summary>0 = automatic.</summary>
    public double SolverStep { get; init; }
    public IReadOnlyList<Insight> Insights { get; init; } = [];
    public IReadOnlyList<Insight> ForecastInsights { get; init; } = [];
    public IReadOnlyList<Ignition> Ignitions { get; init; } = [];
    public IReadOnlyList<EditAt> Edits { get; init; } = [];
    public required WhatIfOptions Options { get; init; }
    public CompareInfo? Compare { get; init; }
    public string? Error { get; init; }
}

/// <summary>The Air slice recorder of the map: it follows the same time order as the history.</summary>
public interface ISliceRecording
{
    void SetHistoryBudget(double maxBytes);
    void Record(SimSnapshot snapshot);
    void TruncateAfter(double t);
    void Clear();
}

/// <summary>What the session tells the map.</summary>
public interface ISessionView
{
    void Update(SimSnapshot snapshot);
    void SetInsights(IReadOnlyList<Insight> insights);
    void SetIgnitions(IReadOnlyList<Ignition> ignitions, IReadOnlyList<SpotFire> spots);
    ISliceRecording? SliceRecording => null;
}

/// <summary>The animation clock: performance.now and requestAnimationFrame of the page.</summary>
public interface IFrameClock
{
    /// <summary>Milliseconds.</summary>
    double Now();
    /// <summary>Calls frame once with the time; returns the way to cancel it.</summary>
    Action Request(Action<double> frame);
}

/// <summary>About thirty frames a second from a timer. The callback arrives through post (the screen's dispatcher).</summary>
public sealed class TimerFrameClock(Action<Action> post, TimeProvider? time = null) : IFrameClock
{
    private const int FrameMs = 33;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public double Now() => _time.GetElapsedTime(0).TotalMilliseconds;

    public Action Request(Action<double> frame)
    {
        var cancelled = false;
        ITimer? timer = null;
        timer = _time.CreateTimer(_ => post(() =>
        {
            timer?.Dispose();
            if (!cancelled) frame(Now());
        }), null, TimeSpan.FromMilliseconds(FrameMs), Timeout.InfiniteTimeSpan);
        return () =>
        {
            cancelled = true;
            timer.Dispose();
        };
    }
}

public sealed class SimSessionOptions
{
    public double? MaxBytes { get; init; }
    /// <summary>Whether the app is hidden (document.visibilityState).</summary>
    public Func<bool>? Hidden { get; init; }
    /// <summary>How engine events reach the session: the screen passes its dispatcher. Default: at once.</summary>
    public Action<Action>? Post { get; init; }
}

public sealed class SimSession : IDisposable
{
    /// <summary>Fastest the clock replays computed history at infinite speed (simulated s per wall s).</summary>
    public const double MAX_REPLAY_SPEED = 10800;

    /// <summary>Re-reports of the same detector key within this window are the same card (s).</summary>
    private const double DuplicateKeyWindowS = 1800;

    public Store<SessionState> State { get; }
    public SnapshotStore Snapshots { get; }
    public ScenarioData Scenario { get; }
    public ISimController Controller { get; }
    public ISessionView View { get; }

    /// <summary>An insight became visible because the clock passed its time.</summary>
    public event Action<Insight>? Reveal;
    public event Action? Ended;

    private readonly IFrameClock _clock;
    private readonly Func<bool> _hidden;
    private readonly List<Action> _unsubs = [];
    private Action? _cancelFrame;
    private int _loop;
    private double _lastFrame;
    private double _requestedUntil;
    private double _lastRunCall = double.NegativeInfinity;
    private double _revealedUpTo = double.NegativeInfinity;
    private readonly HashSet<string> _revealed = [];
    private bool _disposed;
    /// <summary>Whether the timeline drag in progress began while playing.</summary>
    private bool _scrubResume;
    private double _seekFrom;
    private bool _seekResume;
    private bool _seekSawRunning;
    /// <summary>Counts Pause calls, so a pause made by a reveal listener during a jump's landing is not undone.</summary>
    private int _pauses;
    /// <summary>Time of a removed ignition whose 'rewound' reply is pending.</summary>
    private double? _rewindFloor;
    private string _shownInsightKey = "";
    private IReadOnlyList<Ignition>? _shownIgnitions;
    private int _shownIgnitionCount = -1;
    private IReadOnlyList<Insight>? _keyInsights;
    private IReadOnlyList<Insight>? _keyForecast;
    private IReadOnlyList<EditAt>? _keyEdits;
    private int _keyGeneration;
    private readonly PaceTracker _pace = new();
    private readonly PaceFrame _paceFrame = new();
    private EngineInfo? _engine;
    private readonly List<Action<IReadOnlyList<PerfEvent>>> _engineEventSinks = [];
    private string _wwKey = "";
    private WeatherSeries? _ww;

    public SimSession(ScenarioData scenario, ISimController controller, ISessionView view, IFrameClock clock, SimSessionOptions? opts = null)
    {
        Scenario = scenario;
        Controller = controller;
        View = view;
        _clock = clock;
        _hidden = opts?.Hidden ?? (() => false);
        var post = opts?.Post ?? (a => a());
        Snapshots = new SnapshotStore(new SnapshotStoreOptions { MinInterval = scenario.Options.SnapshotInterval, MaxBytes = opts?.MaxBytes ?? DefaultSnapshotBudget() });
        view.SliceRecording?.SetHistoryBudget(Snapshots.MaxBytes); // the recorder keeps an eighth of it, on top of the history
        State = new Store<SessionState>(new SessionState
        {
            TimeStep = scenario.Options.SnapshotInterval,
            SolverStep = scenario.Options.MaxStepS ?? 0,
            Ignitions = [.. scenario.Ignitions],
            Edits = scenario.Edits.Select(e => new EditAt(e, e is WindDirectionEdit w ? w.Time : 0)).ToList(),
            Options = new WhatIfOptions(scenario.Options.Coupling, scenario.Options.Embers, scenario.Options.MountainPhenomena),
        });
        _unsubs.Add(controller.OnSnapshot(s => post(() => OnSnapshot(s))));
        _unsubs.Add(controller.OnStatus(st => post(() => OnStatus(st.Running, st.Speed, st.Until))));
        _unsubs.Add(controller.OnError(m => post(() => OnError(m))));
        _unsubs.Add(controller.OnReady(ins => post(() =>
        {
            if (!_disposed) State.Set(s => s with { ForecastInsights = ins });
        })));
        _unsubs.Add(controller.OnRewound(t => post(() => OnRewound(t))));
    }

    // ───────────── pure helpers ─────────────

    /// <summary>Look-ahead the engine should compute to.</summary>
    public static double RunTarget(double viewTime, double speed, double duration, double interval)
    {
        if (!double.IsFinite(speed)) return duration;
        var ahead = Math.Max(Math.Max(3 * interval, speed * 30), 1800);
        return Math.Min(duration, viewTime + ahead);
    }

    /// <summary>Rounding (simulated s) of the picture while playing: about six pictures per wall second, at least 1 s apart.</summary>
    public static double PlayQuantum(double speed) => Math.Max(1, (double.IsFinite(speed) ? speed : MAX_REPLAY_SPEED) / 6);

    /// <summary>Advance the view clock by a wall-clock step.</summary>
    public static double AdvanceClock(double viewTime, double headTime, double speed, double dtWall, double duration)
    {
        if (!double.IsFinite(speed))
        {
            // As fast as possible: at the newest result, follow it; behind it (after a jump back), replay very fast.
            if (viewTime >= headTime) return Math.Min(Math.Max(viewTime, headTime), duration);
            return Math.Min(Math.Min(duration, headTime), viewTime + MAX_REPLAY_SPEED * dtWall);
        }

        if (viewTime >= headTime) return viewTime; // waiting for the engine (never jump backwards)
        return Math.Min(Math.Min(duration, headTime), viewTime + speed * dtWall);
    }

    /// <summary>Identity of an insight by content: kind, place (100 m) and time (minute). A card of the user's own wind change is its own.</summary>
    public static string InsightSignature(Insight i)
    {
        var own = i.Key?.Contains(":user:", StringComparison.Ordinal) == true ? $"#{i.Key}" : "";
        return $"sig:{InsightCardWords.KindWord(i.Kind)}@{(long)JsRound(i.X / 100)},{(long)JsRound(i.Y / 100)}@{(long)JsRound(i.Time / 60)}{own}";
    }

    /// <summary>Baseline value at time t (linear), or null outside the baseline range.</summary>
    public static StatsPoint? BaselineAt(CompareInfo c, double t)
    {
        var b = c.Baseline;
        if (b.Count == 0 || t < b[0].Time - 1 || t > b[^1].Time + 1) return null;
        var i = 0;
        while (i < b.Count - 1 && b[i + 1].Time <= t) i++;
        var a = b[i];
        var n = i + 1 < b.Count ? b[i + 1] : null;
        if (n is null || n.Time == a.Time) return a;
        var u = (t - a.Time) / (n.Time - a.Time);
        return new StatsPoint(t, a.BurntAreaHa + (n.BurntAreaHa - a.BurntAreaHa) * u, a.PerimeterKm + (n.PerimeterKm - a.PerimeterKm) * u,
            Math.Max(a.MaxIntensity, n.MaxIntensity), a.SpotFires);
    }

    /// <summary>Snapshot memory budget: about 6 % of the device memory, 48 to 160 MB (3 GB assumed when unknown).</summary>
    public static double DefaultSnapshotBudget(double? deviceMemoryGb = null)
    {
        var gb = deviceMemoryGb ?? 3;
        return JsRound(Math.Min(160, Math.Max(48, gb * 1024 * 0.06)) * 1024 * 1024);
    }

    // ───────────── start, state ─────────────

    /// <summary>Give the engine the scenario. Returns the forecast insights.</summary>
    public async Task<Insight[]> Start()
    {
        Insight[] forecast;
        try
        {
            forecast = await Controller.Init(Scenario);
        }
        catch (InvalidOperationException) when (_disposed)
        {
            // The screen was left while the engine started. The TypeScript's rejected promise harms nothing; here it
            // would end the whole circuit.
            return [];
        }

        if (!_disposed) State.Set(s => s with { ForecastInsights = forecast });
        SyncView();
        return forecast;
    }

    public double Duration => Scenario.Duration;

    private List<WindDirectionEdit> WindEdits(IReadOnlyList<EditAt> edits) => WindDirection.WindDirectionEdits(edits.Select(e => e.Edit)).ToList();

    /// <summary>The forecast with the user's wind direction changes applied; the forecast itself when there is none.</summary>
    public WeatherSeries WindWeather()
    {
        var list = WindEdits(State.Get().Edits);
        var key = string.Join(";", list.Select(e => FormattableString.Invariant($"{e.Id}|{e.Dir}|{e.Time}")));
        if (_ww is null || key != _wwKey)
        {
            _wwKey = key;
            _ww = list.Count > 0 ? WindDirection.ApplyWindDirection(Scenario.Weather, Scenario.StartTime, list) : Scenario.Weather;
        }

        return _ww;
    }

    /// <summary>True unless the user is reviewing earlier results.</summary>
    public bool IsLive(SessionState? s = null) => !(s ?? State.Get()).Reviewing;

    // ───────────── playback ─────────────

    /// <summary>Start or resume. During a fast-forward it means "and play on when you get there".</summary>
    public void Play()
    {
        var s = State.Get();
        if (s.SeekTarget is not null)
        {
            _seekResume = true;
            return;
        }

        if (s.ViewTime >= Duration - 1) return;
        State.Set(x => x with { Playing = true });
        EnsureRunning(true);
        StartLoop();
    }

    /// <summary>Stop playback. A fast-forward in progress is cancelled: the view stays where it is.</summary>
    public void Pause()
    {
        _pauses++;
        if (State.Get().SeekTarget is not null) ClearSeek();
        State.Set(x => x with { Playing = false });
        Controller.Pause();
        _requestedUntil = State.Get().HeadTime;
        StopLoop();
        PaceExclude(PaceExclusion.Paused);
        // The clock can be ahead of the results while it waits for the engine: stopped, it shows the newest computed time.
        var s = State.Get();
        if (s.Snapshot is not null && s.ViewTime > s.HeadTime + 1e-6)
        {
            State.Set(x => x with { ViewTime = s.HeadTime, Reviewing = false });
            SyncView();
        }
    }

    /// <summary>Play or pause; while a fast-forward runs it cancels it.</summary>
    public void Toggle()
    {
        var s = State.Get();
        if (s.Playing || s.SeekTarget is not null) Pause();
        else Play();
    }

    /// <summary>Any positive speed, or infinity = as fast as possible.</summary>
    public void SetSpeed(double speed)
    {
        if (!(speed > 0)) return;
        State.Set(x => x with { Speed = speed });
        if (State.Get().Playing) EnsureRunning(true);
    }

    // ───────────── timeline ─────────────

    /// <summary>Jump to simulation time t: shown at once up to the newest computed time, a fast-forward beyond it.</summary>
    public void Seek(double t, bool? resume = null)
    {
        if (_disposed || !double.IsFinite(t)) return;
        var s = State.Get();
        var target = Math.Max(0, Math.Min(Duration, t));
        var seeking = s.SeekTarget is not null;
        var play = resume ?? (s.Playing || (seeking && _seekResume));
        if (target <= s.HeadTime + 1e-6)
        {
            if (seeking) ClearSeek();
            State.Set(x => x with { ViewTime = target, Reviewing = target < s.HeadTime - 1 });
            var pauses = _pauses;
            SyncView();
            if (_pauses != pauses) return; // a reveal listener paused (pause on Danger): respect it
            if (play && target < Duration - 1)
            {
                if (State.Get().Playing) EnsureRunning(true);
                else Play();
            }
            else
            {
                if (s.Playing || seeking) Pause();
                if (play) Ended?.Invoke();
            }

            return;
        }

        StartSeek(target, play);
    }

    /// <summary>A drag on the timeline begins: remember whether it was playing, and pause.</summary>
    public void BeginScrub()
    {
        var s = State.Get();
        _scrubResume = s.Playing || (s.SeekTarget is not null && _seekResume);
        if (s.Playing || s.SeekTarget is not null) Pause();
    }

    /// <summary>Dragging: preview time t (never starts the engine).</summary>
    public void Scrub(double t)
    {
        var s = State.Get();
        var vt = Math.Max(0, Math.Min(s.HeadTime, t));
        State.Set(x => x with { ViewTime = vt, Reviewing = vt < s.HeadTime - 1 });
        SyncView();
    }

    /// <summary>The drag ends at t: seek there, playing on if it was playing when the drag began.</summary>
    public void EndScrub(double t)
    {
        var resume = _scrubResume;
        _scrubResume = false;
        Seek(t, resume);
    }

    /// <summary>Stop a fast-forward and stay where the view is.</summary>
    public void CancelSeek()
    {
        if (State.Get().SeekTarget is not null) Pause();
    }

    public void StepBy(double dt) => Seek(State.Get().ViewTime + dt);

    /// <summary>Change the display step: applies to results computed from here on.</summary>
    public void SetTimeStep(double seconds)
    {
        if (!(seconds > 0)) return;
        State.Set(x => x with { TimeStep = seconds });
        Snapshots.SetStep(seconds);
        Controller.SetOption(SimOptionKey.SnapshotInterval, seconds);
    }

    /// <summary>Change the solver step limit (0 = automatic): the engine re-runs from the view time.</summary>
    public void SetSolverStep(double seconds)
    {
        if (!(seconds >= 0)) return;
        CancelSeek();
        State.Set(x => x with { SolverStep = seconds });
        Controller.SetOption(SimOptionKey.MaxStepS, seconds);
        RerunFromView();
    }

    private void StartSeek(double target, bool resume)
    {
        var s = State.Get();
        if (s.Playing)
        {
            // The clock does not run during a jump: the view follows the engine.
            StopLoop();
            State.Set(x => x with { Playing = false });
        }

        _seekFrom = s.ViewTime;
        _seekResume = resume;
        _seekSawRunning = false;
        PaceExclude(PaceExclusion.Seeking);
        State.Set(x => x with { SeekTarget = target, SeekProgress = 0, Reviewing = false });
        _requestedUntil = target;
        _lastRunCall = _clock.Now();
        Controller.Run(target);
        FollowSeek();
    }

    /// <summary>Move the view to the newest result and land when the target is computed.</summary>
    private void FollowSeek()
    {
        var s = State.Get();
        if (s.SeekTarget is not { } target) return;
        if (s.HeadTime >= target - 1e-6)
        {
            FinishSeek(target);
            return;
        }

        var span = Math.Max(1e-6, target - _seekFrom);
        var reached = Math.Min(s.HeadTime, target);
        State.Set(x => x with { ViewTime = Math.Max(s.ViewTime, reached), SeekProgress = Math.Max(0, Math.Min(1, (reached - _seekFrom) / span)) });
        SyncView();
    }

    private void FinishSeek(double target)
    {
        var resume = _seekResume;
        ClearSeek();
        State.Set(x => x with { ViewTime = target, Reviewing = false });
        var pauses = _pauses;
        SyncView();
        if (_pauses != pauses) return;
        var atEnd = target >= Duration - 1;
        if (resume && !atEnd)
        {
            Play();
        }
        else
        {
            _requestedUntil = State.Get().HeadTime;
            if (resume) Ended?.Invoke();
        }
    }

    private void ClearSeek()
    {
        _seekSawRunning = false;
        State.Set(x => x with { SeekTarget = null, SeekProgress = 0 });
    }

    /// <summary>The engine stopped before the target: stay at the newest result.</summary>
    private void AbortSeek()
    {
        if (State.Get().SeekTarget is null) return;
        ClearSeek();
        _requestedUntil = State.Get().HeadTime;
        State.Set(x => x with { ViewTime = Math.Min(x.ViewTime, x.HeadTime) });
        SyncView();
    }

    private void OnStatus(bool running, double speed, double? until)
    {
        if (_disposed) return;
        State.Set(x => x with { Computing = running, WorkerSpeed = speed });
        var s = State.Get();
        if (s.SeekTarget is not { } target) return;
        // Reports of earlier runs can still be in flight: only those of a run heading for this target count,
        // and only a 'not running' after a 'running'.
        if (until is { } u && Math.Abs(u - Math.Min(target, Duration)) > 1e-6) return;
        if (running) _seekSawRunning = true;
        else if (_seekSawRunning && s.HeadTime < target - 1e-6) AbortSeek();
    }

    private void OnError(string message)
    {
        if (_disposed) return;
        State.Set(x => x with { Error = message, Computing = false });
        AbortSeek();
        if (State.Get().Playing)
        {
            State.Set(x => x with { Playing = false });
            StopLoop();
            PaceExclude(PaceExclusion.Paused);
        }
    }

    // ───────────── edits ─────────────

    /// <summary>Rewind the engine to the view time if the view is in the past; returns the time edits apply from.</summary>
    private double PrepareEditAt()
    {
        CancelSeek(); // an edit ends a fast-forward: it applies at the view time
        var s = State.Get();
        var t = s.ViewTime;
        if (t < s.HeadTime - 1e-3)
        {
            Controller.Rewind(t);
            CutHistory(t);
            State.Set(x => x with { HeadTime = Snapshots.HeadTime() ?? t, Insights = s.Insights.Where(i => i.Time <= t).ToList() });
            _requestedUntil = t;
        }

        // An edit makes the view time the new present.
        if (State.Get().Reviewing) State.Set(x => x with { Reviewing = false });
        return t;
    }

    /// <summary>The time of the given ignition is ignored: it starts at the view time.</summary>
    public Ignition Ignite(Ignition ign)
    {
        var t = PrepareEditAt();
        var full = ign.Copy();
        full.Time = t;
        Controller.Ignite(full);
        State.Set(s => s with { Ignitions = [.. s.Ignitions, full] });
        AfterEdit();
        return full;
    }

    public void Edit(ScenarioEdit edit)
    {
        var t = PrepareEditAt();
        var e = edit;
        if (edit is WindEdit)
        {
            var w = (WindEdit)edit.Copy();
            w.Time = t;
            e = w;
        }

        Controller.Edit(e, t);
        State.Set(s => s with { Edits = [.. s.Edits.Where(x => x.Edit.Id != e.Id), new EditAt(e, t)] });
        AfterEdit();
    }

    public void RemoveEdit(string id)
    {
        PrepareEditAt();
        Controller.RemoveEdit(id);
        State.Set(s => s with { Edits = s.Edits.Where(x => x.Edit.Id != id).ToList() });
        AfterEdit();
    }

    /// <summary>
    /// From the time given (default the view time) the whole wind turns to come from dir. Returns the edit, or null
    /// (nothing sent) when the scenario ends within a minute.
    /// </summary>
    public WindDirectionEdit? SetWindDirection(string id, double dir, double? at = null)
    {
        var s = State.Get();
        var time = WindDirection.WindDirectionTime(Math.Max(s.ViewTime, at is { } a && double.IsFinite(a) ? a : s.ViewTime), Duration);
        if (time < s.ViewTime - 1e-6) return null;
        var madeAt = Math.Min(PrepareEditAt(), time); // the explanation counts the change from here, though it applies at time
        var edit = new WindDirectionEdit { Id = id, Dir = WrapDeg(JsRound(dir)), Time = time, MadeAt = madeAt };
        Controller.Edit(edit, time);
        State.Set(st => st with { Edits = [.. st.Edits.Where(x => x.Edit.Id != id), new EditAt(edit, time)] });
        AfterEdit();
        return edit;
    }

    /// <summary>Undo a change as if never made.</summary>
    public void RemoveWindDirection(string id)
    {
        CancelSeek();
        var found = WindEdits(State.Get().Edits).FirstOrDefault(e => e.Id == id);
        if (found is not null) DropWindDirection([id], WindDirection.WindRerunFrom(found));
    }

    /// <summary>Every wind direction change comes away, earliest first. Returns how many.</summary>
    public int BackToForecast()
    {
        CancelSeek();
        var list = WindEdits(State.Get().Edits).OrderBy(WindDirection.WindRerunFrom).ToList();
        if (list.Count == 0) return 0;
        DropWindDirection(list.Select(e => e.Id).ToList(), WindDirection.WindRerunFrom(list[0]));
        return list.Count;
    }

    /// <summary>The engine drops the changes as if never made, so every result after t is stale and is computed again.</summary>
    private void DropWindDirection(IReadOnlyList<string> ids, double t)
    {
        var s = State.Get();
        foreach (var id in ids) Controller.RemoveEdit(id);
        _rewindFloor = t;
        if (t < s.HeadTime)
        {
            CutHistory(t);
            _requestedUntil = Math.Min(_requestedUntil, t);
        }

        State.Set(st => st with
        {
            Edits = st.Edits.Where(x => !ids.Contains(x.Edit.Id)).ToList(),
            Insights = st.Insights.Where(i => i.Time <= t && !ids.Any(id => i.Key == $"wind-change:user:{id}" || i.Key == $"dead-man-zone:user:{id}")).ToList(),
            HeadTime = t < st.HeadTime ? Snapshots.HeadTime() ?? t : st.HeadTime,
            Reviewing = false,
        });
        AfterEdit();
        if (!State.Get().Playing && State.Get().ViewTime > State.Get().HeadTime) Controller.Run(State.Get().ViewTime);
    }

    /// <summary>What-if: change the options and re-run from the view time.</summary>
    public void RerunWith(WhatIfOptions options, string label)
    {
        CancelSeek();
        var before = State.Get();
        var since = before.ViewTime;
        var baseline = Snapshots.All().Where(sn => sn.Time > since).Select(sn => PickStats(sn.Stats)).ToList();
        Controller.SetOption(SimOptionKey.Coupling, options.Coupling);
        Controller.SetOption(SimOptionKey.Embers, options.Embers);
        Controller.SetOption(SimOptionKey.MountainPhenomena, options.MountainPhenomena);
        // Always rewind, even at the head, so the new options apply from exactly since.
        Controller.Rewind(since);
        CutHistory(since);
        _requestedUntil = since;
        State.Set(x => x with
        {
            Options = options,
            Reviewing = false,
            HeadTime = Snapshots.HeadTime() ?? since,
            Insights = before.Insights.Where(i => i.Time <= since).ToList(),
            Compare = baseline.Count > 0 ? new CompareInfo(label, since, baseline) : null,
        });
        AfterEdit();
        Play();
    }

    /// <summary>Re-run from the view time: every later result is dropped and streamed again.</summary>
    private void RerunFromView()
    {
        var s = State.Get();
        var since = s.ViewTime;
        Controller.Rewind(since);
        CutHistory(since);
        _requestedUntil = since;
        State.Set(x => x with { Reviewing = false, HeadTime = Snapshots.HeadTime() ?? since, Insights = s.Insights.Where(i => i.Time <= since).ToList() });
        AfterEdit();
    }

    /// <summary>Undo a marked ignition: the engine re-runs from its time without it.</summary>
    public void RemoveIgnition(string id)
    {
        CancelSeek();
        var s = State.Get();
        var ign = s.Ignitions.FirstOrDefault(i => i.Id == id);
        if (ign is null) return;
        Controller.RemoveIgnition(id);
        var t = ign.Time;
        _rewindFloor = t;
        if (t < s.HeadTime)
        {
            CutHistory(t);
            _requestedUntil = Math.Min(_requestedUntil, t);
        }

        State.Set(st => st with
        {
            Ignitions = st.Ignitions.Where(i => i.Id != id).ToList(),
            Insights = st.Insights.Where(i => i.Time <= t).ToList(),
            HeadTime = t < st.HeadTime ? Snapshots.HeadTime() ?? t : st.HeadTime,
            Reviewing = false,
        });
        AfterEdit();
        // Paused: still compute up to the view time, so the picture is right without pressing Play.
        if (!State.Get().Playing && State.Get().ViewTime > State.Get().HeadTime) Controller.Run(State.Get().ViewTime);
    }

    /// <summary>Explain a point at the view time.</summary>
    public Task<CellExplanation> Explain(double x, double y) => Controller.Explain(x, y, State.Get().ViewTime);

    private void AfterEdit()
    {
        PaceExclude(PaceExclusion.Edit);
        SyncView();
        if (State.Get().Playing) EnsureRunning(true);
    }

    // ───────────── engine ─────────────

    private void EnsureRunning(bool force = false)
    {
        var s = State.Get();
        // Never restart the engine once playback stopped (a Danger card can pause it from inside SyncView).
        if (!s.Playing) return;
        var target = RunTarget(s.ViewTime, s.Speed, Duration, s.TimeStep);
        if (target <= s.HeadTime && !force) return;
        var now = _clock.Now();
        // Ask again if the look-ahead moved on, or the engine looks idle short of the target.
        var stalled = !s.Computing && s.HeadTime < target && now - _lastRunCall > 1000;
        if (force || target > _requestedUntil + Math.Max(60, s.TimeStep) || stalled)
        {
            _requestedUntil = target;
            _lastRunCall = now;
            Controller.Run(target);
        }
    }

    /// <summary>The engine rewound to a checkpoint: results after the shown time are stale.</summary>
    private void OnRewound(double time)
    {
        if (_disposed) return;
        PaceExclude(PaceExclusion.Rerun);
        var s = State.Get();
        // After removing an ignition everything after its time is stale, even before the view time.
        var floor = _rewindFloor;
        _rewindFloor = null;
        var keep = floor is { } f && f <= time + 1e-6 ? time : Math.Max(time, s.ViewTime);
        if (s.HeadTime <= keep && s.Insights.All(i => i.Time <= keep)) return;
        CutHistory(keep);
        _requestedUntil = Math.Min(_requestedUntil, time);
        State.Set(x => x with { HeadTime = Snapshots.HeadTime() ?? time, Insights = s.Insights.Where(i => i.Time <= keep).ToList() });
        SyncView();
        if (s.Playing) EnsureRunning(true);
        else if (s.SeekTarget is not null) FollowSeek();
    }

    private static int SeverityRank(InsightSeverity s) => s == InsightSeverity.Danger ? 2 : s == InsightSeverity.Watch ? 1 : 0;

    private void OnSnapshot(SimSnapshot snap)
    {
        if (_disposed) return;
        Snapshots.Push(snap);
        View.SliceRecording?.Record(snap);
        if (snap.Engine is not null) _engine = snap.Engine;
        var evs = snap.Engine?.Perf?.Events;
        if (evs is { Length: > 0 })
            foreach (var sink in _engineEventSinks.ToArray()) sink(evs);
        var s = State.Get();
        // After a rewind the engine re-reports cards the screen kept: skip them by id and by what they say.
        var known = new HashSet<string>();
        var lastByKey = new Dictionary<string, double>();
        foreach (var i in s.Insights)
        {
            known.Add(i.Id);
            known.Add(InsightSignature(i));
            if (!string.IsNullOrEmpty(i.Key)) lastByKey[i.Key] = Math.Max(lastByKey.GetValueOrDefault(i.Key, double.NegativeInfinity), i.Time);
        }

        var fresh = new List<Insight>();
        foreach (var i in snap.Insights)
        {
            var sig = InsightSignature(i);
            if (known.Contains(i.Id) || known.Contains(sig)) continue;
            // The detector key is stable: the same thing re-reported within its cooldown is the same card. Escalations are kept,
            // also over a milder card of the same picture (the TypeScript loses these: reports/PORT-NOTES.md).
            if (!string.IsNullOrEmpty(i.Key) && lastByKey.TryGetValue(i.Key, out var last) && Math.Abs(i.Time - last) < DuplicateKeyWindowS
                && !s.Insights.Concat(fresh).Any(o => o.Key == i.Key && SeverityRank(i.Severity) > SeverityRank(o.Severity))) continue;
            known.Add(i.Id);
            known.Add(sig);
            if (!string.IsNullOrEmpty(i.Key)) lastByKey[i.Key] = i.Time;
            fresh.Add(i);
        }

        var insights = fresh.Count > 0 ? s.Insights.Concat(fresh).OrderBy(i => i.Time).ToList() : s.Insights;
        // The newest snapshot is the head (after a rewind it can move back).
        var viewTime = s.ViewTime;
        var follow = s.Playing && !double.IsFinite(s.Speed) && s.ViewTime >= s.HeadTime - 1e-6;
        if (follow) viewTime = Math.Max(s.ViewTime, snap.Time);
        State.Set(x => x with { HeadTime = snap.Time, Insights = insights, ViewTime = follow ? viewTime : x.ViewTime });
        if (s.SeekTarget is not null)
        {
            FollowSeek();
            return;
        }

        SyncView();
        if (s.Playing) EnsureRunning();
    }

    /// <summary>
    /// Show the snapshot of the view time and reveal the insights up to it. Called every frame while playing, so the
    /// markers are pushed to the map only when the visible set changes.
    /// </summary>
    private void SyncView()
    {
        var s = State.Get();
        var snap = Snapshots.At(s.ViewTime, s.Playing ? PlayQuantum(s.Speed) : 0);
        if (snap is not null && !ReferenceEquals(snap, s.Snapshot))
        {
            View.Update(snap);
            State.Set(x => x with { Snapshot = snap });
        }

        var cur = State.Get();
        var vt = cur.ViewTime;
        var insightKey = VisibleInsightKey(cur);
        if (insightKey != _shownInsightKey)
        {
            _shownInsightKey = insightKey;
            View.SetInsights(MapInsights(cur));
        }

        // Simulated spot fires travel with the snapshot; the spots here are for user-marked ones, of which there is none.
        var nIgn = cur.Ignitions.Count(i => i.Time <= vt + 1);
        if (!ReferenceEquals(cur.Ignitions, _shownIgnitions) || nIgn != _shownIgnitionCount)
        {
            _shownIgnitions = cur.Ignitions;
            _shownIgnitionCount = nIgn;
            View.SetIgnitions(cur.Ignitions.Where(i => i.Time <= vt + 1).ToList(), []);
        }

        // Reveal only when moving forward past new insights.
        if (vt > _revealedUpTo)
        {
            foreach (var i in State.Get().Insights)
            {
                if (i.Time <= vt && i.Time > _revealedUpTo - 1 && !_revealed.Contains(i.Id) && !_revealed.Contains(InsightSignature(i)))
                {
                    _revealed.Add(i.Id);
                    _revealed.Add(InsightSignature(i));
                    Reveal?.Invoke(i);
                }
            }

            _revealedUpTo = vt;
        }
        else if (vt < _revealedUpTo)
        {
            _revealedUpTo = vt;
        }
    }

    /// <summary>Cheap identity of the visible set: the list identities and the number of cards up to the clock.</summary>
    private string VisibleInsightKey(SessionState s)
    {
        if (!ReferenceEquals(s.Insights, _keyInsights) || !ReferenceEquals(s.ForecastInsights, _keyForecast) || !ReferenceEquals(s.Edits, _keyEdits))
        {
            _keyInsights = s.Insights;
            _keyForecast = s.ForecastInsights;
            _keyEdits = s.Edits;
            _keyGeneration++;
        }

        var n = 0;
        var vt = s.ViewTime;
        while (n < s.Insights.Count && s.Insights[n].Time <= vt + 1) n++;
        return $"{_keyGeneration}:{n}";
    }

    /// <summary>What is marked on the map: the forecast cards and one marker per kind.</summary>
    public List<Insight> MapInsights(SessionState? s = null)
    {
        s ??= State.Get();
        var vt = s.ViewTime;
        var past = s.Insights.Where(i => i.Time <= vt + 1).ToList();
        return [.. ForecastCards(s), .. InsightGroups.GroupInsights(past).Select(g => g.Lead)];
    }

    /// <summary>A wind direction change replaces the forecast's later wind changes, so their cards are not listed.</summary>
    private IReadOnlyList<Insight> ForecastCards(SessionState s)
    {
        var from = WindEdits(s.Edits).Where(e => double.IsFinite(e.Time) && double.IsFinite(e.Dir)).Select(e => (double?)e.Time).Min();
        return from is null ? s.ForecastInsights : s.ForecastInsights.Where(i => i.Kind != InsightKind.WindChange || i.Time < from).ToList();
    }

    /// <summary>Insights visible at the view time (forecast cards always), newest first.</summary>
    public List<Insight> VisibleInsights(SessionState? s = null)
    {
        s ??= State.Get();
        var vt = s.ViewTime;
        return ForecastCards(s).Concat(s.Insights.Where(i => i.Time <= vt + 1)).OrderByDescending(i => i.Time).ToList();
    }

    // ───────────── pace ─────────────

    private void TrackPace(double now)
    {
        var s = State.Get();
        var e = _engine;
        var perf = e?.Perf;
        var f = _paceFrame;
        f.NowMs = now;
        f.Playing = s.Playing;
        f.Seeking = s.SeekTarget is not null;
        f.Hidden = _hidden();
        f.ViewTime = s.ViewTime;
        f.HeadTime = s.HeadTime;
        f.Duration = Duration;
        f.Speed = s.Speed;
        f.SpinUp = e?.TierCause == TierCause.AutoPending;
        f.Reviewing = s.Reviewing;
        f.Tier = e?.Tier.ToString().ToLowerInvariant();
        f.Reruns = perf is null ? null : perf.Reruns.Rewinds + perf.Reruns.TierSwitches + perf.Reruns.Restores;
        f.Capacity = perf?.Speed.S10 is { } v && v > 0 ? v : s.WorkerSpeed > 0 ? s.WorkerSpeed : null;
        f.Duty = perf?.Duty.S10;
        f.Computing = s.Computing;
        PublishPace(_pace.Frame(f));
    }

    private void PublishPace(PaceInfo? info)
    {
        if (!ReferenceEquals(info, State.Get().Pace)) State.Set(x => x with { Pace = info });
    }

    private void PaceExclude(PaceExclusion reason) => PublishPace(_pace.Exclude(reason, _clock.Now()));

    /// <summary>The newest report of the engine, or null before the first snapshot.</summary>
    public EngineInfo? EngineInfo() => _engine;

    /// <summary>The engine's events of every snapshot as it arrives. Returns the stop action.</summary>
    public Action OnEngineEvents(Action<IReadOnlyList<PerfEvent>> listener)
    {
        _engineEventSinks.Add(listener);
        return () => _engineEventSinks.Remove(listener);
    }

    /// <summary>Debug hook: publish a canned pace level; null gives control back to the tracker.</summary>
    public void DebugForcePace(PaceLevel? level) => PublishPace(_pace.Force(level, _clock.Now()));

    private void StartLoop()
    {
        if (_cancelFrame is not null) return;
        _lastFrame = _clock.Now();
        RequestFrame();
    }

    private void RequestFrame()
    {
        var loop = ++_loop;
        _cancelFrame = _clock.Request(now =>
        {
            if (loop == _loop) Step(now);
        });
    }

    private void Step(double now)
    {
        _cancelFrame = null;
        if (_disposed) return;
        var s = State.Get();
        if (!s.Playing) return;
        var dt = Math.Min(0.25, (now - _lastFrame) / 1000);
        _lastFrame = now;
        var vt = AdvanceClock(s.ViewTime, s.HeadTime, s.Speed, dt, Duration);
        if (vt != s.ViewTime) State.Set(x => x with { ViewTime = vt, Reviewing = !(s.Reviewing && vt >= s.HeadTime - 1) && x.Reviewing });
        SyncView();
        if (!State.Get().Playing) return; // paused while revealing (pause on danger)
        TrackPace(now);
        EnsureRunning();
        if (vt >= Duration - 1e-6)
        {
            Pause();
            Ended?.Invoke();
            return;
        }

        RequestFrame();
    }

    private void StopLoop()
    {
        _cancelFrame?.Invoke();
        _cancelFrame = null;
        _loop++;
    }

    /// <summary>
    /// Start the run over (the desktop engine went away): what the engine computed is dropped, what the person marked
    /// stays. Paused at time 0.
    /// </summary>
    public void Restart()
    {
        Pause();
        Snapshots.Clear();
        View.SliceRecording?.Clear();
        _revealed.Clear();
        _requestedUntil = 0;
        _rewindFloor = null;
        _engine = null;
        State.Set(x => x with
        {
            ViewTime = 0, HeadTime = 0, Snapshot = null, Reviewing = false, Computing = false, WorkerSpeed = 0,
            Insights = [], ForecastInsights = [], Compare = null, Error = null,
        });
    }

    public void Dispose()
    {
        _disposed = true;
        StopLoop();
        foreach (var u in _unsubs) u();
        Controller.Dispose();
        Snapshots.Clear();
        View.SliceRecording?.Clear();
        Reveal = null;
        Ended = null;
    }

    /// <summary>The one place history is cut: the store and the recorder keep the same time order.</summary>
    private void CutHistory(double t)
    {
        Snapshots.TruncateAfter(t);
        View.SliceRecording?.TruncateAfter(t);
    }

    private static StatsPoint PickStats(SimStats s) => new(s.Time, s.BurntAreaHa, s.PerimeterKm, s.MaxIntensity, s.SpotFires);
}

public static class SessionSettings
{
    /// <summary>Keep the session's steps equal to the settings, now and on every change. From bindStepSettings of src/ui/settings.ts.</summary>
    public static Action BindStepSettings(SimSession session, SettingsStore store)
    {
        void Apply(Settings s)
        {
            var cur = session.State.Get();
            if (s.TimeStep != cur.TimeStep) session.SetTimeStep(s.TimeStep);
            if (s.SolverStep != cur.SolverStep) session.SetSolverStep(s.SolverStep);
        }

        Apply(store.Get());
        return store.Subscribe((s, _) => Apply(s), s => s.TimeStep, s => s.SolverStep);
    }
}
