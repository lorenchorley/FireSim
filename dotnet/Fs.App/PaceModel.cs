// The pace tracker: it only looks, it never changes a tier, a step or an option. From src/ui/paceModel.ts.
namespace Fs.App;

public enum PaceExclusion { Paused, Seeking, Hidden, MaxSpeed, SpinUp, Replay, Speed, Tier, Rewind, Rerun, Edit, Gap }

/// <summary>What the session knows at one frame, after it moved the clock.</summary>
public sealed class PaceFrame
{
    public double NowMs { get; set; }
    public bool Playing { get; set; }
    public bool Seeking { get; set; }
    public bool Hidden { get; set; }
    public double ViewTime { get; set; }
    public double HeadTime { get; set; }
    public double Duration { get; set; }
    public double Speed { get; set; } = 1;
    public bool SpinUp { get; set; }
    public bool Reviewing { get; set; }
    public string? Tier { get; set; }
    public double? Reruns { get; set; }
    public double? Capacity { get; set; }
    public double? Duty { get; set; }
    public bool Computing { get; set; }
}

public static class PaceModel
{
    public const double HeadEpsS = 1;
    public const double BinMs = 1000;
    public const int BinCount = 30;
    public const int RecentS = 10;
    public const double MinShareWallS = 1;
    public const double MinSpeedWallS = 9;
    public const double WaitingEnterShare = 0.15;
    public const double WaitingEnterHoldS = 6;
    public const double WaitingLeaveShare = 0.05;
    public const double WaitingLeaveHoldS = 20;
    public const double BehindEnterCapacity = 0.9;
    public const double BehindEnterDuty = 0.9;
    public const double BehindEnterHoldS = 10;
    public const double BehindLeaveCapacity = 0.97;
    public const double BehindLeaveDuty = 0.7;
    public const double BehindLeaveHoldS = 10;
    public const double GraceS = 15;
    public const double HiddenGraceS = 5;
    public const double GapMs = 2000;
    public const double MaxFrameS = 0.25;
    public const double MinHeadS = 1;
    public const double AnnounceEveryS = 120;

    public const string PACE_BUTTON_LABEL = "Simulation is running slower than your playback speed. Show details.";
    public const string PACE_ANNOUNCEMENT = "Simulation is running slower than your playback speed.";

    /// <summary>A plausible reading of each level, for the debug hook and for screenshots.</summary>
    public static PaceInfo ForcedPace(PaceLevel level, double nowMs) => new()
    {
        Level = level,
        Wanted = 60,
        Achieved = level == PaceLevel.Ok ? 60 : 38,
        WaitingShare = level == PaceLevel.Waiting ? 0.4 : 0,
        Capacity = level == PaceLevel.Ok ? 90 : 38,
        Duty = level == PaceLevel.Ok ? 0.4 : 0.97,
        AheadS = level == PaceLevel.Waiting ? 20 : 60,
        BufferS = level == PaceLevel.Waiting ? 0.3 : 1,
        SinceMs = nowMs,
    };

    /// <summary>The level to force from <c>?paceLevel=</c>; only in a dev build or with <c>?debug</c> in the address.</summary>
    public static PaceLevel? DebugPaceLevel(string search, bool dev)
    {
        var q = (search.StartsWith('?') ? search[1..] : search).Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Select(p => (Key: Uri.UnescapeDataString(p[0]), Value: p.Length > 1 ? Uri.UnescapeDataString(p[1]) : ""))
            .ToList();
        if (!dev && !q.Any(p => p.Key == "debug")) return null;
        return q.FirstOrDefault(p => p.Key == "paceLevel").Value switch
        {
            "ok" => PaceLevel.Ok,
            "behind" => PaceLevel.Behind,
            "waiting" => PaceLevel.Waiting,
            _ => null,
        };
    }

    /// <summary>Once on entering waiting, and at most once every two minutes.</summary>
    public static bool ShouldAnnounce(PaceLevel? prev, PaceLevel? next, double? lastAnnouncedMs, double nowMs)
    {
        if (next != PaceLevel.Waiting || prev == PaceLevel.Waiting) return false;
        return lastAnnouncedMs is null || nowMs - lastAnnouncedMs >= AnnounceEveryS * 1000;
    }
}

public sealed class PaceTracker
{
    private sealed class Bin
    {
        public double Sec = -1, Wall, Moved, Clamped, Busy;
    }

    private record struct Sums(double Wall, double Moved, double Clamped, double Busy);

