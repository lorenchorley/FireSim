// The Desktop detail setting as pure logic: what each level sets, the words that say what a result with it is, and the two
// memory rules (Setup, and "Continue on this device"). From src/ui/desktopDetail.ts.
//
// The levels: Standard changes nothing; Finer is 20 m fire cells (about 2.2 times the work of 30 m); Finest is 10 m (about 8.9
// times). Neither is called more accurate: every place a result is shown says DETAIL_LABEL. The level is chosen by the person,
// recorded with the run and never changes after the start.
using System.Globalization;
using System.Text.RegularExpressions;
using Fs.Scenario;

namespace Fs.App;

/// <summary>What is known of the device the screens run on; any of it can be missing.</summary>
public sealed record PageClass(bool? Mobile, double? MemoryGb);

/// <summary>The part of <c>navigator</c> the page class reads.</summary>
public sealed record NavigatorLike
{
    public string? UserAgent { get; init; }
    public int? MaxTouchPoints { get; init; }
    public double? DeviceMemory { get; init; }
    /// <summary><c>userAgentData.mobile</c>.</summary>
    public bool? MobileHint { get; init; }
}

/// <summary>What is said (a sentence, in the voice of the rest of the app).</summary>
public sealed record Refusal(string Sentence);

/// <summary>The restart's refusal: the short form for the error chip, the long one, and the one thing offered.</summary>
public sealed record DeviceRefusalWords(string Sentence, string Short, string Action);

public static partial class DesktopDetail
{
    public static readonly IReadOnlyList<DetailChoice> DETAIL_CHOICES = [DetailChoice.Standard, DetailChoice.Finer, DetailChoice.Finest];

    /// <summary>The owner's words. Every result made with a finer level says exactly this.</summary>
    public const string DETAIL_LABEL = "Finer grid, results differ, not validated";
    public const string DETAIL_ROW_LABEL = "Desktop detail";

    private const double MIB = 1024 * 1024;
    private const double GIB = 1024 * MIB;
    private const string NB = "\u00a0";

