// The content of the "Simulation debug statistics" screen: groups of rows and the "Copy" text. From src/ui/debugStats.ts.
// Every number is a measurement or a value the app was given; a number that is not there says so. The text never holds a
// coordinate, a custom place name or an identifier. What belongs to other parts (the desktop link, the Desktop detail, the
// pace, the recording's span) comes in as words.
using System.Globalization;
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.App;

/// <summary>A run made with a finer Desktop detail: the label, and the value and note of its row.</summary>
public sealed record RunDetail(string Label, string Value, string Note);

/// <summary>What the run is. No coordinates and no name: a bundled site is looked up by its id prefix.</summary>
public sealed record RunFacts(string Id, double ExtentM, double FireCellM, double DurationS, double StartTimeMs, double Seed)
{
    public RunDetail? Detail { get; init; }
}

/// <summary>The computer a run computes on, when it is not this device. The words are desktopWords.ts's.</summary>
public sealed record DesktopFacts(string Name, string CoresWords, string WhereText, bool Closed = false, bool Restarted = false);

/// <summary>Level is "ok", "behind" or "waiting".</summary>
public sealed record PaceFacts(string Level, double? Achieved, double? WaitingShare);

public sealed record PlaybackFacts(
    bool Playing, double ViewTime, double HeadTime, double Speed, bool Seeking, bool Reviewing, PaceFacts? Pace, double WorkerSpeed);

public sealed record StoreFacts(
    double Bytes, double MaxBytes, int Keyframes, double KeyframeBytes, double NewestBytes, int Frames, double SpacingS, double DisplayStepS,
    (double Start, double End)? Range);

/// <summary>State is "off", "waiting", "recording" or "failed"; OffFor is "preset", "chord" or null.</summary>
public sealed record SliceRecordingStatus(string State, string? OffFor, int Count, double Bytes, double BudgetBytes);

/// <summary>Span is spanWords() of the recording with the scenario's clock, or null while there is no sample.</summary>
public sealed record SliceRecordingFacts(SliceRecordingStatus Status, string? Span);

public sealed record FrameStatsInfo(
    double? Fps10, double? FrameMeanMs, double? FrameP95Ms, int Over33, int Over100, int Frames, double DrawCalls, double Triangles, double Textures,
    double PixelRatio, double PixelRatioCap, int DprDrops, double CanvasW, double CanvasH, double? LastDrawAgeS);

public sealed record QualityInfo(
    string Tier, string Source, double? Cores, double? MemoryGb, double TerrainSamples, double TreeBudget, double CanopyTriangles, double PixelRatioCap,
    double FlameSites, double SmokePuffs, bool TreeSwayDefault);

public sealed record TerrainDrawStats(
    double? SharpenedShare, double? SharpenMs, double? MaskMs, double? MeshMs, double? GradientMs, double MeshVertices, double MeshTriangles, string RockDetail);

public sealed record WindGlyphStats(
    string? Idle, int Level, double Count, double Segments, double CellPx, double CellM, int Rebuilds, double LastMs, double SliceP95Ms,
    double SliceMaxMs, int SlicesLast, string Detail, bool Glyphs, bool Streaks);

public sealed record LongTaskSummary(bool Supported, int Count, double TotalMs, double MaxMs);

public sealed record HistoryBudget(double Bytes, double? MemoryGb);

public sealed record JsHeap(double UsedBytes, double? TotalBytes, double? LimitBytes);

/// <summary>What app.js pageRecord() says of the page.</summary>
public sealed record PageRecord
{
    public string[] Errors { get; init; } = [];
    public double[][]? LongTasks { get; init; }
    public double NowMs { get; init; }
    public JsHeap? Heap { get; init; }
    public bool Hidden { get; init; }
    public double TzOffsetMin { get; init; }
}

public sealed record BuildFacts(string Version, string Id, string Mode);

public sealed record ClockFacts(double NowMs, double BootMs, double? RunStartMs, double TzOffsetMin);

public sealed record DebugStatsInput
{
    /// <summary>The newest engine report; null before the first picture.</summary>
    public EngineInfo? Engine { get; init; }
    /// <summary>The demo engine runs: nothing is simulated.</summary>
    public bool MockEngine { get; init; }
    public DesktopFacts? Desktop { get; init; }
    /// <summary>The run, or null when no run was started.</summary>
    public RunFacts? Run { get; init; }
    public PlaybackFacts? Playback { get; init; }
    public FrameStatsInfo? Frames { get; init; }
    public LongTaskSummary LongTasks { get; init; } = new(false, 0, 0, 0);
    public QualityInfo? Quality { get; init; }
    /// <summary>"set", "detail" or null: what asked for the picture quality when the view was built.</summary>
    public string? QualityAsk { get; init; }
    public TerrainDrawStats? Terrain { get; init; }
    /// <summary>False when this build cannot say; true with a null Terrain means nothing was sharpened.</summary>
    public bool TerrainKnown { get; init; }
    public StoreFacts? Store { get; init; }
    public SliceRecordingFacts? SliceRecording { get; init; }
    public WindGlyphStats? WindGlyphs { get; init; }
    public SpeedTestFacts? SpeedTest { get; init; }
    public HistoryBudget? HistoryBudget { get; init; }
    public JsHeap? Heap { get; init; }
    public DeviceNow Device { get; init; } = new();
    public DeviceLater? DeviceLater { get; init; }
    public IReadOnlyList<LogEvent> Events { get; init; } = [];
    /// <summary>Uncaught errors since the app started, oldest first.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];
    /// <summary>Texts that must never appear (a custom place's name).</summary>
    public IReadOnlyList<string> Hide { get; init; } = [];
    public BuildFacts Build { get; init; } = new("Not available", "dev", "development");
    public ClockFacts Clock { get; init; } = new(double.NaN, 0, null, 0);
    /// <summary>The bundled sites by id; a scenario whose id starts with one of them is named by it.</summary>
    public IReadOnlyDictionary<string, string> SiteNames { get; init; } = new Dictionary<string, string>();
}

public sealed record StatRow(string Id, string Label, string Value)
{
    public string? Note { get; init; }
    /// <summary>The value changes while the run goes on.</summary>
    public bool Live { get; init; }
    /// <summary>A series for the tiny chart on the screen (Value is then empty).</summary>
    public double?[]? Spark { get; init; }
}

public sealed record StatGroup(string Id, string Title, string Summary, StatRow[] Rows);

/// <summary>Status is "Live", "Paused", "Finished", "No run yet" or "Demo engine".</summary>
public sealed record DebugStatsHeader(string CopiedAt, string App, string Run, string? Seed, string Status, string? Detail);

public sealed record DebugStatsPage(string Title, DebugStatsHeader Header, StatGroup[] Groups);

public static partial class DebugStats
{
    public const string TITLE = "Simulation debug statistics";
    public const string END_MARKER = "-- end --";

    private const string NOT_YET = "Not measured yet";
    private const string NO_RUN = "No run yet";
    private const string NA = "Not available";
    private const string NA_PHONE = "Not available on this phone";
    private const string READING = "Reading...";
    private const double MIB = 1024 * 1024;
    private const string NB = "\u00a0";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ───────────────────────────── small formatters ─────────────────────────────