    private readonly Bin[] _bins = Enumerable.Range(0, PaceModel.BinCount).Select(_ => new Bin()).ToArray();
    private PaceLevel? _forced;
    private (double NowMs, double Head, double Speed, string? Tier, double? Reruns)? _prev;
    private (double NowMs, double View)? _last;
    private PaceLevel _level = PaceLevel.Ok;
    private double _levelSince;
    private double _publishedSec = -1;
    private double? _aboveSince;
    private double? _belowSince;
    private double? _behindSince;
    private double? _behindEndSince;
    private double? _graceUntil;
    private double _pendingGraceS = PaceModel.GraceS;

    /// <summary>What was last returned.</summary>
    public PaceInfo? Info { get; private set; }

    private void ClearWindow()
    {
        foreach (var b in _bins) b.Sec = -1;
        _last = null;
        _level = PaceLevel.Ok;
        _aboveSince = _belowSince = _behindSince = _behindEndSince = null;
        _publishedSec = -1;
    }

    private static bool WhileTrue(PaceExclusion r) => r is PaceExclusion.Paused or PaceExclusion.Seeking or PaceExclusion.Hidden
        or PaceExclusion.MaxSpeed or PaceExclusion.SpinUp or PaceExclusion.Replay;

    private PaceInfo? Drop(PaceExclusion reason, double nowMs)
    {
        ClearWindow();
        if (WhileTrue(reason))
        {
            // The state may last a long time: forget the last frame, and start the wait when it ends.
            _prev = null;
            _graceUntil = null;
            _pendingGraceS = reason == PaceExclusion.Hidden ? PaceModel.HiddenGraceS : PaceModel.GraceS;
        }
        else
        {
            // A gap in the frames is like the app having been hidden: the wait is the short one.
            _graceUntil = nowMs + (reason == PaceExclusion.Gap ? PaceModel.HiddenGraceS : PaceModel.GraceS) * 1000;
        }

        Info = null;
        return Info;
    }

    private static double Mod(double a, double n) => (a % n + n) % n;

    private Bin BinFor(double nowMs)
    {
        var sec = Math.Floor(nowMs / PaceModel.BinMs);
        var b = _bins[(int)Mod(sec, PaceModel.BinCount)];
        if (b.Sec != sec)
        {
            b.Sec = sec;
            b.Wall = b.Moved = b.Clamped = b.Busy = 0;
        }

        return b;
    }

    /// <summary>Sum of the last <paramref name="seconds"/> bins up to <paramref name="nowMs"/>.</summary>
    private Sums WindowOf(double nowMs, int seconds)
    {
        var cur = Math.Floor(nowMs / PaceModel.BinMs);
        var w = new Sums();
        foreach (var b in _bins)
        {
            if (b.Sec > cur - seconds && b.Sec <= cur)
            {
                w.Wall += b.Wall;
                w.Moved += b.Moved;
                w.Clamped += b.Clamped;
                w.Busy += b.Busy;
            }
        }

        return w;
    }

    private static bool Held(double? since, double nowMs, double holdS) => since is not null && nowMs - since >= holdS * 1000;

    private PaceExclusion? ExclusionOf(PaceFrame f)
    {
        if (!f.Playing) return PaceExclusion.Paused;
        if (f.Seeking) return PaceExclusion.Seeking;
        if (f.Hidden) return PaceExclusion.Hidden;
        if (!double.IsFinite(f.Speed) || !(f.Speed > 0)) return PaceExclusion.MaxSpeed;
        if (f.SpinUp || f.HeadTime < PaceModel.MinHeadS) return PaceExclusion.SpinUp;
        if (f.Reviewing) return PaceExclusion.Replay;
        if (_prev is { } p)
        {
            if (f.Speed != p.Speed) return PaceExclusion.Speed;
            if (f.Tier != p.Tier) return PaceExclusion.Tier;
            if (f.Reruns != p.Reruns) return PaceExclusion.Rerun;
            if (f.HeadTime < p.Head - PaceModel.HeadEpsS) return PaceExclusion.Rewind;
            if (f.NowMs - p.NowMs > PaceModel.GapMs) return PaceExclusion.Gap;
        }

        return null;
    }