    private static string BytesText(double b) => Datasets.FormatBytes(b).Replace(" ", NB);
    private static string KmText(double extentM) => Inv($"{extentM / 1000}{NB}km");
    private static string CellText(double cellM) => Inv($"{cellM}{NB}m");
    private static string Inv(FormattableString s) => FormattableString.Invariant(s);
    private static string Thousands(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
    private static string Name(DesktopDetailLevel level) => level == DesktopDetailLevel.Finer ? "Finer" : "Finest";
    private static double CellOf(DesktopDetailLevel level) => ScenarioParams.DesktopDetailCellM(level);

    // ───────────────────────────── what a level sets ─────────────────────────────

    public static double LevelCellM(DesktopDetailLevel level) => CellOf(level);
    public static int LevelEmbers(DesktopDetailLevel level) => SimParams.DesktopDetailMaxEmbers(level);

    /// <summary>The fire cell (m) of a level; null for the standard detail (the builder's own rule applies).</summary>
    public static double? LevelCellM(DetailChoice c) => DesktopDetailChoice.Level(c) is { } l ? LevelCellM(l) : null;

    /// <summary>The ember cap of a level; null for the standard detail (the performance setting's cap applies).</summary>
    public static int? LevelEmbers(DetailChoice c) => DesktopDetailChoice.Level(c) is { } l ? LevelEmbers(l) : null;

    // ───────────────────────────── the words ─────────────────────────────

    /// <summary>The chip of the Setup row.</summary>
    public static string DetailChipLabel(DetailChoice c) =>
        DesktopDetailChoice.Level(c) is { } l ? $"{Name(l)} · {CellText(CellOf(l))}" : "Standard";

    /// <summary>What the level costs, said once, from one study on one computer.</summary>
    public static string DetailCost(DesktopDetailLevel level) => level == DesktopDetailLevel.Finer
        ? "About 2 times the work of the usual 30 m cells"
        : "About 9 times the work of the usual 30 m cells, and about 16 MB a picture over 6 km";

    /// <summary>The sentence under the chips for the chosen level.</summary>
    public static string DetailHint(DetailChoice c)
    {
        var hint = LevelHint(c);
        return DesktopDetailChoice.Level(c) is null ? hint : $"{hint} {HIGH_ALLOWED}";
    }

    public const string HIGH_ALLOWED = "The High 3-D air is allowed and stays your choice in Settings.";

    /// <summary>What a level is and what it costs.</summary>
    public static string LevelHint(DetailChoice c) =>
        DesktopDetailChoice.Level(c) is not { } l ? "The usual detail of the app: 30 m fire cells (20 m with Detailed, up to 6 km)."
        : Inv($"Fire cells of {CellOf(l)} m at any area, up to {Thousands(LevelEmbers(l))} embers. {DetailCost(l)} (one study, one computer).");

    /// <summary>Where the person is told what the setting is for: it is offered only with a desktop engine.</summary>
    public const string DETAIL_WHERE = "Only the desktop computer runs the finer grids; this device does not.";

    /// <summary>The label on a run, in the statistics and in the model card.</summary>
    public static string RunLabel(DesktopDetailLevel level) => $"{DETAIL_LABEL} · {CellText(CellOf(level))} cells";

    /// <summary>What the model card's "How sure are we?" says about a run with a finer level.</summary>
    public static string ModelCardWords(DesktopDetailLevel level, double cellM, int embersMax) =>
        Inv($"{DETAIL_LABEL}. This run uses the desktop's {(level == DesktopDetailLevel.Finer ? "finer" : "finest")} detail: fire cells of {cellM}{NB}m instead of 30{NB}m and up to {Thousands(embersMax)} embers. The spread formulas were set against 20 m and 30 m cells, so a finer grid is a different model setting, not a more accurate one: in one scenario (Katoomba, 4 hours) the burnt area was 2,483 ha at 30 m and 2,738 ha at 10 m, and 1,002 and 1,520 ha with embers off. Nothing says which is closer to a real fire. Compare runs made with the same detail.");

    /// <summary>The row of the statistics that says which detail a run has.</summary>
    public static (string Value, string Note) StatsWords(DesktopDetailLevel level, double cellM, int embersMax) =>
        (DETAIL_LABEL, Inv($"{Name(level)} level: fire cells of {cellM}{NB}m, up to {Thousands(embersMax)} embers. The standard detail is 30{NB}m cells."));

    // ───────────────────────────── memory on the device ─────────────────────────────

    [GeneratedRegex("Macintosh")]
    private static partial Regex Mac();

    [GeneratedRegex("Android|iPhone|iPad|iPod|Mobi", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MobileAgent();

    /// <summary>The page class from the browser's own words; one that says nothing about being mobile is judged by its user agent.</summary>
    public static PageClass PageClassOf(NavigatorLike? nav)
    {
        var ua = nav?.UserAgent ?? "";
        var hinted = nav?.MobileHint;
        // An iPad asks for the desktop site and says Macintosh, but it has a touch screen.
        var ipadAsMac = Mac().IsMatch(ua) && (nav?.MaxTouchPoints ?? 0) > 1;
        bool? mobile = hinted is bool h ? h || ipadAsMac : ua.Length > 0 ? MobileAgent().IsMatch(ua) || ipadAsMac : null;
        return new PageClass(mobile, nav?.DeviceMemory is double gb && gb > 0 ? gb : null);
    }

    /// <summary>Memory assumed of a device that does not say.</summary>
    public const double ASSUMED_MEMORY_GB = 3;

    /// <summary>The history budget of a desktop-class page for a finer level.</summary>
    public const double DESKTOP_HISTORY_BUDGET = 384 * MIB;

    /// <summary>A device the budget may grow on: not a phone or tablet, with the most memory a browser reports (8 GB).</summary>
    public static bool IsDesktopClass(PageClass p) => p.Mobile == false && (p.MemoryGb ?? 0) >= 8;

    /// <summary>The history budget of a run: <paramref name="base"/> except on a desktop-class device with a finer level.</summary>
    public static double HistoryBudgetFor(DesktopDetailLevel? level, double @base, PageClass page) =>
        level is not null && IsDesktopClass(page) ? Math.Max(@base, DESKTOP_HISTORY_BUDGET) : @base;

    /// <summary>Bytes of the newest picture of a run: the fire arrays and one full keyframe, the air view and the wind the fire feels.</summary>
    public static double PictureBytes(double extentM, double cellM, TierRequest tier = TierRequest.Auto)
    {
        var t = tier == TierRequest.Fast ? QualityTier.Fast : tier == TierRequest.High ? QualityTier.High : QualityTier.Standard;
        var n = Math.Floor(extentM / cellM + 0.5);
        var cells = n * n;
        var atm = MemoryModel.AtmosphereGrid(extentM, t);
        return 2048 + MemoryModel.SnapshotFireBytesPerCell * cells
            + MemoryModel.KeyframeBytesModel(t, cells, atm.Columns, atm.Nz, FireWind.FireWindBytesModel((int)n, (int)n, cellM));
    }

    /// <summary>A budget under this many pictures cannot be kept.</summary>
    public const int PICTURES_KEPT_MIN = 3;

    /// <summary>"This device cannot keep the pictures of that grid": null when the run fits its history budget, else the sentence.</summary>
    public static Refusal? SnapshotRefusal(DesktopDetailLevel level, double extentM, PageClass page, double baseBudget, TierRequest tier = TierRequest.Auto)
    {
        var cellM = CellOf(level);
        var budget = HistoryBudgetFor(level, baseBudget, page);
        var one = PictureBytes(extentM, cellM, tier);
        if (one * PICTURES_KEPT_MIN <= budget) return null;
        var room = Math.Floor(budget / one);
        var other = level == DesktopDetailLevel.Finest ? "the Finer level" : "the standard detail";
        return new Refusal($"This device cannot keep the pictures of {CellText(cellM)} cells over {KmText(extentM)}: each is about {BytesText(one)} and its history has room for {(room == 0 ? "less than one" : Inv($"about {room}"))} ({BytesText(budget)}). Choose a smaller area or {other}.");
    }

    /// <summary>A third of the device's memory is what an app and its engine can use before the system ends them.</summary>
    public const double DEVICE_SHARE = 1.0 / 3;

    /// <summary>What a running engine holds beyond the model card's typed arrays: about 300 MB.</summary>
    public const double RUNTIME_OVERHEAD_BYTES = 300e6;

    /// <summary>
    /// "Continue on this device" after a run with a finer level: can this device run that grid by itself? Null when it can, else
    /// the sentence and the offer. Never lowers the detail by itself.
    /// </summary>
    public static DeviceRefusalWords? DeviceRefusal(
        DesktopDetailLevel level, double extentM, double durationS, TierRequest tier, double maxEmbers, PageClass page, double baseBudget,
        double? snapshotIntervalS = null)
    {
        var cellM = CellOf(level);
        var n = Math.Floor(extentM / cellM + 0.5);
        var hiRes = Math.Floor(extentM / ScenarioParams.HiResCellM + 0.5);
        var need = RUNTIME_OVERHEAD_BYTES + MemoryModel.WorkingMemory(new MemoryModelInput
        {
            Tier = tier,
            FireNx = n,
            FireNy = n,
            ExtentM = extentM,
            FireCellM = cellM,
            MaxEmbers = maxEmbers,
            DurationS = durationS,
            SnapshotIntervalS = snapshotIntervalS is double s && s != 0 ? s : null,
            SnapshotBudgetBytes = HistoryBudgetFor(level, baseBudget, page),
            HiResNx = hiRes,
            HiResNy = hiRes,
        }).TotalBytes;
        var gb = page.MemoryGb ?? ASSUMED_MEMORY_GB;
        var can = gb * GIB * DEVICE_SHARE;
        if (need <= can) return null;
        var reports = page.MemoryGb is null ? Inv($"it reports no memory size, so {ASSUMED_MEMORY_GB} GB is assumed") : Inv($"it reports about {gb} GB");
        return new DeviceRefusalWords(
            $"This device cannot run the {CellText(cellM)} grid of this run by itself: it needs about {BytesText(need)} of memory, {reports}, and about a third of that is what an app can use. It would not be switched to a coarser grid for you.",
            // The error chip has two lines for its sentence: this is the short form, the long one goes in its tooltip and the model card.
            $"This device cannot run the {CellText(cellM)} grid of this run.",
            "Set up at the standard detail");
    }
}