    private static bool Ok(double? v) => v is { } x && double.IsFinite(x);
    private static string N(double v) => JsText.Number(v);
    private static string Fix(double v, int d) => v.ToString("F" + d, Inv);
    private static double Round(double v) => Math.Floor(v + 0.5);
    private static string Num(double? v, int d = 0, string unit = "") => Ok(v) ? $"{Fix(v!.Value, d)}{unit}" : NOT_YET;
    private static string Ms(double? v) => Ok(v) ? $"{(v < 10 ? Fix(v!.Value, 1) : Fix(v!.Value, 0))}{NB}ms" : NOT_YET;
    private static string Sec(double? v) => Ok(v) ? $"{(v >= 10 || Math.Abs(v!.Value - Round(v.Value)) < 0.05 ? Fix(v!.Value, 0) : Fix(v!.Value, 1))}{NB}s" : NOT_YET;
    private static string SpeedX(double? v) => Ok(v) ? $"{(v >= 10 ? Fix(v!.Value, 0) : Fix(v!.Value, 1))}×" : NOT_YET;
    private static string Pct(double? share) => Ok(share) ? $"{Fix(Round(share!.Value * 100), 0)}{NB}%" : NOT_YET;
    private static string Bytes(double? b) => Ok(b) ? Fs.Solver.Core.Datasets.FormatBytes(b).Replace(" ", NB) : NOT_YET;
    private static string YesNo(bool b) => b ? "Yes" : "No";
    private static string Metres(double v) => $"{Fix(v, v < 100 && v % 1 != 0 ? 1 : 0)}{NB}m";

    private static string Hms(double? s)
    {
        if (!Ok(s)) return NOT_YET;
        var t = Math.Max(0, Round(s!.Value));
        static string P(double n) => N(n).PadLeft(2, '0');
        return $"{P(Math.Floor(t / 3600))}:{P(Math.Floor(t % 3600 / 60))}:{P(t % 60)}";
    }

    private static string FramesPerSecond(double v) => $"{Fix(v, 0)}{NB}frame{(Fix(v, 0) == "1" ? "" : "s")} per second";
    private static string LongSpan(double s) => Format.FormatDuration(s).Replace(" ", NB);

    // runEvents.ts waited().
    private static string Waited(double ms)
    {
        var s = Math.Max(0, Round(ms / 1000));
        return s < 60 ? $"{N(s)} s" : s < 3600 ? $"{N(Math.Floor(s / 60))} min {N(s % 60)} s" : $"{N(Math.Floor(s / 3600))} h {N(Math.Floor(s % 3600 / 60))} min";
    }

    private static string Iso(double ms) => DateTime.UnixEpoch.AddMilliseconds(Math.Truncate(ms)).ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss", Inv);

    /// <summary>"2026-10-11 14:32:05" in the phone's time (the offset is given).</summary>
    private static string LocalStamp(double nowMs, double offsetMin, bool withDate = true)
    {
        if (!double.IsFinite(nowMs)) return withDate ? "----/--/-- --:--:--" : "--:--:--";
        var iso = Iso(nowMs + offsetMin * 60_000);
        return withDate ? $"{iso[..10]} {iso[11..19]}" : iso[11..19];
    }

    private static string OffsetName(double offsetMin)
    {
        if (offsetMin == 0) return "UTC";
        var a = Math.Abs(offsetMin);
        return $"UTC{(offsetMin < 0 ? '-' : '+')}{N(Math.Floor(a / 60))}{(a % 60 != 0 ? $":{N(a % 60).PadLeft(2, '0')}" : "")}";
    }

    private static string TierName(QualityTier t) => t switch
    {
        QualityTier.Fast => "Fast (surface wind)",
        QualityTier.Standard => "Standard (3-D air)",
        _ => "High (finer 3-D air)",
    };

    private static string ModuleName(string id) => id switch
    {
        "air" => "3-D air step",
        "fire" => "Fire spread",
        "coupling" => "Coupling (wind sampling, heat)",
        "embers" => "Embers",
        "moisture" => "Moisture and sun",
        "detectors" => "Detectors and insight cards",
        "picture" => "Picture build",
        "checkpoints" => "Checkpoints",
        "other" => "Everything else",
        _ => Cap(id),
    };