    /// <summary>Feed one frame. The same object comes back until there is something new to say.</summary>
    public PaceInfo? Frame(PaceFrame f)
    {
        if (_forced is not null) return Info;
        var reason = ExclusionOf(f);
        _prev = (f.NowMs, f.HeadTime, f.Speed, f.Tier, f.Reruns);
        if (reason is { } r) return Drop(r, f.NowMs);
        // Judgeable. The first such frame after a state that lasted starts the wait.
        _graceUntil ??= f.NowMs + _pendingGraceS * 1000;
        if (f.NowMs < _graceUntil) return null;

        if (_last is { } last)
        {
            var dt = Math.Min(PaceModel.MaxFrameS, Math.Max(0, (f.NowMs - last.NowMs) / 1000));
            if (dt > 0)
            {
                var b = BinFor(f.NowMs);
                b.Wall += dt;
                b.Moved += Math.Max(0, f.ViewTime - last.View);
                // Held at the newest result: the clock cannot move, and there is more to compute.
                if (f.ViewTime >= f.HeadTime - PaceModel.HeadEpsS && f.HeadTime < f.Duration - PaceModel.HeadEpsS) b.Clamped += dt;
                if (f.Computing) b.Busy += dt;
            }
        }

        _last = (f.NowMs, f.ViewTime);

        var w = WindowOf(f.NowMs, PaceModel.RecentS);
        double? share = w.Wall >= PaceModel.MinShareWallS ? w.Clamped / w.Wall : null;
        double? capacity = f.Capacity is { } c && double.IsFinite(c) && c > 0 ? c : null;
        double? duty = f.Duty is { } d && double.IsFinite(d) ? d : w.Wall >= PaceModel.MinShareWallS ? w.Busy / w.Wall : null;

        // Each timer runs while its condition holds without a break.
        _aboveSince = share is not null && share >= PaceModel.WaitingEnterShare ? _aboveSince ?? f.NowMs : null;
        _belowSince = share is not null && share < PaceModel.WaitingLeaveShare ? _belowSince ?? f.NowMs : null;
        var slow = capacity is not null && duty is not null && capacity < PaceModel.BehindEnterCapacity * f.Speed && duty >= PaceModel.BehindEnterDuty;
        _behindSince = slow ? _behindSince ?? f.NowMs : null;
        // No evidence of lag counts as the way out.
        var recovered = capacity is null || duty is null || capacity >= PaceModel.BehindLeaveCapacity * f.Speed || duty < PaceModel.BehindLeaveDuty;
        _behindEndSince = recovered ? _behindEndSince ?? f.NowMs : null;

        var behindHeld = Held(_behindSince, f.NowMs, PaceModel.BehindEnterHoldS);
        var next = _level;
        if (_level == PaceLevel.Waiting)
        {
            if (Held(_belowSince, f.NowMs, PaceModel.WaitingLeaveHoldS)) next = behindHeld ? PaceLevel.Behind : PaceLevel.Ok;
        }
        else if (Held(_aboveSince, f.NowMs, PaceModel.WaitingEnterHoldS))
        {
            next = PaceLevel.Waiting;
        }
        else if (_level == PaceLevel.Behind)
        {
            if (Held(_behindEndSince, f.NowMs, PaceModel.BehindLeaveHoldS)) next = PaceLevel.Ok;
        }
        else if (behindHeld)
        {
            next = PaceLevel.Behind;
        }

        // Publish when the level changes, and otherwise about once a second.
        var sec = Math.Floor(f.NowMs / PaceModel.BinMs);
        if (next == _level && Info is not null && sec == _publishedSec) return Info;
        if (next != _level || Info is null) _levelSince = f.NowMs;
        _level = next;
        _publishedSec = sec;
        Info = new PaceInfo
        {
            Level = _level,
            Wanted = f.Speed,
            Achieved = w.Wall >= PaceModel.MinSpeedWallS ? w.Moved / w.Wall : null,
            WaitingShare = w.Wall > 0 ? w.Clamped / w.Wall : 0,
            Capacity = capacity,
            Duty = duty,
            AheadS = Math.Max(0, f.HeadTime - f.ViewTime),
            BufferS = Math.Max(0, f.HeadTime - f.ViewTime) / f.Speed,
            SinceMs = _levelSince,
        };
        return Info;
    }

    public PaceInfo? Exclude(PaceExclusion reason, double nowMs) => _forced is not null ? Info : Drop(reason, nowMs);

    /// <summary>Debug hook: publish a canned level whatever the frames say; null gives control back.</summary>
    public PaceInfo? Force(PaceLevel? next, double nowMs = 0)
    {
        _forced = next;
        if (next is { } level)
        {
            ClearWindow();
            Info = PaceModel.ForcedPace(level, nowMs);
        }
        else
        {
            Info = null;
            _graceUntil = null;
            _pendingGraceS = PaceModel.GraceS;
        }

        return Info;
    }
}
