// What fills the "Recent events" ring during a run: slow-run episodes, the engine's events, the background and foreground
// pair, the first thinning of the history. From src/ui/runEvents.ts. Events never carry a coordinate or a name.
using static Fs.App.Core.Units;
using static Fs.App.Format;

namespace Fs.App;

/// <summary>Turns the pace levels into slow-run episodes: one event per change of level.</summary>
public sealed class PaceWatch(EventLog log)
{
    private PaceLevel _level = PaceLevel.Ok;
    private double _t0;
    private double _worst = double.PositiveInfinity;
    private string? _reason;
    private bool _reasonSaid;

    /// <summary>" Likely reason: …", once per episode.</summary>
    private string Because()
    {
        if (string.IsNullOrEmpty(_reason) || _reasonSaid) return "";
        _reasonSaid = true;
        return $" Likely reason: {_reason}.";
    }

    public void Observe(PaceInfo? pace, double runS, string? reason = null)
    {
        var level = pace?.Level ?? PaceLevel.Ok;
        var was = _level;
        if (level == PaceLevel.Ok && was == PaceLevel.Ok) return;
        if (was == PaceLevel.Ok)
        {
            _t0 = log.Now();
            _worst = double.PositiveInfinity;
            _reason = null;
            _reasonSaid = false;
        }

        if (level != PaceLevel.Ok && !string.IsNullOrEmpty(reason)) _reason = reason;
        // The slowest ratio is what playback achieved against what was asked for; the sentences name what the worker computes.
        var played = pace is null ? null : pace.Achieved ?? pace.Capacity;
        if (pace is not null && level != PaceLevel.Ok && played is { } p && pace.Wanted > 0) _worst = Math.Min(_worst, p / pace.Wanted);
        if (level == was) return;
        _level = level;
        var why = Because();
        var computing = pace is null ? null : pace.Capacity ?? pace.Achieved;
        var asked = pace is null ? "" : FormatSpeedMultiple(JsRound(pace.Wanted));
        var now = computing is { } c ? $"about {FormatSpeedMultiple(JsRound(c))}" : "slower";
        if (level == PaceLevel.Ok)
        {
            var worst = double.IsFinite(_worst) ? FormattableString.Invariant($" Slowest: about {JsRound(100 * Math.Min(1, _worst))} % of the speed asked for.") : "";
            var after = RunEvents.Waited(log.Now() - _t0);
            log.Add(EventKind.Slow, pace is not null ? $"Back at the speed asked for after {after}.{worst}{why}" : $"The slow spell ended after {after} (playback was paused, jumped or changed speed).{worst}{why}", runS);
        }
        else if (was == PaceLevel.Ok)
        {
            log.Add(EventKind.Slow, level == PaceLevel.Waiting ? $"Playback is waiting for the simulation: computing {now}, asked for {asked}.{why}" : $"The simulation is falling behind: computing {now}, asked for {asked}.{why}", runS);
        }
        else
        {
            log.Add(EventKind.Slow, level == PaceLevel.Waiting ? $"Playback is now waiting for the simulation.{why}" : $"Playback is no longer waiting, but the simulation is still behind.{why}", runS);
        }
    }
}

/// <summary>One watched run. The screen tells it when the app is hidden and calls Stop when the run goes.</summary>
public sealed class RunWatch
{
    private readonly Action<bool> _visibility;
    private readonly Action _stop;
    private bool _stopped;

    internal RunWatch(Action<bool> visibility, Action stop) => (_visibility, _stop) = (visibility, stop);

    public void Visibility(bool hidden)
    {
        if (!_stopped) _visibility(hidden);
    }

    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _stop();
    }
}

public static class RunEvents
{
    /// <summary>A span of wall time in words: "5 s", "2 min 10 s", "1 h 3 min".</summary>
    public static string Waited(double ms)
    {
        var s = Math.Max(0, JsRound(ms / 1000));
        return s < 60 ? FormattableString.Invariant($"{s} s")
            : s < 3600 ? FormattableString.Invariant($"{Math.Floor(s / 60)} min {s % 60} s")
            : FormattableString.Invariant($"{Math.Floor(s / 3600)} h {Math.Floor(s % 3600 / 60)} min");
    }

    /// <summary>
    /// Watch one run: reset the log, then record slow-run episodes, the engine's events, going to the background and coming
    /// back, and the first thinning of the history.
    /// </summary>
    public static RunWatch WatchRun(Store<SessionState> state, Func<(int ThinnedCount, double Spacing)> snapshots, EventLog log,
        Func<Action<IReadOnlyList<PerfEvent>>, Action>? onEngineEvents = null)
    {
        log.Begin();
        log.Add(EventKind.Run, "Run started.", 0);
        var pace = new PaceWatch(log);
        // An event is delivered with every snapshot that carries it, so the UI drops one it has seen. The key is the seq with the
        // wall time: a new engine instance restarts its seq at 1, and its events must not be taken for the old instance's.
        var seen = new OrderedDictionary<string, bool>();
        var thinned = false;
        double hiddenAt = 0;
        var offPace = state.Subscribe((s, _) =>
        {
            var e = s.Snapshot?.Engine;
            pace.Observe(s.Pace, s.ViewTime, PaceSheetModel.LeadingReason(s.Pace, e is null ? null : new PaceSheetEngine(e.Tier, e.Mock == true, e.Perf)));
        }, s => s.Pace);

        void Take(IReadOnlyList<PerfEvent> events)
        {
            foreach (var e in events)
            {
                var key = FormattableString.Invariant($"{e.Seq}@{e.WallMs}");
                if (!seen.TryAdd(key, true)) continue;
                if (seen.Count > 64) seen.RemoveAt(0);
                log.Add(KindOf(e.Kind), e.Text, e.SimS, e.WallMs);
            }
        }

        // The session hands over the events of every snapshot as it arrives; the picture on screen carries only the newest engine
        // report, so on its own it would lose the events of a snapshot that was not the newest when the picture changed.
        var offEvents = onEngineEvents?.Invoke(Take);
        var offSnap = state.Subscribe((s, _) =>
        {
            if (offEvents is null) Take(s.Snapshot?.Engine?.Perf?.Events ?? []);
            // Only a store that really thinned its history says so: pictures far apart early in a run are not it.
            var (count, spacing) = snapshots();
            if (!thinned && count > 0)
            {
                thinned = true;
                log.Add(EventKind.History, FormattableString.Invariant($"The history memory is full: older pictures are now about {JsRound(spacing)} s apart."), s.ViewTime);
            }
        }, s => s.Snapshot);

        void Visibility(bool hidden)
        {
            var t = state.Get().ViewTime;
            if (hidden)
            {
                hiddenAt = log.Now();
                log.Add(EventKind.App, "The app went to the background.", t);
            }
            else if (hiddenAt > 0)
            {
                log.Add(EventKind.App, $"The app came back after {Waited(log.Now() - hiddenAt)} in the background.", t);
                hiddenAt = 0;
            }
        }

        return new RunWatch(Visibility, () =>
        {
            offPace();
            offEvents?.Invoke();
            offSnap();
        });
    }

    private static EventKind KindOf(PerfEventKind kind) => kind switch
    {
        PerfEventKind.Tier => EventKind.Tier,
        PerfEventKind.LongSteps => EventKind.LongSteps,
        PerfEventKind.Rewind => EventKind.Rewind,
        _ => EventKind.Restore,
    };
}