    [GeneratedRegex(@"\b(?:https?|capacitor|file|blob)://\S*", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRe();

    [GeneratedRegex(@"-?[0-9]+\.[0-9]{3,}")]
    private static partial Regex LongDecimalRe();

    [GeneratedRegex(@"-?[0-9]{1,3}\.[0-9]+\s*,\s*-?[0-9]{1,3}\.[0-9]+")]
    private static partial Regex PairRe();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRe();

    // encodeURIComponent leaves ! * ' ( ) as they are.
    private static string EncodeUriComponent(string s) =>
        Uri.EscapeDataString(s).Replace("%21", "!").Replace("%2A", "*").Replace("%27", "'").Replace("%28", "(").Replace("%29", ")");

    /// <summary>A line made safe to copy: first line only, links gone, coordinates hidden, and every text in `hide` replaced.</summary>
    public static string ScrubError(string text, IReadOnlyList<string>? hide = null)
    {
        foreach (var h in (hide ?? []).Where(h => h.Trim().Length > 1))
            foreach (var form in new[] { h, SpacesRe().Replace(h, "+"), EncodeUriComponent(h) })
                text = text.Replace(form, "<place>");
        var line = text.Split('\n')[0];
        line = LinkRe().Replace(line, "<link>");
        line = LongDecimalRe().Replace(line, "<number>");
        line = PairRe().Replace(line, "<position>");
        line = SpacesRe().Replace(line, " ").Trim();
        if (line.Length > 160) line = line[..160];
        return line.Length > 0 ? line : "Unknown error";
    }

    private static StatRow R(string id, string label, string value, string? note = null, bool live = false) =>
        new(id, label, value) { Note = string.IsNullOrEmpty(note) ? null : note, Live = live };

    // ───────────────────────────── the groups ─────────────────────────────

    /// <summary>Why this picture tier is in use.</summary>
    public static string PictureQualityWhy(QualityInfo q, string? ask)
    {
        if (q.Source == "option") return ask == "set" ? "set by you" : ask == "detail" ? "asked for by the Detail profile" : "asked for by the app";
        var cores = Ok(q.Cores) ? $"{N(q.Cores!.Value)} cores" : "cores not reported (counted as 4)";
        var mem = Ok(q.MemoryGb) ? $"{N(q.MemoryGb!.Value)} GB" : "memory not reported (counted as 4 GB)";
        return $"guessed from this phone: {cores}, {mem}";
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string PhoneClass(DeviceNow d) =>
        $"{(Ok(d.Cores) ? $"{N(d.Cores!.Value)} cores" : "cores not reported")}, {(Ok(d.MemoryGb) ? $"about {N(d.MemoryGb!.Value)}{NB}GB memory class" : "memory class not reported")}";

    private static string? BundledSite(string id, IReadOnlyDictionary<string, string> sites) =>
        sites.Where(s => id.StartsWith(s.Key + "-", StringComparison.Ordinal)).Select(s => s.Value).FirstOrDefault();

    private static string PacePhrase(PaceFacts? p) =>
        p is null ? "Not judged now" : p.Level == "ok" ? "Keeping up" : p.Level == "behind" ? "Falling behind the speed asked for" : "Waiting for the simulation";

    /// <summary>The 3-D air step's mean wall time: the air module of "Where the time goes".</summary>
    private static double? AirStepMs(EngineInfo e)
    {
        var m = e.Perf?.Modules.FirstOrDefault(x => x.Id == PerfModuleId.Air);
        return m is not null && Ok(m.Ms) ? m.Ms : e.Atmosphere.MeanStepMs;
    }

    private static StatGroup G(string id, string title, StatRow[] rows, string? summary = null) =>
        new(id, title, summary ?? $"{rows[0].Label}: {rows[0].Value}", rows);

    private static string NoEngine(DebugStatsInput i) => i.MockEngine ? "Demo engine" : NO_RUN;
    private static string Absent(DebugStatsInput i) => i.Engine is not null ? "Not reported by this engine" : NoEngine(i);
    private static string SpeedAsked(double s) => double.IsFinite(s) ? SpeedX(s) : "Max (as fast as possible)";

    private static StatGroup SummaryGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        var phone = PhoneClass(i.Device);
        string line;
        if (i.MockEngine) line = $"The demo engine is running: nothing is simulated, so there are no engine numbers. This phone: {phone}.";
        else if (e is null) line = $"{(i.Run is not null ? "The engine has not reported yet" : NO_RUN)}. This phone: {phone}.";
        else
        {
            var s = e.Perf?.Speed.S10 ?? e.Run.SimSecondsPerWallSecond;
            var asked = i.Playback is { } p ? $" ({(double.IsFinite(p.Speed) ? SpeedX(p.Speed) : "as fast as possible")} asked for)" : "";
            var where = i.Desktop is { Restarted: false } d ? $"On the desktop ({d.Name}, {d.CoresWords}): " : "";
            line = $"{where}{TierName(e.Tier)}, computing {(Ok(s) ? $"about {SpeedX(s)}" : "at a speed not measured yet")}{asked}; engine memory {(e.Memory is { } m ? Bytes(m.TotalBytes) : "not measured yet")}; this phone: {phone}.";
        }

        // A run made with a finer Desktop detail starts with the label, so a pasted headline cannot be taken for a standard run.
        var finer = i.Run?.Detail is { } det ? $"{det.Label}. " : "";
        return G("summary", "Summary", [R("headline", "In one line", $"{finer}{line}", live: true)], "Tier, speed, memory and this phone in one line");
    }

    private static StatGroup RunGroup(DebugStatsInput i)
    {
        var (build, d, clock, r, p) = (i.Build, i.Device, i.Clock, i.Run, i.Playback);
        var rows = new List<StatRow>
        {
            R("app", "App version", build.Version),
            R("build", "Build", $"{build.Id} ({build.Mode})"),
            R("platform", "Platform", d.Platform == "web" ? "Web browser" : $"{d.Platform} (the app)"),
            R("engine-source", "Engine", i.MockEngine ? "Demo engine (nothing is simulated)" : "Full model"),
        };
        // Only a run that computes on the desktop has this row.
        if (i.Desktop is { } dk)
            rows.Add(R("engine-where", "Engine runs on", dk.WhereText, dk.Restarted ? "This phone computes the run again, from the start; nothing of the desktop run is in it" : "The desktop computes the run and this phone draws it", true));
        var km = r is not null ? $"{Fix(r.ExtentM / 1000, r.ExtentM % 1000 != 0 ? 1 : 0)}{NB}km" : "";
        if (r is null)
        {
            rows.Add(R("place", "Place", NO_RUN));
            rows.Add(R("clock", "Run clock", NO_RUN, live: true));
        }
        else
        {
            rows.Add(R("place", "Place", BundledSite(r.Id, i.SiteNames) ?? "A custom place (its name and position are never copied)"));
            rows.Add(R("area", "Area", $"{km} square"));
            rows.Add(R("cell", "Fire cell", Metres(r.FireCellM)));
            if (r.Detail is { } det) rows.Add(R("detail", "Desktop detail", det.Value, det.Note));
            rows.Add(R("duration", "Run length", LongSpan(r.DurationS)));
            rows.Add(R("start", "Scenario start", double.IsFinite(r.StartTimeMs) ? $"{Iso(r.StartTimeMs)[..16].Replace('T', ' ')} UTC" : NOT_YET));
            rows.Add(R("seed", "Seed", N(r.Seed)));
            rows.Add(R("deterministic", "Deterministic", i.Engine is { } e ? (e.Run.Deterministic ? "Yes: the same choices give exactly the same result" : "No") : NOT_YET));
            rows.Add(R("clock", "Run clock", p is not null ? Hms(p.ViewTime) : NOT_YET, p is { Reviewing: true } ? "Looking at an earlier time" : null, true));
            rows.Add(R("computed", "Computed up to", p is not null ? Hms(p.HeadTime) : NOT_YET, live: true));
            rows.Add(R("wall-run", "Wall time since the run started", clock.RunStartMs is { } started && double.IsFinite(started) ? Waited(clock.NowMs - started) : NOT_YET, live: true));
        }

        rows.Add(R("wall-boot", "Wall time since the app started", Waited(clock.BootMs), live: true));
        return G("run", "Run", [.. rows], r is not null
            ? $"{BundledSite(r.Id, i.SiteNames) ?? "A custom place"}, {km}, {Metres(r.FireCellM)} cells{(r.Detail is not null ? " (finer grid, results differ, not validated)" : "")}, seed {N(r.Seed)}"
            : NO_RUN);
    }

    private static string CauseWords(TierCause c) => c switch
    {
        TierCause.Requested => "Asked for at the start",
        TierCause.AutoTune => "The timing test",
        TierCause.AutoPending => "The timing test is still running",
        TierCause.AutoDefault => "Auto without a timing test",
        _ => "Changed during the run",
    };

    private static StatGroup ChoicesGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        if (e is null) return G("choices", "Choices", [R("tier", "Tier in use", NoEngine(i))]);
        var a = e.AutoTune;
        var c = e.Cadence;
        var requested = e.TierRequested switch
        {
            TierRequest.Auto => $"Auto (decided when the run starts, from a short timing test on {(i.Desktop is { Restarted: false } ? "the desktop" : "this phone")})",
            TierRequest.Fast => TierName(QualityTier.Fast),
            TierRequest.Standard => TierName(QualityTier.Standard),
            _ => TierName(QualityTier.High),
        };
        var rows = new List<StatRow>
        {
            R("tier", "Tier in use", TierName(e.Tier), e.TierReason, true),
            R("requested", "Tier asked for", requested),
            R("cause", "How it was decided", CauseWords(e.TierCause)),
        };
        if (e.TierChangedAt is { } at) rows.Add(R("changed-at", "Tier changed at", Hms(at)));
        if (a is not null)
        {
            var warm = Ok(a.WarmupMeanMs) ? $"; the warm-up steps before it averaged {Ms(a.WarmupMeanMs)}" : "";
            rows.Add(R("autotune", "Timing test", $"{Ms(a.StepMs)} per 3-D air step over {a.Steps} steps{warm}", $"Predicted {Sec(a.PredictedS)} for the whole run against a limit of {Sec(a.BudgetS)}; chose {TierName(a.Chosen)}"));
        }
        else if (e.TierRequested == TierRequest.Auto) rows.Add(R("autotune", "Timing test", NOT_YET));

        var p = i.Playback;
        rows.Add(R("display-step", "Display step", $"A picture every {LongSpan(c.DisplayStepS)}"));
        rows.Add(R("solver-limit", "Solver step limit", c.SolverMaxStepS > 0 ? $"{Sec(c.SolverMaxStepS)} (your setting)" : Sec(c.SolverFloorS) == Sec(c.SolverBoundS) ? $"Automatic ({Sec(c.SolverBoundS)})" : $"Automatic ({Sec(c.SolverFloorS)} to {Sec(c.SolverBoundS)})"));
        rows.Add(R("playback", "Playback speed asked for", p is not null ? SpeedAsked(p.Speed) : NO_RUN, p is not null && double.IsFinite(p.Speed) ? Format.FormatSpeedHint(p.Speed) : null, true));
        rows.Add(R("coupling", "Fire and air feedback", e.Models.Coupling <= 0 ? "Off" : $"On, strength {Fix(e.Models.Coupling, 2)}"));
        rows.Add(R("embers", "Embers", e.Models.EmbersOn ? "On" : "Off"));
        rows.Add(R("mountain", "Mountain phenomena", e.Models.MountainPhenomena ? "On" : "Off"));
        return G("choices", "Choices", [.. rows], $"{TierName(e.Tier)}; {(e.TierRequested == TierRequest.Auto ? "Auto" : "chosen by you")}");
    }

    private static string UpperAirWords(UpperAirSource s) => Wire<UpperAirSource>.Name(s) switch
    {
        "model" => "A weather model",
        "preset" => "A designed preset air mass",
        "synthetic" => "A standard profile (synthetic)",
        _ => "None",
    };

    private static StatGroup GridsGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        if (e is null) return G("grids", "Grids", [R("atmosphere", "Atmosphere grid", NoEngine(i))]);
        var a = e.Atmosphere;
        var f = e.Fire;
        var air3d = a.Kind == AtmosphereEngineKind.ThreeD;
        return G("grids", "Grids",
        [
            R("atmosphere", "Atmosphere grid", $"{a.Nx} x {a.Ny} x {a.Nz} cells ({(air3d ? "time-stepped 3-D air" : "the forecast wind fitted to the terrain, not stepped through time")})"),
            R("spacing", "Atmosphere spacing", Metres(a.DxM)),
            R("first-layer", "First layer thickness", Metres(a.DzFirstM)),
            R("top", "Model top above the lowest ground", Metres(a.TopM)),
            R("stretch", "Level stretch ratio", Fix(a.Stretch, 2)),
            R("spun-up", "3-D spin-up", air3d ? (a.SpunUp ? "Finished" : "Not finished") : "Not used in this tier", live: true),
            R("upper-air", "Upper air from", UpperAirWords(a.UpperAir)),
            R("view-decimated", "Air in the pictures", $"{(air3d ? "Wind, temperature and smoke" : "The fitted wind only (diagnosed)")}; {(a.ViewDecimated ? "halved for display" : "full grid")}"),
            R("fire-grid", "Fire grid", $"{f.Nx} x {f.Ny} cells, {Metres(f.CellM)} apart"),
            R("sub-step", "Fire sub-step now", f.CurrentSubStepS is { } sub ? Sec(sub) : "No front moving", live: true),
        ]);
    }

    private static StatGroup SpeedGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        var sp = e?.Perf?.Speed;
        var p = i.Playback;
        var pace = p?.Pace;
        var rows = new List<StatRow>();
        if (sp is not null)
        {
            rows.Add(R("s10", "Computing speed, last 10 s", SpeedX(sp.S10), "Simulated seconds per wall second while the worker computes", true));
            rows.Add(R("s60", "Computing speed, last 60 s", SpeedX(sp.S60), live: true));
            rows.Add(R("mean", "Computing speed, whole run on this tier", SpeedX(sp.Mean), live: true));
            rows.Add(R("best10", "Best 10 s window", SpeedX(sp.Best10), live: true));
            rows.Add(R("worst10", "Worst 10 s window", SpeedX(sp.Worst10), live: true));
        }
        else
        {
            rows.Add(R("s10", "Computing speed, recent", e is not null ? SpeedX(e.Run.SimSecondsPerWallSecond) : NoEngine(i), live: true));
            if (p is not null && Ok(p.WorkerSpeed) && p.WorkerSpeed > 0) rows.Add(R("worker", "Computing speed, average of recent chunks", SpeedX(p.WorkerSpeed), live: true));
        }

        rows.Add(R("wanted", "Playback speed asked for", p is not null ? SpeedAsked(p.Speed) : NO_RUN, p is not null && double.IsFinite(p.Speed) ? Format.FormatSpeedHint(p.Speed) : null, true));
        rows.Add(R("achieved", "Playback speed achieved, last 10 s", pace is not null ? (Ok(pace.Achieved) ? SpeedX(pace.Achieved) : "Not measured yet (needs 10 s of play)") : "Not judged now", live: true));
        rows.Add(R("waiting", "Share of the last 10 s playback waited for the simulation", pace is not null ? Pct(pace.WaitingShare) : "Not judged now", live: true));
        rows.Add(R("pace", "Pace signal", PacePhrase(pace), pace is not null ? null : "Paused, as fast as possible, jumping to a time, or the app is hidden", true));
        var now = sp is not null ? sp.S10 : e?.Run.SimSecondsPerWallSecond;
        return G("speed", "Speed", [.. rows], Ok(now) ? $"Computing about {SpeedX(now)}; {PacePhrase(pace).ToLowerInvariant()}" : e is not null ? "Computing speed not measured yet" : NoEngine(i));
    }

    private static StatGroup HistoryGroup(DebugStatsInput i)
    {
        var h = i.Engine?.Perf?.History;
        var have = h is not null && h.Any(Ok);
        var rows = new List<StatRow>
        {
            R("samples", "Computing speed, one sample per 30 s of computing, oldest first",
                have ? string.Join(' ', h!.Select(v => Ok(v) ? Fix(v!.Value, v >= 10 ? 0 : 1) : "-")) : i.Engine?.Perf is not null ? NOT_YET : Absent(i),
                have ? "× real time" : null, true),
        };
        if (have) rows.Add(new StatRow("chart", "Chart", "") { Spark = [.. h!], Live = true });
        return G("history", "Speed history", [.. rows], have ? $"{h!.Count(Ok)} samples" : i.Engine?.Perf is not null ? NOT_YET : NA);
    }

    private static StatGroup StepGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        if (e is null) return G("step", "Step", [R("outer", "Outer step now", NoEngine(i))]);
        var st = e.Perf?.Step;
        static string Trio(double? a, double? b, double? c) => Ok(a) && Ok(b) && Ok(c) ? $"{Sec(a)} (shortest {Sec(b)}, longest {Sec(c)})" : NOT_YET;
        var rows = new List<StatRow>
        {
            R("outer", "Outer step now", st is not null ? Trio(st.NowS, st.MinS, st.MaxS) : Sec(e.Atmosphere.CurrentStepS), live: true),
            R("mean-outer", "Outer step, mean", st is not null ? Sec(st.MeanS) : NOT_YET, live: true),
            R("steps", "Steps taken", N(e.Run.Steps), "All tiers, re-runs included", true),
            R("whole-mean", "Whole step, mean wall time", Ms(e.Run.MeanStepMs), live: true),
        };
        if (st is not null)
        {
            rows.Add(R("whole-median", "Whole step, median (last 128)", Ms(st.MedianMs), live: true));
            rows.Add(R("whole-p95", "Whole step, 95th percentile (last 128)", Ms(st.P95Ms), live: true));
            rows.Add(R("whole-max", "Whole step, longest (last 128)", Ms(st.MaxMs), live: true));
            rows.Add(R("over", "Steps over 100 ms and over 250 ms", $"{st.Over100} and {st.Over250}", live: true));
        }

        var air3d = e.Atmosphere.Kind == AtmosphereEngineKind.ThreeD;
        rows.Add(R("air-mean", "3-D air step, mean wall time", air3d ? Ms(AirStepMs(e)) : "Not used in this tier", air3d && e.Perf is not null ? "The air module alone, as in \"Where the time goes\"" : null, true));
        return G("step", "Step", [.. rows], $"Whole step {(st is not null && Ok(st.MedianMs) ? $"about {Ms(st.MedianMs)}" : Ms(e.Run.MeanStepMs))}");
    }

    private static StatGroup DutyGroup(DebugStatsInput i)
    {
        var d = i.Engine?.Perf?.Duty;
        if (d is null) return G("duty", "Worker duty", [R("s10", "Share of wall time computing", Absent(i))]);
        return G("duty", "Worker duty",
        [
            R("s10", "Share of wall time computing, last 10 s", Pct(d.S10), "Near 100 % means flat out; low means waiting to be watched", true),
            R("s60", "Share of wall time computing, last 60 s", Pct(d.S60), live: true),
        ], $"{Pct(d.S10)} busy over 10 s");
    }

    private static StatGroup TimeGroup(DebugStatsInput i)
    {
        var mods = i.Engine?.Perf?.Modules ?? [];
        static string Name(PerfModuleId id) => ModuleName(Wire<PerfModuleId>.Name(id));
        var rows = mods.Select(m => R(Wire<PerfModuleId>.Name(m.Id), Name(m.Id), Ok(m.Ms) ? $"{Ms(m.Ms)} per step, {Pct(m.Share)} of busy time" : NOT_YET, Ok(m.Share10) ? $"Last 10 s: {Pct(m.Share10)}" : null, true)).ToArray();
        var top = mods.Where(m => Ok(m.Share)).OrderByDescending(m => m.Share!.Value).FirstOrDefault();
        return G("time", "Where the time goes", rows.Length > 0 ? rows : [R("none", "Per-module time", Absent(i))],
            top is not null ? $"{Name(top.Id)} {Pct(top.Share)}" : i.Engine is not null ? NA : NoEngine(i));
    }

    private static StatGroup QualityGroup(DebugStatsInput i)
    {
        var q = i.Engine?.Perf?.Quality;
        if (q is null) return G("quality", "Step quality", [R("none", "Step quality", Absent(i))]);
        var lim = q.LimitedBy;
        static string Mps(double? v) => Ok(v) ? $"{Fix(v!.Value, 1)}{NB}m/s" : NOT_YET;
        var summary = "No air steps counted";
        if (lim is not null)
        {
            double[] shares = [lim.CflH, lim.CflV, lim.Cap, lim.User];
            var b = 0;
            for (var k = 0; k < shares.Length; k++)
                if (shares[k] > shares[b]) b = k;
            summary = $"Air steps limited by {new[] { "horizontal wind", "vertical wind", "the step cap", "your limit" }[b]} mostly";
        }

        return G("quality", "Step quality",
        [
            R("limited-by", "Air steps limited by", lim is not null ? $"horizontal wind {Pct(lim.CflH)}, vertical wind {Pct(lim.CflV)}, the {Sec(i.Engine!.Cadence.SolverBoundS)} cap {Pct(lim.Cap)}, your limit {Pct(lim.User)}" : "Not counted (no 3-D air steps yet, or the fast tier)", live: true),
            R("max-wind-h", "Strongest horizontal wind in the air steps", Mps(q.MaxWindH), live: true),
            R("max-wind-v", "Strongest vertical wind in the air steps", Mps(q.MaxWindV), live: true),
            R("projection", "Pressure corrections per air step", Num(q.ProjectionCorrections, 1), live: true),
            R("spin-up", "3-D spin-up wall time", Ok(q.SpinUpWallS) ? (q.SpinUpWallS > 0 ? Sec(q.SpinUpWallS) : "None (fast tier)") : NOT_YET),
            R("fire-sub", "Fire sub-steps per outer step", Num(q.FireSubSteps, 1), live: true),
            R("burning", "Burning cells", Ok(q.BurningCells) ? N(Round(q.BurningCells!.Value)) : NOT_YET, live: true),
        ], summary);
    }

    private static StatGroup EmbersGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        if (e is null) return G("embers", "Embers", [R("tracked", "Tracked embers", NoEngine(i))]);
        var t = e.Perf?.Embers;
        var tracked = e.Embers.On ? $"{e.Embers.Active} of {e.Embers.Max}" : "Switched off";
        return G("embers", "Embers",
        [
            R("tracked", "Tracked embers now", tracked, "Each tracked particle can stand for several real firebrands", true),
            R("spawned", "Embers released, whole run", t is not null ? N(t.Spawned) : "Not counted by this engine", live: true),
            R("landed", "Embers landed, whole run", t is not null ? N(t.Landed) : "Not counted by this engine", live: true),
        ], $"{tracked}{(e.Embers.On ? " tracked" : "")}");
    }

    private static StatGroup RerunsGroup(DebugStatsInput i)
    {
        var r = i.Engine?.Perf?.Reruns;
        if (r is null) return G("reruns", "Re-runs", [R("none", "Re-runs", Absent(i))]);
        return G("reruns", "Re-runs",
        [
            R("rewinds", "Rewinds (a change in the past)", N(r.Rewinds), live: true),
            R("recomputed", "Simulated time computed again", LongSpan(r.RecomputedS), live: true),
            R("tier-switches", "Tier switches", N(r.TierSwitches), live: true),
            R("restores", "Checkpoint restores", N(r.Restores), live: true),
        ], $"{r.Rewinds} rewinds, {r.TierSwitches} tier switches");
    }

    /// <summary>The recorder is on top of the history (its own budget), so it has its own row.</summary>
    private static StatRow SliceRecordingRow(SliceRecordingFacts f, QualityTier? tier)
    {
        var st = f.Status;
        const string label = "Air slice recording";
        if (st.State == "failed") return R("slice-recording", label, "Stopped", "The recorder met an error and stopped; the slice itself is not affected", true);
        if (st.State == "off") return R("slice-recording", label, "Off", st.OffFor == "preset" ? "A preset follows the wind and the fire, so it is not recorded" : st.OffFor == "chord" ? "The Layers line is not recorded" : null, true);
        var span = st.Count > 0 ? f.Span : null;
        if (st.State == "waiting" || string.IsNullOrEmpty(span)) return R("slice-recording", label, "Waiting for the simulation to run", live: true);
        var air = tier is { } t ? (t == QualityTier.Fast ? "diagnosed wind" : "3-D air") : null;
        var note = string.Join("; ", new[] { $"Recorded from {span}", air, $"{Bytes(st.Bytes / st.Count)} a slice" }.Where(x => !string.IsNullOrEmpty(x)));
        return R("slice-recording", label, $"{st.Count} {(st.Count == 1 ? "slice" : "slices")}, {Bytes(st.Bytes)} of {Bytes(st.BudgetBytes)}", note, true);
    }

    /// <summary>The wind arrows and flow lines: off, why nothing is drawn, or the level, what was built and what a rebuild cost.</summary>
    private static StatRow WindGlyphsRow(DebugStatsInput i)
    {
        const string id = "wind-glyphs";
        const string label = "Wind glyphs";
        var g = i.WindGlyphs;
        if (g is null) return R(id, label, i.Run is not null ? "Not available (this view draws no wind glyphs)" : NO_RUN);
        if (g.Idle == "off" || (!g.Glyphs && g.Idle is null && g.Level < 4))
            return R(id, label, "Off", g.Streaks ? $"Arrows and flow lines are off. The Wind streaks are on; the zoom is at level {g.Level}." : null, true);
        if (g.Idle == "eye-level") return R(id, label, "On, not drawn at eye level", live: true);
        if (g.Idle == "no-wind") return R(id, label, "On, waiting for the wind picture", live: true);
        if (g.Idle == "budget") return R(id, label, "On, not drawn: the view already uses all the triangles a frame may have", live: true);
        var cell = double.IsFinite(g.CellM) && double.IsFinite(g.CellPx) ? $"One model cell is {N(Round(g.CellM))}{NB}m, about {N(Round(g.CellPx))}{NB}px on screen" : null;
        if (g.Level == 0) return R(id, label, "Level 0, nothing drawn at this zoom", cell, true);
        var built = g.Rebuilds > 0 ? $"rebuild {Ms(g.LastMs)} (p95 slice {Ms(g.SliceP95Ms)}, max {Ms(g.SliceMaxMs)})" : "not built yet";
        var note = string.Join("; ", new[] { cell, g.Rebuilds > 0 ? $"{g.Rebuilds} {(g.Rebuilds == 1 ? "rebuild" : "rebuilds")} so far, the last in {g.SlicesLast} {(g.SlicesLast == 1 ? "slice" : "slices")}" : null }.Where(x => !string.IsNullOrEmpty(x)));
        if (g.Level == 4 && g.Detail != "off")
        {
            var feed = g.Glyphs ? (g.Streaks ? "Drawn for both switches." : "Drawn for the arrows and flow lines switch.") : g.Streaks ? "Drawn for the Wind streaks switch." : null;
            var detailNote = string.Join(' ', new[] { feed, note }.Where(x => !string.IsNullOrEmpty(x)));
            var state = g.Detail == "moving" ? "moving" : g.Detail == "still" ? "standing still" : "paused";
            return R(id, label, $"Level 4, detailed streaks {state}, {Format.FormatNumber(g.Count)} lines, {Format.FormatNumber(g.Segments)} segments, {built}", detailNote, true);
        }

        if (g.Level == 4 && !g.Glyphs) return R(id, label, "Level 4, detailed streaks not built yet", note, true);
        return R(id, label, $"Level {g.Level}, {Format.FormatNumber(g.Count)} glyphs, {Format.FormatNumber(g.Segments)} segments, {built}", note, true);
    }

    private static StatGroup MemoryGroup(DebugStatsInput i)
    {
        var e = i.Engine;
        var s = i.Store;
        var b = i.HistoryBudget;
        var h = i.Heap;
        var st = i.DeviceLater?.Storage;
        var top = e?.Memory is { } mem ? mem.Parts.OrderByDescending(p => p.Bytes).Take(3).ToArray() : [];
        var rows = new List<StatRow>
        {
            R("engine", "Engine memory (measured)", e?.Memory is { } m1 ? Bytes(m1.TotalBytes) : e is not null ? NOT_YET : NO_RUN,
                e?.Memory is { } m2 ? $"Measured at {Hms(m2.MeasuredAt)} of fire time; the largest parts: {string.Join(", ", top.Select(p => $"{p.Name} {Bytes(p.Bytes)}"))}" : null, true),
            R("checkpoints", "Checkpoints (rewind points)", e is not null ? $"{e.Run.Checkpoints} held, {Bytes(e.Run.CheckpointBytes)}" : NO_RUN, live: true),
            // The limits are the history budget's 48 and 160 MiB, said in the same (decimal) megabytes as the figure above them.
            R("history-budget", "History budget (the time scrubber)", b is not null ? Bytes(b.Bytes) : NOT_YET,
                b is not null ? $"6 % of the {(b.MemoryGb is { } gb ? $"{N(gb)} GB memory class" : "memory class (3 GB assumed: this phone does not report it)")}, between {Bytes(48 * MIB)} and {Bytes(160 * MIB)}; older pictures are thinned beyond it, the fire front of any time is still rebuilt exactly" : null),
        };
        if (s is not null)
        {
            var expected = s.Range is { } range && s.DisplayStepS > 0 ? Math.Floor((range.End - range.Start) / s.DisplayStepS) + 1 : 0;
            var gone = Math.Max(0, expected - s.Frames);
            rows.Add(R("history-held", "History held", $"{Bytes(s.Bytes)}{(s.MaxBytes > 0 ? $" of {Bytes(s.MaxBytes)}" : "")}", live: true));
            rows.Add(R("full-pictures", "Full pictures (keyframes)", N(s.Keyframes), $"About {Bytes(s.Keyframes > 0 ? s.KeyframeBytes / s.Keyframes : null)} each; the newest picture is {Bytes(s.NewestBytes)}", true));
            rows.Add(R("light-frames", "Light frames kept", N(s.Frames), live: true));
            rows.Add(R("thinned", "Frames thinned away", s.Frames > 0 ? (gone > 0 ? $"About {N(gone)}" : "None") : NOT_YET,
                gone > 0 ? $"Kept frames are now about {Sec(s.SpacingS)} apart (display step {Sec(s.DisplayStepS)})" : $"The display step is {Sec(s.DisplayStepS)}", true));
        }
        else rows.Add(R("history-held", "History held", NO_RUN));

        if (i.SliceRecording is { } rec) rows.Add(SliceRecordingRow(rec, e?.Tier));
        rows.Add(R("heap", "JavaScript heap, screen thread",
            h is not null ? $"{Bytes(h.UsedBytes)} used{(h.TotalBytes is { } total ? $" of {Bytes(total)}" : "")}{(h.LimitBytes is { } limit ? $", limit {Bytes(limit)}" : "")}" : NA_PHONE,
            "The simulation worker and the graphics memory are not in it", true));
        rows.Add(R("storage", "Storage used by the app", st is not null ? $"{Bytes(st.Usage)} of {Bytes(st.Quota)}" : i.DeviceLater is not null ? NA : READING, live: true));
        return G("memory", "Memory", [.. rows], e?.Memory is { } m3 ? $"Engine {Bytes(m3.TotalBytes)}{(s is not null ? $"; history {Bytes(s.Bytes)}" : "")}" : s is not null ? $"History {Bytes(s.Bytes)}" : NO_RUN);
    }

    private static StatGroup DisplayGroup(DebugStatsInput i)
    {
        var (f, lt, q, t) = (i.Frames, i.LongTasks, i.Quality, i.Terrain);
        var rows = new List<StatRow>();
        if (f is not null)
        {
            rows.Add(R("fps", "Frame rate, last 10 s", Ok(f.Fps10) ? FramesPerSecond(f.Fps10!.Value) : NOT_YET, "The scene stops drawing while a full-screen screen is open, so this is the last seconds before it opened", true));
            rows.Add(R("frame-mean", "Frame time, mean and 95th percentile", Ok(f.FrameMeanMs) && Ok(f.FrameP95Ms) ? $"{Ms(f.FrameMeanMs)} and {Ms(f.FrameP95Ms)}" : NOT_YET, live: true));
            rows.Add(R("slow-frames", "Frames slower than 30 per second, and over 100 ms", $"{f.Over33} and {f.Over100}", $"Of the last {f.Frames} frames", true));
        }
        else rows.Add(R("fps", "Frame rate, last 10 s", i.Run is not null ? "Not available (this view keeps no frame statistics)" : NO_RUN));

        rows.Add(R("long-tasks", "Long tasks, last 60 s", lt.Supported ? $"{lt.Count} ({Ms(lt.TotalMs)} in all, longest {Ms(lt.MaxMs)})" : NA_PHONE, live: true));
        if (f is not null)
        {
            rows.Add(R("draw-calls", "Draw calls and triangles", $"{N(f.DrawCalls)} and {N(f.Triangles)}", live: true));
            rows.Add(R("textures", "Textures held by the graphics card", N(f.Textures), live: true));
            rows.Add(R("pixel-ratio", "Pixel ratio used and its cap", $"{Fix(f.PixelRatio, 2)} and {Fix(f.PixelRatioCap, 2)}", $"The cap is the tier's or the screen's own ratio, whichever is lower. The adaptive resolution has lowered the ratio {f.DprDrops} {(f.DprDrops == 1 ? "time" : "times")}", true));
            rows.Add(R("canvas", "Drawing size", $"{N(f.CanvasW)} x {N(f.CanvasH)} pixels", live: true));
            rows.Add(R("last-draw", "Last frame drawn", Ok(f.LastDrawAgeS) ? $"{Fix(f.LastDrawAgeS!.Value, f.LastDrawAgeS < 10 ? 1 : 0)}{NB}s ago" : NOT_YET, live: true));
        }

        if (q is not null)
        {
            rows.Add(R("picture-quality", "Picture quality in use", $"{Cap(q.Tier)} ({PictureQualityWhy(q, i.QualityAsk)})"));
            rows.Add(R("picture-sets", "What that tier sets", $"terrain {N(q.TerrainSamples)} x {N(q.TerrainSamples)} samples, {N(q.TreeBudget)} trees, {N(Round(q.CanopyTriangles / 1000))}k canopy triangles, pixel ratio cap for this tier {Fix(q.PixelRatioCap, 2)}, {N(q.FlameSites)} flame sites, {N(q.SmokePuffs)} smoke puffs, tree sway {(q.TreeSwayDefault ? "on" : "off")} by default"));
        }
        else rows.Add(R("picture-quality", "Picture quality in use", i.Run is not null ? "Not available (this view does not report a picture tier)" : NO_RUN));

        const string cliffs = "Cliff drawing (once per scenario)";
        if (t is not null)
            rows.Add(R("cliffs", cliffs,
                $"{(Ok(t.SharpenedShare) ? $"{Pct(t.SharpenedShare)} of the 10 m cells moved" : "Share moved not measured")}; sharpening {Ms(t.SharpenMs)}, rock mask {Ms(t.MaskMs)}, mesh {Ms(t.MeshMs)}, lighting {Ms(t.GradientMs)}",
                $"{N(t.MeshVertices)} vertices, {N(t.MeshTriangles)} triangles; rock detail in the shader: {t.RockDetail}"));
        else if (i.TerrainKnown) rows.Add(R("cliffs", cliffs, "Nothing sharpened in this run (no 10 m terrain)"));
        else rows.Add(R("cliffs", cliffs, i.Run is not null ? NA : NO_RUN));
        rows.Add(WindGlyphsRow(i));
        var fps = f is not null && Ok(f.Fps10) ? FramesPerSecond(f.Fps10!.Value) : "frame rate not measured yet";
        return G("display", "Display (main thread)", [.. rows], q is not null ? $"{Cap(q.Tier)} picture; {fps}" : fps);
    }

    private static StatGroup HardwareGroup(DebugStatsInput i)
    {
        var d = i.Device;
        var l = i.DeviceLater;
        var id = DeviceInfo.PhoneIdentity(d, l);
        static string From(string w) => w == "hidden" ? "Hidden by the WebView" : w == "none" ? "Not reported" : $"From the {w}";
        var hints = l?.Hints;
        var model = id.Model is not null ? $"{(id.Maker is not null ? $"{id.Maker} " : "")}{id.Model}" : id.ModelFrom == "hidden" ? "Hidden by the WebView" : "Not reported";
        StatRow[] rows =
        [
            R("model", "Maker and model", model, id.Model is not null ? $"{From(id.ModelFrom)}{(id.Maker is not null ? "; the maker is guessed from the model name" : "")}" : id.ModelFrom == "hidden" ? "Its user agent is reduced (\"Android 10; K\")" : null),
            R("android", "Android version", id.AndroidVersion is not null ? $"{id.AndroidVersion}{(id.ApiLevel is { } api ? $" (API level {api})" : "")}" : id.AndroidFrom == "hidden" ? "Hidden by the WebView" : d.Platform == "web" ? "Not Android" : "Not reported", id.AndroidVersion is not null ? From(id.AndroidFrom) : null),
            R("cores", "CPU cores", Ok(d.Cores) ? N(d.Cores!.Value) : "Not reported"),
            R("arch", "Architecture and bitness", hints is not null && (hints.Architecture is not null || hints.Bitness is not null) ? $"{hints.Architecture ?? "not reported"}, {(hints.Bitness is not null ? $"{hints.Bitness}-bit" : "bitness not reported")}" : l is not null ? "Not reported (needs Client Hints)" : READING),
            R("memory-class", "Memory class", Ok(d.MemoryGb) ? $"About {N(d.MemoryGb!.Value)}{NB}GB" : "Not reported", "A coarse bucket the browser reports, not the real size"),
            R("screen", "Screen", d.ScreenCss is { } sc ? $"{N(sc.Width)} x {N(sc.Height)} CSS pixels{(Ok(d.PixelRatio) ? $", about {N(Round(sc.Width * d.PixelRatio!.Value))} x {N(Round(sc.Height * d.PixelRatio!.Value))} device pixels" : "")}" : "Not reported", live: true),
            R("window", "Window", d.WindowCss is { } w ? $"{N(w.Width)} x {N(w.Height)} CSS pixels" : "Not reported", live: true),
            R("pixel-ratio", "Pixel ratio", Ok(d.PixelRatio) ? Fix(d.PixelRatio!.Value, 2) : "Not reported"),
            R("refresh", "Refresh rate", l is not null ? (Ok(l.RefreshHz) ? $"About {N(l.RefreshHz!.Value)}{NB}Hz" : "Not measured (frames did not come in time)") : READING),
            R("touch", "Touch points", d.TouchPoints is { } touch ? N(touch) : "Not reported"),
            R("battery", "Battery", l is not null ? (l.Battery is { } bat ? $"{N(Round(bat.Level * 100))}{NB}%, {(bat.Charging ? "charging" : "not charging")}" : NA_PHONE) : READING, live: true),
        ];
        return G("hardware", "Phone: hardware", rows, $"{(id.Model is not null ? model : id.ModelFrom == "hidden" ? "Model hidden by the WebView" : "Model not reported")}; {PhoneClass(d)}");
    }

    private static StatGroup SoftwareGroup(DebugStatsInput i)
    {
        var d = i.Device;
        var l = i.DeviceLater;
        var id = DeviceInfo.PhoneIdentity(d, l);
        var browser = $"{(id.Webview ? "Android WebView" : "Chromium-based browser")} {id.Chromium ?? "(version not reported)"}";
        var rows = new List<StatRow>
        {
            R("webview", "WebView or browser", browser, d.Brands.Length > 0 ? $"Brands: {string.Join(", ", d.Brands)}" : d.HintsPresent ? null : "This browser sends no Client Hints"),
            R("user-agent", "User agent (as the WebView reports it)", d.UserAgent.Length > 0 ? d.UserAgent : "Not reported"),
        };
        if (l is null) rows.Add(R("graphics", "Graphics and features", READING));
        else
        {
            var g = l.Gl;
            static string On(bool? v) => v is null ? "not reported" : v.Value ? "yes" : "no";
            var compressed = g.Compressed ?? [];
            rows.Add(R("webgl2", "WebGL2", g.Ok ? "Yes" : "No: the 3-D view cannot run, the 2-D map is used", g.Ok ? null : "A WebGL2 context could not be made"));
            rows.Add(R("gpu", "GPU vendor and renderer", g.Ok ? $"{g.Vendor ?? "vendor hidden"}, {g.Renderer ?? "renderer hidden"}" : NA));
            rows.Add(R("max-texture", "Largest texture", g.Ok ? Num(g.MaxTextureSize) : NA));
            rows.Add(R("float-targets", "Float and half-float render targets", g.Ok ? $"{YesNo(g.FloatTargets)} and {YesNo(g.HalfFloatTargets)}" : NA, g.Ok ? $"Float textures can be filtered: {On(g.FloatLinear)}" : null));
            rows.Add(R("compressed", "Compressed textures", g.Ok ? (compressed.Length > 0 ? string.Join(", ", compressed) : "None") : NA));
            rows.Add(R("webgpu", "WebGPU", l.Gpu.Present ? (l.Gpu.Adapter is { } ad ? $"Yes, {ad.Vendor ?? "vendor hidden"} {ad.Architecture ?? ""}".Trim() : "Present, but it gave no adapter in time") : "No"));
            rows.Add(R("wasm", "WebAssembly and SIMD", $"{YesNo(l.Wasm)} and {YesNo(l.Simd)}"));
            rows.Add(R("shared", "Shared memory between threads", $"SharedArrayBuffer {On(l.SharedArrayBuffer)}; cross-origin isolated {On(l.CrossOriginIsolated)}"));
            rows.Add(R("workers", "Offscreen canvas and module workers", $"{YesNo(l.OffscreenCanvas)} and {YesNo(l.ModuleWorkers)}"));
        }

        static string Media(bool? v, string yes, string no) => v is null ? "not reported" : v.Value ? yes : no;
        rows.Add(R("preferences", "Reduced motion, contrast, colour scheme",
            $"{Media(d.ReducedMotion, "reduced motion asked for", "no motion preference")}; {Media(d.MoreContrast, "more contrast asked for", "no contrast preference")}; {Media(d.DarkScheme, "dark", "light")} scheme"));
        return G("software", "Phone: software and graphics", [.. rows], $"{browser}{(l is not null ? $"; {(l.Gl.Ok ? $"WebGL2, {l.Gl.Renderer ?? "GPU name hidden"}" : "no WebGL2")}" : "")}");
    }

    private static StatGroup CanDoGroup(DebugStatsInput i)
    {
        var (e, l, heap) = (i.Engine, i.DeviceLater, i.Heap);
        var real = e?.Perf?.Speed.Mean ?? e?.Run.SimSecondsPerWallSecond;
        var a = e?.AutoTune;
        var test = a is not null ? Ms(a.StepMs) : "";
        var speed = e is null
            ? i.MockEngine ? "The demo engine is running, so nothing was measured." : "No run has measured this phone yet. Start a run, or look here again during one."
            : e.Atmosphere.Kind == AtmosphereEngineKind.ThreeD
                ? $"On {(i.Desktop is { Restarted: false } ? "the desktop" : "this phone")} the 3-D air step takes about {Ms(AirStepMs(e))} on average{(a is not null && a.Chosen != QualityTier.Fast ? $" ({test} in the timing test)" : "")}, and the run computes at about {SpeedX(real)} real time."
                : $"The fast model has computed this run at about {SpeedX(real)} real time{(a is not null && a.Chosen == QualityTier.Fast ? $"; the 3-D air step took about {test} in the timing test" : "")}.";
        var mem = e?.Memory is { } m
            ? $"The engine holds {Bytes(m.TotalBytes)}; {(heap?.LimitBytes is { } limit ? $"the screen thread's JavaScript heap is {Bytes(heap.UsedBytes)} of a {Bytes(limit)} limit (the engine's own memory is not in that heap)." : "this phone does not report the screen thread's heap limit.")}"
            : "Memory has not been measured yet.";
        var gfx = l is null
            ? "The graphics probe is still running."
            : l.Gl.Ok
                ? $"WebGL2 on {l.Gl.Renderer ?? "a GPU whose name is hidden"}, float render targets {(l.Gl.FloatTargets ? "yes" : "no")}, WebGPU {(l.Gpu.Present ? "present" : "absent")}."
                : "WebGL2 is not available, so the 3-D view cannot run and the 2-D map is used.";
        var rows = new List<StatRow> { R("speed", "Speed", speed, live: true), R("memory", "Memory", mem, live: true), R("graphics", "Graphics", gfx) };
        // The speed test: a fourth row where the screen has the button. On a run that computes on the desktop this phone's test
        // says nothing about it.
        if (i.SpeedTest is { } test4)
            rows.Add(i.Desktop is { Restarted: false }
                ? R("speed-test-desktop", "Speed test", "Not used on a run that computes on the desktop. The speed above is what the desktop engine measured, step by step, while it computed this run.")
                : R("speed-test", "Speed test", SpeedTestModel.SpeedTestRowValue(test4, i.Clock.TzOffsetMin)));
        return G("canDo", "What this phone can do", [.. rows], "Three sentences from the measurements above");
    }

    private static string EventWords(EventKind k) => k switch
    {
        EventKind.Run => "start",
        EventKind.Tier => "tier",
        EventKind.Slow => "speed",
        EventKind.App => "app",
        EventKind.Rewind => "rewind",
        EventKind.Restore => "restore",
        EventKind.LongSteps => "long steps",
        _ => "history",
    };

    private static StatGroup EventsGroup(DebugStatsInput i)
    {
        var off = i.Clock.TzOffsetMin;
        var rows = i.Events.Reverse().Take(40)
            .Select((e, n) => R($"e{n}", $"{LocalStamp(e.WallMs, off, false)} ({(e.RunS is { } run ? $"run {Hms(run)}" : "no run clock")}, {EventWords(e.Kind)})", ScrubError(e.Text, i.Hide)))
            .ToList();
        rows.AddRange(i.Errors.TakeLast(5).Reverse().Select((t, n) => R($"x{n}", $"Uncaught error {n + 1}", ScrubError(t, i.Hide))));
        return G("events", "Recent events", rows.Count > 0 ? [.. rows] : [R("none", "Events", "Nothing yet")], $"{i.Events.Count} events, {i.Errors.Count} uncaught errors (newest first)");
    }

    // ───────────────────────────── the whole thing ─────────────────────────────

    public static DebugStatsPage BuildDebugStats(DebugStatsInput input)
    {
        // The demo engine has no engine numbers: every group sees "no engine" and says why.
        var mock = input.MockEngine || input.Engine?.Mock == true;
        var i = mock ? input with { MockEngine = true, Engine = null } : input;
        var p = i.Playback;
        var ended = i.Run is not null && p is not null && p.ViewTime >= i.Run.DurationS - 1;
        var status = mock ? "Demo engine" : i.Run is null ? "No run yet" : ended ? "Finished" : p is { Playing: true } ? "Live" : "Paused";
        var runText = i.Run is null ? "no run yet" : $"run {Hms(p?.ViewTime)}{(status == "Paused" ? " (paused)" : status == "Finished" ? " (finished)" : "")}";
        var header = new DebugStatsHeader(
            $"{LocalStamp(i.Clock.NowMs, i.Clock.TzOffsetMin)} ({OffsetName(i.Clock.TzOffsetMin)})",
            $"app {i.Build.Version} (build {i.Build.Id}, {i.Build.Mode})",
            runText,
            i.Run is not null ? $"seed {N(i.Run.Seed)}" : null,
            status,
            i.Run?.Detail?.Label);
        return new DebugStatsPage(TITLE, header,
        [
            SummaryGroup(i), RunGroup(i), ChoicesGroup(i), GridsGroup(i), SpeedGroup(i), HistoryGroup(i), StepGroup(i), DutyGroup(i), TimeGroup(i),
            QualityGroup(i), EmbersGroup(i), RerunsGroup(i), MemoryGroup(i), DisplayGroup(i), HardwareGroup(i), SoftwareGroup(i), CanDoGroup(i), EventsGroup(i),
        ]);
    }

    /// <summary>The plain-text export: title, one header line, every group, and an end marker. One row per line.</summary>
    public static string DebugStatsToText(DebugStatsPage s)
    {
        var h = s.Header;
        var head = new[] { "Copied " + h.CopiedAt, h.App, h.Run, h.Seed, h.Detail }.Where(x => !string.IsNullOrEmpty(x));
        var lines = new List<string> { $"FireSim: {s.Title}", string.Join(" | ", head) };
        foreach (var g in s.Groups)
        {
            lines.Add("");
            lines.Add($"== {g.Title} ==");
            foreach (var r in g.Rows)
            {
                if (r.Spark is not null && r.Value.Length == 0) continue; // the chart's numbers are the row above
                lines.Add($"  {r.Label}: {r.Value}{(r.Note is not null ? $" ({r.Note})" : "")}");
            }
        }

        lines.Add("");
        lines.Add(END_MARKER);
        return string.Join('\n', lines).Replace(NB, " ");
    }
}
