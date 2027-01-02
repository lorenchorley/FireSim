// The words and numbers of "How this simulation works", from src/ui/modelInfo.ts. Every number comes from the engine report,
// the scenario, the settings or the code's own parameter tables; the evidence words are those of the specification.
using System.Globalization;
using Fs.App.Contracts;
using Fs.Solver;
using Fs.Solver.Atmosphere;
using Fs.Solver.Embers;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using static Fs.App.Core.Units;

namespace Fs.App;

/// <summary>How far a row can be trusted (shown as a badge with its own icon, colour and word).</summary>
public enum CardEvidence { Measured, Modelled, Verified, Partly, Assumed, Synthetic, Display }

public sealed record EvidenceBadge(string Label, string Icon, string Tone, string Gloss);

/// <summary>One component of the simulation (section "At a glance").</summary>
public sealed record ModelRow(
    string Id, string Component, string Dimensions, string Resolution, string TimeStep, string Method, CardEvidence Evidence,
    string EvidenceNote, string SpecRef, bool Live);

public sealed record CardFact(string Id, string Key, string Value, string? Note = null, bool Live = false);

/// <summary>Kind: can, cannot, parameterised, issue or note.</summary>
public sealed record CardBullet(string Kind, string Text, string? Ref = null);

public sealed record LayerDimensionHelp(string Dimension, string Help);

/// <summary>One map layer. Kind: heat, scene or both. Unavailable: why it cannot be shown in this run now.</summary>
public sealed record ModelLayerLine(string Id, string Title, string Kind, string Dimension, string Resolution, string What, string? Unavailable = null);

public sealed record ModelLayerGroup(string Title, string Blurb, ModelLayerLine[] Layers);

/// <summary>The layer catalog of the map (src/render/layerCatalog.ts) as worded for one run.</summary>
public sealed record ModelLayerCatalog(LayerDimensionHelp[] Dimensions, ModelLayerGroup[] Groups);

/// <summary>What can be shown in this run now (layerCatalog.ts AvailabilityContext).</summary>
public sealed record ModelAvailability(
    bool HasFire, bool Has3dAtmosphere, bool HasAirWind, bool HasContext, bool HasGrass, bool HasCanopyData, bool HasImagery, bool HasHomes, bool HasRoads);

/// <summary>What the layer catalog is asked with.</summary>
public sealed record ModelLayerFacts
{
    public double? FireCellSize { get; init; }
    public double? AtmosphereCellSize { get; init; }
    public bool? Atmosphere3d { get; init; }
    public double? TerrainHiResCellSize { get; init; }
    public double? TerrainNativeCellSize { get; init; }
    public double? CanopyCellSize { get; init; }
    public double? ImageryCellSize { get; init; }
    public ModelAvailability? Available { get; init; }
}

public abstract record CardBlock;

public sealed record CardRows(ModelRow[] Rows) : CardBlock;

public sealed record CardFacts(CardFact[] Facts, string? Title = null) : CardBlock;

public sealed record CardBullets(string? Title, CardBullet[] Bullets) : CardBlock;

/// <summary>Tone: info or warn.</summary>
public sealed record CardText(string Text, string? Tone = null) : CardBlock;

public sealed record CardLayers(LayerDimensionHelp[] Dimensions, ModelLayerGroup[] Groups) : CardBlock;

public sealed record CardTerm(string Term, string Gloss);

public sealed record CardGlossary(CardTerm[] Terms) : CardBlock;

public sealed record CardLegendItem(CardEvidence Level, string Label, string Gloss);

public sealed record CardLegend(string Title, CardLegendItem[] Items) : CardBlock;

/// <summary>Action: open-datasets or open-debug-stats.</summary>
public sealed record CardAction(string Action, string Label) : CardBlock;

/// <summary>Id: glance, limits, sure, data, layers, engine or words. Live: holds values that change while the run goes on.</summary>
public sealed record ModelSection(string Id, string Title, string Summary, CardBlock[] Blocks, bool Live);

/// <summary>
/// Mode: live (the real engine reported), planned (a scenario, no report yet), preview (no scenario) or mock (the demo engine).
/// </summary>
public sealed record ModelCard(string Mode, string Title, string Headline, string Subtitle, ModelSection[] Sections);

/// <summary>What Setup would build, when there is no scenario: the request with the cell sizes the builder would choose.</summary>
public sealed record PlannedRun
{
    public required double ExtentM { get; init; }
    public required double FireCellM { get; init; }
    public double? HiResCellM { get; init; }
    public double DurationS { get; init; }
    public WeatherSourceKind? WeatherKind { get; init; }
    public TierRequest? Tier { get; init; }
    public int? MaxEmbers { get; init; }
    public double? SnapshotInterval { get; init; }
    public double? MaxStepS { get; init; }
    public DesktopDetailLevel? DesktopDetail { get; init; }

    /// <summary>The plan of the request Setup's form would build (modelInfo.ts <c>numbersOf</c>, the request branch).</summary>
    public static PlannedRun From(ScenarioRequest r)
    {
        var o = r.Options;
        return new PlannedRun
        {
            ExtentM = r.Extent,
            FireCellM = SetupModel.BuiltFireCell(r.Extent, o?.FireCellSize, o?.Tier ?? TierRequest.Auto, o?.DesktopDetail).CellM,
            // Demo sites carry the 10 m ground model; elsewhere it is made from whatever terrain is found.
            HiResCellM = r.DemoSiteId is null ? null : 10,
            DurationS = r.Duration,
            WeatherKind = r.Weather switch { Contracts.WeatherMode.Preset => WeatherSourceKind.Preset, Contracts.WeatherMode.Manual => WeatherSourceKind.Manual, _ => null },
            Tier = o?.Tier,
            MaxEmbers = o?.MaxEmbers,
            SnapshotInterval = o?.SnapshotInterval,
            MaxStepS = o?.MaxStepS,
            DesktopDetail = o?.DesktopDetail,
        };
    }
}

/// <summary><c>navigator.hardwareConcurrency</c> and <c>deviceMemory</c>; null where the device does not say.</summary>
public sealed record PhoneReport(int? Cores, double? MemoryGb);

public sealed record ModelCardInput
{
    public ScenarioData? Scenario { get; init; }
    /// <summary>The engine's report (the newest SimSnapshot.Engine); null before it reports.</summary>
    public EngineInfo? Engine { get; init; }
    public SimSnapshot? Snapshot { get; init; }
    public required Settings Settings { get; init; }
    public PlannedRun? Request { get; init; }
    public double? HistoryBudgetBytes { get; init; }
    /// <summary>The demo engine runs (engineSource 'mock').</summary>
    public bool MockEngine { get; init; }
    public PhoneReport? Phone { get; init; }
    public bool OnDesktop { get; init; }
    /// <summary>The layer catalog, asked from the map with <see cref="ModelInfo.LayerFacts"/>; null until it answered.</summary>
    public ModelLayerCatalog? Layers { get; init; }
}

public sealed record SpecIssue(int Item, string Key, string Plain, string Affects);

public sealed record SpecEvidenceCounts(string Chapters, int Verified, int Literature, int Derived, int Heuristic, int Unverified);

public static class ModelInfo
{
    public static readonly IReadOnlyDictionary<CardEvidence, EvidenceBadge> EVIDENCE = new OrderedDictionary<CardEvidence, EvidenceBadge>
    {
        [CardEvidence.Measured] = new("Measured data", "ruler", "ok", "Surveyed or measured (photogrammetric heights, satellite radar, your readings)."),
        [CardEvidence.Modelled] = new("Weather-model data", "cloud", "neutral", "Output of a weather model (a forecast or a reanalysis), not a measurement here."),
        [CardEvidence.Verified] = new("Verified method", "check-circle", "ok", "Checked against a published source or tested exactly."),
        [CardEvidence.Partly] = new("Partly verified", "help-circle", "neutral", "A published method, but some parts are FireSim choices or could not be checked."),
        [CardEvidence.Assumed] = new("FireSim assumption", "warning", "watch", "A rule of thumb or design choice of FireSim: treat the result as indicative."),
        [CardEvidence.Synthetic] = new("Made-up data", "tune", "watch", "Designed or estimated by the app (a preset day, a fallback), not measured."),
        [CardEvidence.Display] = new("Display only", "eye", "neutral", "Drawn for you to look at; it does not feed the simulation."),
    };

    /// <summary>
    /// Evidence tags in the model chapters of the specification (§4–§15 of docs/research/00-synthesis.md): bracketed [V] [K]
    /// [D] [H] tags and UNVERIFIED marks, counted by a test (which fails when the specification changes).
    /// </summary>
    public static readonly SpecEvidenceCounts SPEC_EVIDENCE = new("§4–§15", 39, 7, 4, 91, 13);

    /// <summary>Items of the specification's open-issue register (§16) that change numbers the app shows. Key = the item's bold title.</summary>
    public static readonly IReadOnlyList<SpecIssue> SPEC_OPEN_ISSUES =
    [
        new(1, "Vesta Mk2 coefficients", "The forest spread model’s coefficients come from one line of computer code; the primary papers were not read.", "forest spread rates, intensity and flame heights"),
        new(2, "Heath 2024 refit", "The source of the 2024 heath model has not been identified.", "spread in heath and shrubland"),
        new(3, "FBI grass breakpoints", "Two versions of the grass fire-danger thresholds exist.", "the fire danger rating over grass"),
        new(4, "FHS → load table", "The table that turns fuel hazard scores into fuel loads was not checked against the official guide.", "fuel loads and fire intensity"),
        new(5, "SVTM → fuel-class mapping", "Several vegetation-to-fuel rules are FireSim choices awaiting NSW RFS review; satellite tree heights read low in tall forest.", "fuel types and tree heights"),
        new(8, "Moisture anomaly model", "The sun, shade and gully adjustment of litter moisture is calibrated only roughly.", "litter moisture on sunny and shaded slopes"),
        new(10, "Schroeder P_ig", "The ignition-probability formula is from the United States, not fitted to eucalypt fuels.", "whether a landed ember starts a spot fire"),
        new(11, "Ember emission E0", "How many embers a fire makes has no Australian calibration.", "spot fire counts (compare them, do not read them as real numbers)"),
        new(12, "Mountain parameterisations", "The eruptive, lee-slope, junction and debris rules are FireSim heuristics.", "runs up gullies, sideways spread on lee slopes, junction zones"),
        new(13, "Pyrogenic potential constant k", "The strength of the fire’s own indraft in the fast mode is a design choice.", "the fire-made wind in the fast mode"),
        new(14, "Double counting", "Slope effects in the spread models and daytime upslope winds may be counted twice.", "uphill runs on sunny afternoons"),
        new(16, "Upper air for historical dates", "Past days have no upper-air data, so a standard profile is used.", "plume and pyroconvection cards for historic days"),
        new(20, "Performance", "Speed figures were measured on a computer, not yet on target phones.", "which atmosphere the Auto setting picks"),
    ];

    /// <summary>
    /// The README's validation summary ("Known limitations"), in plain words. Its third gap, the "expected failure", is the strict form
    /// of V21, so it is not counted twice here.
    /// </summary>
    public const string VALIDATION_SUMMARY =
        "The validation scenarios of the specification (§15: slope ratios, wind and slope together, ridge crests, night slowdown, " +
        "slope winds, spotting distances, lee-slope spread, gullies, wind changes, recent burns, junctions, plumes, determinism and " +
        "rewind) were run with this version of the app. One of them has a known gap: the 3-D wind on flat ground matches the forecast to " +
        "about 1 % on average but up to about 4 % in single cells (V21). The others passed. The speed targets (V20) were missed by the " +
        "earlier version for very large fires (about 3 000–5 000 ha), and this version has not been timed on them. " +
        "The scenarios hold the app to its own specification, not to real fires. " +
        "The larger faults are listed above, under “Not known, or known to be wrong”.";

    // ── small formatters (never print undefined or NaN) ──

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A number as a JavaScript template writes it.</summary>
    private static string J(double v) => Datasets.JsNumber(v);

    /// <summary>Thousands are grouped with a NARROW NO-BREAK space (U+202F): the thin space of FormatCount lets "3 000 m" break across two lines.</summary>
    private static string Count(double? n) => Datasets.FormatCount(n).Replace('\u2009', '\u202f');

    private static bool Ok(double? v) => v is { } x && double.IsFinite(x);

    /// <summary>A no-break space between a number and its unit, so "10 m" never breaks across two lines.</summary>
    private const string NB = "\u00a0";

    private static string M(double v) => $"{Count(FsConv.Round(v))}{NB}m";
    private static string Secs(double v) => v >= 10 || Math.Abs(v - FsConv.Round(v)) < 0.05 ? $"{Format.FormatNumber(v)}{NB}s" : $"{Format.FormatNumber(v, 1)}{NB}s";
    private static string Grid2(double nx, double ny) => $"{Count(nx)}{NB}× {Count(ny)}";
    private static string Pct(double f) => $"{J(FsConv.Round(f * 100))}{NB}%";
    private static string Kmh(double ms) => $"{Format.FormatNumber(ms * 3.6, 1)}{NB}km/h";
    private static string Km(double mm) => $"{Format.FormatNumber(mm / 1000, mm % 1000 == 0 ? 0 : 1)}{NB}km";

    /// <summary>A size with a no-break space before the unit.</summary>
    private static string Bytes(double b) => Datasets.FormatBytes(b).Replace(" ", NB);

    /// <summary>Who computes the run: "the desktop" when a desktop does, else "this phone".</summary>
    private static string EngineWhere(ModelCardInput input) => input.OnDesktop ? "the desktop" : $"this {ThisDevice.Noun}";

    /// <summary>The only 3-D air step measured on a phone so far (ms): quoted in the Auto wording.</summary>
    private const double FIRST_PHONE_STEP_MS = 41;

    private static string TierName(QualityTier t) => t == QualityTier.Fast ? "Fast (surface wind)" : t == QualityTier.High ? "High (finer 3-D air)" : "Standard (3-D air)";

    private static string ClassWords(EmberClass c) => c switch
    {
        EmberClass.Flake => "stringybark flakes",
        EmberClass.Ribbon => "ribbon bark",
        EmberClass.Leaf => "leaves",
        EmberClass.Twig => "twigs",
        _ => "heavy pieces",
    };

    private static string FamilyWords(FuelFamily f) => Wire<FuelFamily>.Name(f) switch
    {
        "vesta2" => "forest",
        "grass" => "grass",
        "heath" => "heath and shrubland",
        "pine" => "pine plantations",
        var other => other,
    };

    // ── the numbers: from the engine, else planned from the scenario or the request ──

    private sealed record AtmNumbers(int Nx, int Ny, int Nz, double DxM, double DzFirstM, double TopM, bool TopIsMinimum);

    /// <summary>Tier: in use (engine) or requested (planned; may be Auto).</summary>
    private sealed record Numbers(
        double ExtentM, int FireNx, int FireNy, double CellM, double? HiResM, TierRequest Tier, AtmNumbers Atm, AtmNumbers AtmFast,
        int EmbersMax, double DisplayStepS, double SolverMaxStepS, double? DurationS, double? Seed);

    private static TierRequest Requested(QualityTier t) => t == QualityTier.Fast ? TierRequest.Fast : t == QualityTier.High ? TierRequest.High : TierRequest.Standard;

    private static QualityTier Grid3(TierRequest t) => t == TierRequest.High ? QualityTier.High : t == TierRequest.Fast ? QualityTier.Fast : QualityTier.Standard;

    private static AtmNumbers PlannedAtm(double extentM, QualityTier tier)
    {
        var t = AtmosTiers.Of(tier);
        var dx = Math.Min(AtmosParams.MaxCellSize, Math.Max(AtmosParams.MinCellSize, extentM / t.NTier));
        var n = Cells(extentM, dx); // core/grid.ts makeGridSpec
        return new AtmNumbers(n, n, t.Levels, dx, t.Dz1, AtmosParams.AtmosTop, true);
    }

    private static int Cells(double extentM, double cellM) => FsConv.ToInt32(Math.Max(2, FsConv.Round(extentM / cellM)));

    private static Numbers? NumbersOf(ModelCardInput input, EngineInfo? e)
    {
        var sc = input.Scenario;
        var st = input.Settings;
        if (e is not null && e.Mock != true && sc is not null)
        {
            var a = e.Atmosphere;
            var atm = new AtmNumbers(a.Nx, a.Ny, a.Nz, a.DxM, a.DzFirstM, a.TopM, false);
            return new Numbers(
                sc.Extent, e.Fire.Nx, e.Fire.Ny, e.Fire.CellM, sc.TerrainHiRes?.Grid.CellSize, Requested(e.Tier), atm,
                a.Kind == AtmosphereEngineKind.Diagnostic ? atm : PlannedAtm(sc.Extent, QualityTier.Fast),
                e.Embers.Max, e.Cadence.DisplayStepS, e.Cadence.SolverMaxStepS, sc.Duration, e.Run.Seed);
        }

        if (sc is not null)
        {
            var g = sc.Terrain.Grid;
            var tier = sc.Options.Tier ?? TierRequest.Auto;
            var grid3 = Grid3(tier);
            return new Numbers(
                sc.Extent, g.Nx, g.Ny, g.CellSize, sc.TerrainHiRes?.Grid.CellSize, tier,
                PlannedAtm(sc.Extent, grid3), PlannedAtm(sc.Extent, QualityTier.Fast),
                sc.Options.MaxEmbers, sc.Options.SnapshotInterval > 0 ? sc.Options.SnapshotInterval : st.TimeStep,
                sc.Options.MaxStepS ?? st.SolverStep, sc.Duration, sc.Options.Seed);
        }

        var r = input.Request;
        if (r is null) return null;
        {
            var tier = r.Tier ?? TierRequest.Auto;
            var grid3 = Grid3(tier);
            var n = Cells(r.ExtentM, r.FireCellM);
            return new Numbers(
                r.ExtentM, n, n, r.FireCellM, r.HiResCellM, tier, PlannedAtm(r.ExtentM, grid3), PlannedAtm(r.ExtentM, QualityTier.Fast),
                r.MaxEmbers ?? SimParams.MaxEmbersByTier(grid3), r.SnapshotInterval ?? st.TimeStep, r.MaxStepS ?? st.SolverStep, r.DurationS, null);
        }
    }

    /// <summary>
    /// The words of a finer Desktop detail (desktopDetail.ts <c>modelCardWords</c>). The desktop lane owns that file: call its
    /// port instead of this once it is merged.
    /// </summary>
    private static string DetailWords(DesktopDetailLevel level, double cellM, int embersMax) =>
        $"Finer grid, results differ, not validated. This run uses the desktop's {Wire<DesktopDetailLevel>.Name(level)} detail: fire cells of {J(cellM)}{NB}m instead of 30{NB}m and up to {embersMax.ToString("N0", Inv)} embers. The spread formulas were set against 20 m and 30 m cells, so a finer grid is a different model setting, not a more accurate one: in one scenario (Katoomba, 4 hours) the burnt area was 2,483 ha at 30 m and 2,738 ha at 10 m, and 1,002 and 1,520 ha with embers off. Nothing says which is closer to a real fire. Compare runs made with the same detail.";

    /// <summary>A run with a finer Desktop detail (0.9.0, D35): the owner's words first in "How sure are we?", in the warning style.</summary>
    private static CardBlock[] DetailBlock(ModelCardInput input)
    {
        var o = input.Scenario?.Options;
        var level = o is not null ? o.DesktopDetail : input.Request?.DesktopDetail;
        if (level is not { } l) return [];
        var cellM = input.Scenario is { } sc ? sc.Terrain.Grid.CellSize : input.Request!.FireCellM;
        var embers = (o is not null ? o.MaxEmbers : input.Request?.MaxEmbers) ?? SimParams.DesktopDetailMaxEmbers(l);
        return [new CardText(DetailWords(l, cellM, embers), "warn")];
    }

    private static DatasetRecord? Record(ScenarioData? sc, string id) => sc?.Datasets?.FirstOrDefault(d => d.Id == id);

    /// <summary>Median stamp spacing of a weather series (s).</summary>
    private static double StampSpacing(WeatherSeries w)
    {
        var h = w.Hours;
        var d = new List<double>();
        for (var i = 1; i < h.Length; i++)
        {
            var s = (h[i].Time - h[i - 1].Time) / 1000;
            if (s > 0) d.Add(s);
        }

        if (d.Count == 0) return 3600;
        d.Sort();
        return d[d.Count / 2];
    }

    // ── section 1: at a glance ──

    /// <summary>true = 3-D, false = the fast mode, null = Auto (not decided).</summary>
    private static bool? AtmosphereIs3d(Numbers n, EngineInfo? e)
    {
        if (e is not null && e.Mock != true) return e.Atmosphere.Kind == AtmosphereEngineKind.ThreeD;
        return n.Tier == TierRequest.Auto ? null : n.Tier != TierRequest.Fast;
    }

    private static string DescribeAtm(AtmNumbers a) =>
        $"{Grid2(a.Nx, a.Ny)} columns {M(a.DxM)} apart, {a.Nz} levels from {M(a.DzFirstM)} thick at the ground " +
        $"up to {(a.TopIsMinimum ? "at least " : "")}{M(a.TopM)} above the lowest ground";

    private static bool SyntheticSource(string source) => source.Contains("synthetic", StringComparison.OrdinalIgnoreCase);

    private static ModelRow[] GlanceRows(ModelCardInput input, Numbers n, EngineInfo? e)
    {
        var sc = input.Scenario;
        var live = e is not null && e.Mock != true;
        var cell = n.CellM;
        var cellTxt = M(cell);
        double? dt = live ? e!.Atmosphere.CurrentStepS : null;
        var is3d = AtmosphereIs3d(n, e);
        var rows = new List<ModelRow>();
        // Who computes the run and times its own steps: the planning text follows the engine (0.9.0).
        var where = EngineWhere(input);

        // Terrain
        var terr = Record(sc, "terrain");
        // The finer grid of the 3-D view is made from the source heights: when those are coarser it only interpolates them.
        var srcM = terr is not null && terr.Origin != DatasetOrigin.Synthetic ? terr.Native?.ResolutionM : null;
        var hiRes = n.HiResM is { } h && h != 0 ? h : (double?)null;
        var interpolated = hiRes is { } hr && srcM is { } src && src != 0 && src > hr * 1.5;
        var hiResText = hiRes is { } g
            ? interpolated
                ? $"; a {M(g)} grid for the 3-D view and the air, smoothly interpolated from {M(srcM!.Value)} heights (smoother, not more detailed)"
                : $"; the {M(g)} ground model for the 3-D view and the air"
            : "";
        var synthetic = terr?.Origin == DatasetOrigin.Synthetic || (sc is not null && SyntheticSource(sc.Terrain.Source));
        rows.Add(new ModelRow(
            "terrain",
            "Terrain (the ground)",
            "2.5-D: one height for each point, a surface with no overhangs or caves",
            $"{cellTxt} cells for the fire ({Grid2(n.FireNx, n.FireNy)}){hiResText}",
            "Fixed for the run",
            "Slope, aspect (the way a slope faces), ridges, gullies and the sun and shade on every slope are worked out from the heights.",
            synthetic ? CardEvidence.Synthetic : CardEvidence.Measured,
            sc is not null
                ? $"{sc.Terrain.Source}{(synthetic ? " (no real terrain was available: made-up ground)" : "")}"
                : "Surveyed heights: the NSW 5 m elevation model (derived from stereo imagery) for demo sites, SRTM satellite radar heights (about 30 m) elsewhere",
            "§0.2, §11.6",
            false));

        // Fuel
        var veg = Record(sc, "vegetation-svtm");
        var inferred = veg is not null && (veg.Status is DatasetStatus.Fallback or DatasetStatus.Unavailable || veg.Origin == DatasetOrigin.Synthetic);
        rows.Add(new ModelRow(
            "fuel",
            "Fuel (what can burn)",
            "A stack of layers in each cell (litter, near-surface, shrubs, bark, tree canopy): a column per cell, not a 3-D block model",
            $"{cellTxt} cells, each with a hazard score, a load and a height per layer",
            "Fixed, except for your fuel edits and the fire burning it",
            "The vegetation map class of each cell becomes a fuel type; fuel builds back up with the years since the last recorded fire (Olson curves). Tree heights and cover come from the canopy-height map.",
            inferred ? CardEvidence.Synthetic : CardEvidence.Partly,
            $"{(inferred ? "No vegetation map here: fuel types were inferred from the terrain and canopy. " : "")}Map-to-fuel rules and load tables are FireSim choices awaiting NSW RFS review (spec §16 items 4–6)",
            "§4",
            false));

        // Weather forcing
        var w = sc?.Weather;
        var levels = w is not null ? w.Hours.Aggregate(0, (m, x) => Math.Max(m, x.PressureLevels?.Length ?? 0)) : 0;
        var upper = w?.UpperAirSource ?? (levels > 0 ? UpperAirSource.Model : null);
        var upperTxt =
            upper == UpperAirSource.Model ? $"{levels} upper-air levels from a weather model"
            : upper == UpperAirSource.Preset ? $"{levels} upper-air levels of the designed air mass"
            : "no upper-air data: a standard profile is made up";
        var stamp = w is not null ? StampSpacing(w) : 3600;
        var wRec = Record(sc, "weather");
        var asked = input.Request?.WeatherKind;
        var wEvidence = wRec is not null && (wRec.Origin == DatasetOrigin.Synthetic || wRec.Status == DatasetStatus.Fallback)
            ? CardEvidence.Synthetic
            : w is null
                ? asked == WeatherSourceKind.Preset ? CardEvidence.Synthetic : asked == WeatherSourceKind.Manual ? CardEvidence.Assumed : CardEvidence.Modelled
                : w.Kind == WeatherSourceKind.Preset ? CardEvidence.Synthetic
                : w.Kind == WeatherSourceKind.BeltKit ? CardEvidence.Measured
                : w.Kind == WeatherSourceKind.Manual ? CardEvidence.Assumed
                : CardEvidence.Modelled;
        rows.Add(new ModelRow(
            "weather",
            "Weather (what drives it)",
            "One point, not a weather map: a time series at one grid point plus a profile of the air above, applied to the whole area",
            w is not null ? $"{Count(w.Hours.Length)} records, about every {Format.FormatStepLabel(stamp)}; {upperTxt}" : "Hourly records of the chosen weather (planned)",
            $"Linear in time between records{(w is not null ? $" (every {Format.FormatStepLabel(stamp)})" : "")}",
            $"{(w is not null ? $"{w.Source}. " : "")}The terrain then bends the wind (see Atmosphere); temperature and humidity are adjusted for height.",
            wEvidence,
            wEvidence == CardEvidence.Synthetic
                ? w?.Kind == WeatherSourceKind.Preset || asked == WeatherSourceKind.Preset
                    ? "A designed training day (preset), not a real forecast"
                    : $"Made-up weather: {wRec?.FallbackReason ?? "no weather data could be obtained"}"
                : wEvidence == CardEvidence.Measured ? "Your belt weather kit readings"
                : wEvidence == CardEvidence.Assumed ? "Values you typed in"
                : "A weather model’s forecast or reconstruction for the grid point, not a measurement on this hill",
            "§8.2, §11.1–11.3",
            false));

        // Litter moisture
        var moistS = live ? e!.Cadence.MoistureUpdateS : SimParams.SolarIntervalS;
        rows.Add(new ModelRow(
            "moisture",
            "Litter moisture (dead fine fuel)",
            "2-D: one value for each cell",
            $"{cellTxt} cells",
            $"Updated every {Format.FormatStepLabel(moistS)} of fire time, with the time lag of drying and wetting",
            "From temperature, humidity, wind, rain and dew, adjusted for sun and shade on each slope, the canopy, and cold air pooling in gullies at night.",
            CardEvidence.Partly,
            "AFDRS moisture equations (verified); the sun, shade and gully adjustment is calibrated only roughly (spec §16 item 8)",
            "§5",
            false));

        // Fire spread
        var bound = live ? e!.Cadence.SolverBoundS : n.Tier == TierRequest.Fast ? EngineInfoText.FastTierStepS : SimParams.DtMaxS;
        double? sub = live ? e!.Fire.CurrentSubStepS : null;
        var models = live && e!.Models.Spread.Length > 0
            ? string.Join(", ", e.Models.Spread.Select(s => $"{s.Model} ({FamilyWords(s.Family)}, {Pct(s.Share)} of the burnable cells)"))
            : null;
        var outer = Ok(dt) ? Secs(dt!.Value) : "outer";
        rows.Add(new ModelRow(
            "fire",
            "Fire spread",
            "2-D: a front line moving over the ground surface (a level set)",
            $"{cellTxt} cells ({Grid2(n.FireNx, n.FireNy)} = {Count((double)n.FireNx * n.FireNy)} cells)",
            live
                ? Ok(sub)
                    ? Ok(dt) && sub >= dt - 1e-6
                        ? $"One sub-step per {Secs(dt!.Value)} step now (the fire is slow enough); sub-steps get shorter when it runs faster (the CFL limit)"
                        : $"Sub-steps of {Secs(sub!.Value)} now, inside each {outer} step (shorter when the fire is faster: the CFL limit)"
                    : $"No front is moving yet; sub-steps get shorter as the fire gets faster (the CFL limit), inside each {outer} step"
                : $"Sub-steps as short as the fire speed needs (the CFL limit), inside outer steps of up to {Secs(bound)}",
            $"Empirical spread rates, fitted to experimental and real Australian fires: {models ?? "Vesta Mk2 for forest, CSIRO grassland, AFDRS heath and a pine model, for whichever fuels the map holds"}. " +
            "Slope and wind speed up the head; the flanks and back follow an ellipse. Flames and the burning itself are not simulated (no 3-D combustion).",
            CardEvidence.Partly,
            "Level-set numerics as in WRF-Fire (verified); the Vesta Mk2 coefficients come from one line of computer code (unverified, spec §16 item 1)",
            "§6, §7.1–7.5",
            live));

        // Atmosphere
        if (is3d == true)
        {
            var a = n.Atm;
            var floor = live ? e!.Cadence.SolverFloorS : AtmosParams.DtMin;
            rows.Add(new ModelRow(
                "atmosphere",
                "Atmosphere (the air)",
                "3-D: the air flow is simulated through time on a terrain-following grid",
                DescribeAtm(a),
                Ok(dt)
                    ? $"{Secs(dt!.Value)} now (between {Secs(floor)} and {Secs(bound)}: shorter in strong wind, for stability)"
                    : $"Between {Secs(floor)} and {Secs(bound)}, shorter in strong wind (for stability)",
                "Simplified equations of dry air flow (Boussinesq): the wind is bent by the terrain, sunny slopes draw air up by day, cold air drains down at night, and the fire’s heat drives an indraft and a plume. The flow is gently steered towards the forecast (nudging) so it does not drift away from it.",
                CardEvidence.Partly,
                "Solver numerics follow WRF and WindNinja (verified); the steering strength and edge tapers are FireSim choices (spec §8.4)",
                "§8.1–8.6",
                live));
        }
        else if (is3d == false)
        {
            var a = n.AtmFast;
            rows.Add(new ModelRow(
                "atmosphere",
                "Atmosphere (the air)",
                "Fast mode: the forecast wind fitted to the terrain, with no air flow simulated through time; the fire feels a 2-D surface wind built from it",
                $"The forecast wind fitted to the terrain on {Grid2(a.Nx, a.Ny)} columns {M(a.DxM)} apart ({a.Nz} levels); the fire uses its surface wind",
                $"Fitted again for each weather record (every {Format.FormatStepLabel(live ? e!.Cadence.WeatherStampS : stamp)}; every {Format.FormatStepLabel(AtmosParams.SubStampS)} when the wind turns more than {J(AtmosParams.SubStampDirDeg)}° between records) " +
                $"and blended in between{(Ok(dt) ? $"; outer steps of {Secs(dt!.Value)}" : "")}",
                "A mass-consistent adjustment (as in WindNinja): the forecast wind is bent around hills and through gaps so that no air piles up. Slope winds, calm valleys at night and the fire’s own indraft are added as estimates on the fire grid. There is no plume in the air, and cold air in the valleys at night is an estimate, not a simulated flow.",
                CardEvidence.Partly,
                "The mass-consistent method follows WindNinja (verified); the fire indraft strength is a design choice (spec §16 item 13)",
                "§8.3, §8.9",
                live));
        }
        else
        {
            var a = n.Atm;
            var f = n.AtmFast;
            var timing = input.OnDesktop
                ? "The desktop does that timing itself, on its own processor: the one phone measured so far says nothing about it, and the speed it measures is shown under Speed and memory once the run reports."
                : $"On the one phone measured so far the 3-D step took about {J(FIRST_PHONE_STEP_MS)} ms, so Auto chooses the 3-D air; how other phones do is not yet measured (spec §16 item 20).";
            rows.Add(new ModelRow(
                "atmosphere",
                "Atmosphere (the air)",
                $"Auto: decided when the run starts, from a short timing test on {where}. 3-D air flow unless it would take far too long, else the fast mode (the forecast wind fitted to the terrain)",
                $"3-D: {DescribeAtm(a)}. Fast mode: the forecast wind fitted to the terrain on {Grid2(f.Nx, f.Ny)} columns",
                $"3-D: {Secs(AtmosParams.DtMin)} to {Secs(SimParams.DtMaxS)}; fast mode: {Secs(EngineInfoText.FastTierStepS)}",
                $"At the start the engine times {SimParams.AutoTuneSteps} steps of the 3-D air and keeps it unless the whole run is predicted to take longer than the time limit (about {Format.FormatNumber(SimParams.AutoTuneBudgetS)} s for {Format.FormatDuration(SimParams.AutoTuneBudgetRefS)} of fire). {timing} The 3-D air can fall behind when you play faster than {where} computes; the timeline says so.",
                CardEvidence.Partly,
                "See the two modes: 3-D (spec §8.4) or fitted surface wind (spec §8.9); the speed rule is spec §12.6",
                "§8, §12.6",
                false));
        }

        // Coupling
        var coupling = live ? e!.Models.Coupling : 1;
        var fastNow = is3d == false;
        rows.Add(new ModelRow(
            "coupling",
            "Fire and air feedback (coupling)",
            coupling <= 0
                ? "Off: one-way, the fire does not change the wind"
                : fastNow ? "2-D estimate: the fire’s own indraft on the ground (no plume in the air)"
                : is3d == true ? "Two-way: the fire’s heat warms the 3-D air, and the air’s answer changes the wind at the fire"
                : "Two-way in 3-D; a 2-D indraft estimate in the fast mode",
            fastNow ? $"Solved on the fire grid coarsened ×2 ({M(2 * cell)} cells)" : $"Heat added to the {M(n.Atm.DxM)} air columns; the wind is read back for each {cellTxt} fire cell",
            fastNow ? $"The indraft is solved again every {Format.FormatStepLabel(SimParams.FastWindIntervalS)}" : "Every step, one step behind (at most 12 s): the heat of the previous step",
            $"Coupling strength {Format.FormatNumber(coupling, 2)} (0 = no feedback, 1 = full). The empirical spread rates already include a fire’s usual indraft, so " +
            (fastNow
                ? "the part that would hold the front back is removed along the front; the rest mostly pulls fires together at junctions."
                : "the part that opposes the head is removed there; on the flanks and behind the fire the simulated indraft acts in full."),
            CardEvidence.Assumed,
            "How the resolved and the empirical indraft are combined is a FireSim rule (spec §8.8, decisions D30–D32; §16 item 13)",
            "§8.7–8.8",
            live));

        // Embers
        var emb = live ? e!.Embers : null;
        var classes = emb is not null && emb.Classes.Length > 0 ? emb.Classes : [.. EmberConstants.EmberClasses];
        var subMin = emb?.SubStepMinS ?? EmberParams.Default.Transport.DtMin;
        var subMax = emb?.SubStepMaxS ?? EmberParams.Default.Transport.DtMax;
        var embersOn = emb?.On ?? true;
        rows.Add(new ModelRow(
            "embers",
            "Embers (spotting)",
            "3-D: individual particles carried through the air (Lagrangian)",
            embersOn
                ? $"{(emb is not null ? $"{Count(emb.Active)} of " : "Up to ")}{Count(n.EmbersMax)} tracked particles (each can stand for several real firebrands), of {classes.Length} kinds: {string.Join(", ", classes.Select(ClassWords))}"
                : "Switched off (What if)",
            embersOn
                ? $"Moved every outer step{(emb is not null && Ok(emb.StepS) ? $" ({Secs(emb.StepS!.Value)})" : "")} with the wind of that step, in sub-steps of {Secs(subMin)} to {Secs(subMax)}"
                : "Not running",
            $"Released from the burning front by bark and fuel type, lofted to a {(SimParams.EmberLoft == EmberLoftMode.Briggs ? "plume-height estimate (Briggs)" : "plume")}, carried by the modelled wind with random turbulence, burning out in flight; a landing starts a spot fire with a probability that depends on the fuel and its moisture.",
            CardEvidence.Partly,
            "Flight and burn-out relations are verified (spec §9.6); how many embers a fire makes is not calibrated for Australia, so spot counts are relative (spec §16 item 11)",
            "§9",
            live));

        // Smoke
        rows.Add(is3d == true
            ? new ModelRow(
                "smoke",
                "Smoke and plume",
                "3-D: a smoke field in the air",
                $"The {M(n.Atm.DxM)} air grid",
                "Every air step",
                $"A passive smoke tracer, released in proportion to the fire’s heat, carried by the 3-D wind and fading with a decay time of about {Format.FormatDuration(AtmosParams.SmokeTauS)}. It does not dim the sun or change the fire.",
                CardEvidence.Assumed,
                "For the picture and the cards; smoke shading of the sun is not modelled (spec §8.7, §16 item 25)",
                "§8.7",
                false)
            : new ModelRow(
                "smoke",
                "Smoke and plume",
                is3d == false ? "Drawn only: a column above the most intense part of the fire" : "A 3-D field in 3-D mode; only a drawn column in the fast mode",
                is3d == false ? "One drawn column" : $"The {M(n.Atm.DxM)} air grid (3-D) or one drawn column (fast)",
                "With each picture",
                "In the fast mode there is no smoke field: the picture rises from the hottest part of the fire and bends with the wind.",
                CardEvidence.Display,
                "Drawn from the fire and the wind; nothing is simulated in the air",
                "§8.9",
                false));

        // Mountain effects
        var mountains = live ? e!.Models.MountainPhenomena : sc?.Options.MountainPhenomena ?? true;
        rows.Add(new ModelRow(
            "mountain",
            "Mountain effects",
            "2-D rules on the fire grid",
            $"{cellTxt} cells{(hiRes is { } hg ? $", with gullies and ridges found on the {M(hg)} ground model" : "")}",
            $"Every fire step; lee and ridge masks every {Format.FormatStepLabel(SimParams.MinuteS)} or when the wind turns {J(SimParams.SectorDeg)}°",
            mountains
                ? "Parameterised, not resolved: eruptive runs up steep gullies and chimneys, sideways spread on lee slopes (VLS), junction zones and rolling debris are rules that speed up the front where the terrain fits the pattern."
                : "Switched off (What if): only slope, wind and fuel shape the front.",
            CardEvidence.Assumed,
            "All are FireSim heuristics built from the research reviews (spec §16 item 12)",
            "§7.6–7.11",
            live));

        // Display
        rows.Add(new ModelRow(
            "display",
            "3-D view (display)",
            "3-D rendering of the results",
            $"Ground drawn from the {(hiRes is { } dg ? M(dg) : cellTxt)} model (fewer points on slower phones); trees drawn one by one near the camera",
            $"A new picture every {Format.FormatStepLabel(n.DisplayStepS)} of fire time; the view blends between pictures",
            "Trees are decorative: they are placed from the canopy cover and height of each cell and are not simulated one by one. Roads, fire trails, homes and place names are map data drawn in 3-D; the fire model does not use them.",
            CardEvidence.Display,
            "Nothing drawn here feeds back into the simulation",
            "ARCHITECTURE: render/",
            false));

        // Time
        var speed = input.Settings.DefaultSpeed > 0 ? input.Settings.DefaultSpeed : double.PositiveInfinity;
        var checkS = live ? e!.Cadence.CheckpointS : SimParams.CheckpointIntervalS;
        var ring = live ? e!.Cadence.CheckpointRing : SimParams.CheckpointRing;
        var solverTxt = n.SolverMaxStepS > 0 ? $"limited to {Secs(n.SolverMaxStepS)} (your setting)" : $"automatic (up to {Secs(bound)})";
        rows.Add(new ModelRow(
            "time",
            "Time",
            "A simulated clock, independent of the playback speed",
            $"A picture every {Format.FormatStepLabel(n.DisplayStepS)} (display step)",
            $"Solver step {(Ok(dt) ? $"{Secs(dt!.Value)} now, " : "")}{solverTxt}",
            $"Playback {Format.FormatPlaybackSpeed(speed)}: {Format.FormatSpeedHint(speed).ToLowerInvariant()}. Checkpoints every {Format.FormatStepLabel(checkS)} ({ring} kept, plus the start) let a change re-run from the last one; " +
            $"the same choices give exactly the same result{(n.Seed is { } seed ? $" (seed {J(seed)})" : "")}.",
            CardEvidence.Verified,
            "Bitwise-identical re-runs are tested (spec §12.5, validation V18)",
            "§12.2–12.6",
            live));
        return [.. rows];
    }

    // ── section 2: what it can and cannot resolve ──

    private static (CardBullet[] Can, CardBullet[] Cannot, CardBullet[] Param) LimitBullets(ModelCardInput input, Numbers n, EngineInfo? e)
    {
        var live = e is not null && e.Mock != true;
        var is3d = AtmosphereIs3d(n, e);
        var dx = is3d == false ? n.AtmFast.DxM : n.Atm.DxM;
        var smallest = 2 * dx;
        var cell = n.CellM;
        var extent = Km(n.ExtentM);
        var cap = live ? e!.Fire.MaxSpreadRate : SpreadParams.Default.LevelSet.RosMaxMs;
        var forestCap = live ? e!.Fire.ForestHeadCapMs : FireModelParams.ForestCapMh / 3600;
        var left = input.Snapshot?.Stats.EmbersLeftDomain;
        var w = input.Scenario?.Weather;
        CardBullet[] can =
        [
            new("can", $"Slopes, aspects and gullies of about {M(cell)} and larger shape the fire’s spread (the fire grid).", "§7"),
            new("can",
                is3d == false
                    ? $"Hills and valleys wider than about {M(smallest)} (twice the {M(dx)} wind grid) bend the fitted wind."
                    : $"Hills, valleys and ridges wider than about {M(smallest)} (twice the {M(dx)} air grid) shape the 3-D wind.",
                "§8.1"),
            new("can", $"Weather changes that are in the {(w is not null ? "weather series" : "chosen weather")}, at their times (a wind change turns the flank into the head).", "§11"),
            new("can", $"Spot fires anywhere inside the {extent} square.", "§9.5"),
        ];
        var cannot = new List<CardBullet>
        {
            new("cannot",
                $"A single gully, spur or saddle narrower than about {M(smallest)} is smoothed out of the {(is3d == false ? "fitted wind" : "air flow")}, and slopes are smoothed to at most {J(AtmosParams.MaxSmoothedSlopeDeg)}° for the air (the fire still sees the {M(cell)} slopes).",
                "§8.1"),
            new("cannot",
                $"Anything smaller than one {M(cell)} fire cell — a narrow track, a creek, a rock ledge, a single tree — is averaged into its cell. A narrow break only stops the fire where the map or your fuel brush makes the cell non-fuel.",
                "§0.2"),
            new("cannot", "Flames, fire whirls and the burning itself: the fire is a moving line with a spread rate, not a 3-D simulation of combustion.", "§6–7"),
            new("cannot", "Radiant heat on trees, people or houses: the dead man zone overlay is a rule of thumb, not a heat calculation.", "§10.5"),
            new("cannot", "Smoke chemistry, visibility, or the smoke you would breathe.", "§8.7"),
            new("cannot", $"Spot fires beyond the edge of the {extent} square: embers that leave it are only counted{(left is { } l ? $" ({Count(l)} so far)" : "")}.", "§9.5"),
            new("cannot",
                "Weather that is not in the series: a thunderstorm, a sea breeze or a change arriving at another time. The series is one point, so a change reaches the whole square at once instead of sweeping across it.",
                "§11.1"),
            new("cannot",
                "Real observations during the run (no data assimilation): the model does not learn from satellite hot spots, line scans or radio reports. Only your marks and edits change it.",
                "§12"),
            new("cannot", "Firefighting: containment lines, water and aircraft are not modelled (you can mark back burns and fuel edits).", "§11.5"),
            new("cannot", $"Spread faster than {Kmh(cap)} anywhere (a numerical limit), or forest head fires faster than {Kmh(forestCap)} (a model limit).", "§7.2, D4"),
        };
        if (is3d == false) cannot.Add(new("cannot", "In the fast mode: the plume, moving cold-air pools, air temperature and smoke need the 3-D atmosphere. The air slice still works there, on the diagnosed wind (terrain effects only).", "§8.9"));
        var param = new List<CardBullet>
        {
            new("parameterised", "Eruptive fire in steep gullies and chimneys, sideways spread on lee slopes (VLS), junction zones and rolling debris (the mountain effects).", "§7.6–7.11"),
            new("parameterised", $"Slope winds too small for the {M(dx)} grid: a sub-grid estimate is added to the wind at the fire.", "§8.6"),
            new("parameterised", "The wind under the trees: a wind reduction factor for each cell.", "§4.7"),
            new("parameterised", "Crown fire: a phase of the forest spread model, not trees catching one by one.", "§6.2"),
            new("parameterised", "Gusts that scatter embers: random turbulence from standard boundary-layer rules.", "§9.3"),
        };
        if (SimParams.EmberLoft == EmberLoftMode.Briggs) param.Add(new("parameterised", "How high embers are lifted: a plume-rise estimate (Briggs), not the modelled updraft.", "§9.3"));
        if (is3d != false) param.Add(new("parameterised", "Drag of the forest on the air: a roughness worked out from tree height and cover.", "§8.1"));
        if (is3d != true) param.Add(new("parameterised", "The fire’s own indraft in the fast mode: a 2-D estimate on the ground instead of a simulated plume.", "§8.8"));
        return (can, [.. cannot], [.. param]);
    }

    // ── section 4: data in this run (short; the Data sets screen has the detail) ──

    private static CardBlock[] DataFacts(ModelCardInput input, EngineInfo? e)
    {
        var sc = input.Scenario;
        var action = new CardAction("open-datasets", "Open the data sets");
        if (sc is null) return [new CardText($"Opened before a run: the Data sets screen lists what your Setup choice will download or read, and what is stored on this {ThisDevice.Noun}."), action];
        var s = sc.DatasetSummary;
        if (s is null) return [new CardText("This scenario carries no data inventory (it was built by the demo builder or an older version)."), action];
        var t = s.Totals;
        int By(DatasetStatus k) => t.ByStatus.GetValueOrDefault(k);
        var parts = string.Join(", ", new[]
        {
            $"{By(DatasetStatus.Used)} used",
            By(DatasetStatus.Partial) != 0 ? $"{By(DatasetStatus.Partial)} partly" : "",
            By(DatasetStatus.Fallback) != 0 ? $"{By(DatasetStatus.Fallback)} substitutes" : "",
            By(DatasetStatus.Unavailable) != 0 ? $"{By(DatasetStatus.Unavailable)} not available" : "",
            By(DatasetStatus.Skipped) != 0 ? $"{By(DatasetStatus.Skipped)} not needed" : "",
            By(DatasetStatus.User) != 0 ? $"{By(DatasetStatus.User)} yours" : "",
        }.Where(x => x.Length > 0));
        var unmeasured = (t.NetworkUnmeasuredBytes ?? 0) > 0;
        var facts = new List<CardFact>
        {
            new("data-count", "Data sets", $"{Count(t.Count)} ({parts})"),
            new("data-network", "Downloaded",
                t.NetworkBytes > 0 ? $"{(unmeasured ? "up to " : "")}{Bytes(t.NetworkBytes)}" : $"Nothing (all from the app or this {ThisDevice.Noun})",
                unmeasured ? $"The {ThisDevice.Noun} does not report the compressed size of some answers, so this is an upper bound." : null),
            new("data-local", $"Read from the app or this {ThisDevice.Noun}", Bytes(Math.Max(0, t.TransferredBytes - t.NetworkBytes))),
            new("data-memory", "Held in memory (the data sets)", Bytes(t.MemoryBytes)),
            new("data-fallbacks", "Not real data, or only partly",
                s.Fallbacks.Length > 0 ? string.Join(", ", s.Fallbacks.Select(f => f.Title)) : "None: every data set is real and complete"),
        };
        if (s.WorkingMemory is { } wm) facts.Add(new("data-working", "Working memory of this run (estimated)", Bytes(wm.TotalBytes), "Screen, engine and graphics together, worked out from the grid sizes"));
        if (e is not null && e.Mock != true && e.Memory is { } mem) facts.Add(new("data-engine-memory", "Engine memory (measured)", Bytes(mem.TotalBytes), $"Measured at {Format.FormatDuration(mem.MeasuredAt)} of fire time", true));
        return [new CardFacts([.. facts]), action];
    }

    // ── section 5: layers ──

    /// <summary>
    /// What the map's layer catalog must be asked with for this card (modelInfo.ts <c>layerScenario</c> and
    /// <c>availabilityOf</c>).
    /// </summary>
    public static ModelLayerFacts LayerFacts(ModelCardInput input)
    {
        var e = EngineOf(input);
        var n = NumbersOf(input, e);
        var sc = input.Scenario;
        double? atmosphereCell = null;
        bool? atmosphere3d = null;
        if (e is not null && e.Mock != true)
        {
            atmosphereCell = FsConv.Round(e.Atmosphere.DxM);
            atmosphere3d = e.Atmosphere.Kind == AtmosphereEngineKind.ThreeD;
        }
        else if (n is not null)
        {
            atmosphereCell = FsConv.Round((n.Tier == TierRequest.Fast ? n.AtmFast : n.Atm).DxM);
            if (n.Tier == TierRequest.Fast) atmosphere3d = false;
            else if (n.Tier != TierRequest.Auto) atmosphere3d = true;
        }

        var terrain = Record(sc, "terrain");
        var native = terrain is not null && terrain.Origin != DatasetOrigin.Synthetic ? terrain.Native?.ResolutionM : null;
        var canopy = Record(sc, "canopy-height");
        var canopyCell = canopy is not null && canopy.Origin != DatasetOrigin.None
            ? canopy.Stats.FirstOrDefault(x => x.Label == Datasets.CanopyNativeCellLabel)?.Raw
            : null;
        var imagery = Record(sc, "imagery")?.Model?.ResolutionM;
        return new ModelLayerFacts
        {
            FireCellSize = n?.CellM,
            AtmosphereCellSize = atmosphereCell,
            Atmosphere3d = atmosphere3d,
            TerrainHiResCellSize = n?.HiResM is { } h && h != 0 ? h : null,
            TerrainNativeCellSize = native is { } r && double.IsFinite(r) && r > 0 ? r : null,
            CanopyCellSize = canopyCell is { } c && double.IsFinite(c) && c > 0 ? c : null,
            ImageryCellSize = imagery is { } i && i != 0 ? i : null,
            Available = AvailabilityOf(input, e),
        };
    }

    private static readonly FuelType[] Grassy = [FuelType.Grassland, FuelType.GrassyWoodland, FuelType.AlpineHeathGrass, FuelType.DryForestGrassy];

    /// <summary>What can be shown in this run now; null without a scenario.</summary>
    private static ModelAvailability? AvailabilityOf(ModelCardInput input, EngineInfo? e)
    {
        var sc = input.Scenario;
        if (sc is null) return null;
        var img = Record(sc, "imagery");
        var ctx = sc.Context;
        var atm = input.Snapshot?.Atmosphere;
        var has3d = e is not null ? e.Mock != true && e.Atmosphere.Kind == AtmosphereEngineKind.ThreeD : atm is not null && AirView.AirKind(atm) == AirKind.Prognostic;
        var grass = false;
        foreach (var t in sc.Fuel.Type)
            if (Array.IndexOf(Grassy, (FuelType)t) >= 0)
            {
                grass = true;
                break;
            }

        return new ModelAvailability(
            (input.Snapshot?.Stats.BurntAreaHa ?? 0) > 0,
            has3d,
            has3d || (atm is not null && AirView.HasAirWind(atm)),
            ctx is not null,
            grass,
            sc.Fuel.Sources.Any(s => s.Contains("canopy height", StringComparison.OrdinalIgnoreCase)),
            img is not null && img.Status is DatasetStatus.Used or DatasetStatus.Partial,
            ctx is not null && ctx.Homes.Length > 0,
            ctx is not null && ctx.Roads.Length + ctx.FireTrails.Length > 0);
    }

    // ── section 6: the engine right now ──

    /// <summary>Settings → Performance labels (screens/settings.ts).</summary>
    private static string PerformanceLabel(PerformanceMode p) => p == PerformanceMode.Battery ? "Saver" : p == PerformanceMode.Quality ? "Detail" : "Balanced";

    private static string TierWords(EngineInfo e, Settings settings) => e.TierCause switch
    {
        TierCause.Requested => e.Tier == QualityTier.Fast
            ? $"Asked for at the start ({(settings.Performance == PerformanceMode.Battery ? "performance: Saver" : "the Fast detail option in Setup")})."
            : $"Asked for at the start (performance: {PerformanceLabel(settings.Performance)}).",
        TierCause.Changed => $"{e.TierReason} Changes come from Settings → Performance or the Layers panel’s “Use the 3-D atmosphere”.",
        _ => e.TierReason,
    };

    /// <summary>The row that opens the full screen: every statistics group, the phone's hardware and software, and a Copy button.</summary>
    private static readonly CardAction OpenDebugStats = new("open-debug-stats", "Open Simulation debug statistics");

    private static CardBlock[] EngineFacts(ModelCardInput input, EngineInfo? e)
    {
        if (input.MockEngine || e?.Mock == true)
        {
            return
            [
                new CardText(
                    "The demo engine is running: a stand-in used when the simulation cannot load (or with ?mock=1). It draws a plausible fire with a simple travel-time search on the terrain grid. None of the physics described on this page is being computed, so there are no live engine values.",
                    "warn"),
                OpenDebugStats,
            ];
        }

        if (e is null)
        {
            return
            [
                new CardText(input.Scenario is not null
                    ? "The engine has not reported yet (it does with its first picture). The numbers on this page are planned from the scenario."
                    : "Opened before a run: there is no engine yet. The numbers on this page are planned from your Setup choice; open this page again during a run for live values."),
                OpenDebugStats,
            ];
        }

        var a = e.Atmosphere;
        var phone = input.Phone;
        var asked = Format.FormatPlaybackSpeed(input.Settings.DefaultSpeed > 0 ? input.Settings.DefaultSpeed : double.PositiveInfinity);
        static string Ms(double v) => Format.FormatNumber(v, v < 10 ? 1 : 0);
        CardFact[] facts =
        [
            new("eng-tier", "Atmosphere tier", TierName(e.Tier), TierWords(e, input.Settings), true),
            new("eng-speed", $"Computing speed on {EngineWhere(input)}",
                Ok(e.Run.SimSecondsPerWallSecond) ? $"{Count(FsConv.Round(e.Run.SimSecondsPerWallSecond!.Value))} s of fire per second" : "Not measured yet",
                Ok(e.Run.MeanStepMs)
                    ? $"One step takes {Ms(e.Run.MeanStepMs!.Value)} ms{(Ok(a.MeanStepMs) ? $", of which the air {Ms(a.MeanStepMs!.Value)} ms" : "")} (average for this tier); you asked for {asked}"
                    : null,
                true),
            new("eng-memory", "Engine memory (measured)", e.Memory is not null ? Bytes(e.Memory.TotalBytes) : "Not measured yet",
                e.Memory is not null ? $"Measured at {Format.FormatDuration(e.Memory.MeasuredAt)} of fire time" : null, true),
            new("eng-phone", $"This {ThisDevice.Noun}",
                phone is not null
                    ? $"{(phone.Cores is { } c ? $"{c} cores" : "cores not reported")}, {(Ok(phone.MemoryGb) ? $"about {J(phone.MemoryGb!.Value)}{NB}GB memory class" : "memory class not reported")}"
                    : "Not reported",
                Ok(input.HistoryBudgetBytes)
                    ? $"Time-scrubber history: up to {Bytes(input.HistoryBudgetBytes!.Value)} on this {ThisDevice.Noun}; older pictures are thinned beyond that; an Air slices recording adds up to {Bytes(SliceRecording.SliceRecorderBudgetBytes(input.HistoryBudgetBytes.Value))} on top of it"
                    : null),
        ];
        return [new CardFacts(facts), OpenDebugStats];
    }

    // ── section 7: words used ──

    public static readonly IReadOnlyList<CardTerm> GLOSSARY =
    [
        new("2-D, 2.5-D, 3-D", "2-D: a map (one value per place). 2.5-D: a surface with one height per place, like the ground. 3-D: a volume with height as well, like the air."),
        new("Grid, cell", "The area is cut into squares (cells); the model keeps one value of each quantity per cell."),
        new("Resolved", "Worked out by the model from its equations on its grid."),
        new("Parameterised", "Too small or too complex to simulate, so a rule or formula stands in for it."),
        new("Empirical model", "Formulas fitted to measurements of real and experimental fires, not derived from physics."),
        new("Level set", "A way to move a front line across a grid smoothly, cell by cell."),
        new("Head, flank, back", "The fastest part of the fire front, its sides, and the part that backs into the wind or downhill."),
        new("Time step, sub-step", "How far the clock jumps between two calculations; a sub-step is a smaller jump inside one step."),
        new("CFL limit", "A step must be short enough that nothing moves more than about one cell in it; faster fire or wind means shorter steps."),
        new("Tier", $"How much of the air is simulated: Fast (the forecast wind fitted to the terrain), Standard (3-D air) or High (finer 3-D air). Auto: decided when the run starts, from a short timing test on the device that computes the run (this {ThisDevice.Noun}, or the desktop)."),
        new("Mass-consistent wind", "A wind adjusted so that no air piles up or disappears: it flows around hills and through gaps."),
        new("Boussinesq flow", "A standard simplification of the equations of moving air, good for winds near the ground."),
        new("Terrain-following grid", "Air levels that follow the shape of the ground near the surface and flatten out higher up."),
        new("Nudging", "Gently pulling the simulated wind back towards the forecast so the two do not drift apart."),
        new("Spin-up", "A short warm-up of the air before the start, so it has settled over the terrain."),
        new("Coupling", "The fire changing the wind (its heat draws air in and lifts a plume) and the wind changing the fire."),
        new("Indraft, plume", "Air drawn in towards a fire at the ground, and the column of hot air and smoke rising above it."),
        new("Lagrangian particles", "Things tracked one by one as they move (here the embers), rather than as amounts in grid cells."),
        new("Litter moisture", "Water in the dead leaves, bark and twigs on the ground (dead fine fuel), in % of their dry weight."),
        new("Upper air", "Temperature, humidity and wind at heights above the ground; they decide how high a plume can rise."),
        new("Checkpoint", "A saved copy of the whole simulation at one moment, so it can re-run from there."),
        new("Seed, deterministic", "The seed fixes the random numbers, so the same choices always give exactly the same result."),
        new("Data assimilation", "Feeding real observations into a running model to correct it. FireSim does not do this."),
        new("Evidence tags", "The specification marks each formula: [V] verified, [K] standard literature value, [D] derived, [H] FireSim heuristic, UNVERIFIED could not be confirmed."),
    ];

    // ── headline and the whole card ──

    private static string HeadlineOf(string mode, Numbers? n, EngineInfo? e, ModelCardInput input)
    {
        if (mode == "mock") return "Demo engine: the fire on screen is drawn by a simple stand-in, not simulated.";
        if (n is null) return "Choose a place and the weather in Setup to see how this simulation will work.";
        var lead = mode == "live" ? "" : "Planned: ";
        var fire = $"{lead}{(lead.Length > 0 ? "fire" : "Fire")} spreads in 2-D on a {M(n.CellM)} grid";
        var is3d = AtmosphereIs3d(n, e);
        var columns = $"{Grid2(n.Atm.Nx, n.Atm.Ny)}{NB}× {n.Atm.Nz} cells, {M(n.Atm.DxM)} apart";
        if (is3d == true) return $"{fire}; the air above it is simulated in 3-D ({columns}).";
        if (is3d == false) return $"{fire}; the wind is the forecast fitted to the terrain, with no air flow simulated through time (fast mode).";
        return $"{fire}; the air is simulated in 3-D ({columns}) unless a short timing test on {EngineWhere(input)}, when the run starts, finds it far too slow; then the wind is the forecast fitted to the terrain (fast mode).";
    }

    /// <summary>The engine's report that the card reads: none for the demo engine.</summary>
    private static EngineInfo? EngineOf(ModelCardInput input)
    {
        var raw = input.Engine ?? input.Snapshot?.Engine;
        return input.MockEngine || raw?.Mock == true ? null : raw;
    }

    /// <summary>The whole card (pure).</summary>
    public static ModelCard DescribeModel(ModelCardInput input)
    {
        var mock = input.MockEngine || (input.Engine ?? input.Snapshot?.Engine)?.Mock == true;
        var e = EngineOf(input);
        var mode = mock ? "mock" : e is not null && input.Scenario is not null ? "live" : input.Scenario is not null ? "planned" : "preview";
        var n = NumbersOf(input, e);
        var sections = new List<ModelSection>();
        if (n is not null)
        {
            var rows = GlanceRows(input, n, e);
            var blocks = new List<CardBlock>();
            if (mock) blocks.Add(new CardText("The demo engine is running: the rows below describe the real simulation as planned for this scenario, not what is on screen.", "warn"));
            blocks.Add(new CardRows(rows));
            blocks.Add(new CardLegend("What the badges mean",
                EVIDENCE.Where(p => rows.Any(r => r.Evidence == p.Key)).Select(p => new CardLegendItem(p.Key, p.Value.Label, p.Value.Gloss)).ToArray()));
            sections.Add(new ModelSection(
                "glance", "At a glance", "Each part of the simulation: its dimensions, how fine it is, how often it is updated, and how well it is backed.", [.. blocks], mode == "live"));
            var lim = LimitBullets(input, n, e);
            sections.Add(new ModelSection(
                "limits", "What it can and cannot resolve", "The smallest things each grid can show, and what is a rule instead of a simulation.",
                [
                    new CardBullets("Represented", lim.Can),
                    new CardBullets("Not represented", lim.Cannot),
                    new CardBullets("Parameterised (a rule stands in for it)", lim.Param),
                ],
                false));
        }

        var slopeMax = e is not null ? e.Fire.ValidSlopeDeg.Max : FireModelParams.Slope.ValidMaxDeg;
        sections.Add(new ModelSection(
            "sure", "How sure are we?", "The evidence behind the model, its known open issues and how it was tested.",
            [
                .. DetailBlock(input),
                new CardText($"On slopes steeper than about {J(slopeMax)}° and in extreme weather, real fires are often faster than any model: heads on such slopes are flagged “not validated”. Use the results to understand fire behaviour, never to decide what is safe.", "warn"),
                ValidityCard.KnownFaults(ValidityCard.Data),
                new CardFacts(
                    [
                        new("ev-v", "Verified against a primary source [V]", J(SPEC_EVIDENCE.Verified)),
                        new("ev-k", "Standard literature values [K]", J(SPEC_EVIDENCE.Literature)),
                        new("ev-d", "Derived by calculation [D]", J(SPEC_EVIDENCE.Derived)),
                        new("ev-h", "FireSim heuristics [H]", J(SPEC_EVIDENCE.Heuristic)),
                        new("ev-u", "Could not be confirmed (UNVERIFIED)", J(SPEC_EVIDENCE.Unverified)),
                    ],
                    $"Evidence tags in the model chapters of the specification ({SPEC_EVIDENCE.Chapters})"),
                new CardBullets("Open issues that change numbers on screen (spec §16)",
                    SPEC_OPEN_ISSUES.Select(i => new CardBullet("issue", $"{i.Plain} Affects: {i.Affects}.", $"§16 item {i.Item}")).ToArray()),
                new CardText(VALIDATION_SUMMARY),
                .. ValidityCard.ValidityBlocks(ValidityCard.Data),
            ],
            false));
        sections.Add(new ModelSection("data", "Data in this run", "How many data sets, how much was downloaded, and what stood in for missing data.", DataFacts(input, e), mode == "live"));
        sections.Add(new ModelSection(
            "layers", "Layers and what they show", "Every map layer: drawn on the ground, as objects, or through the air, and how fine it is.",
            [new CardLayers(input.Layers?.Dimensions ?? [], input.Layers?.Groups ?? [])], false));
        sections.Add(new ModelSection(
            "engine", "Speed and memory right now", mode == "live" ? $"Four live numbers; the full statistics are one {ThisDevice.Tap} away." : "Live values appear here during a run.",
            EngineFacts(input, e), mode == "live"));
        sections.Add(new ModelSection("words", "Words used", "The technical words on this page in plain English.", [new CardGlossary([.. GLOSSARY])], false));
        var subtitle = mode switch
        {
            "live" => "Live values from the running engine, updated every second while this page is open.",
            "planned" => "Planned values: the engine has not reported yet.",
            "preview" => "A preview of your Setup choice: the numbers are planned with the rules the builder and the engine use.",
            _ => "The demo engine is running: nothing here is being simulated.",
        };
        return new ModelCard(mode, "How this simulation works", HeadlineOf(mode, n, e, input), subtitle, [.. sections]);
    }

    // ── copy as text ──

    /// <summary>The card as plain text (every row, fact, bullet, layer and term), for "Copy as text".</summary>
    public static string CardToText(ModelCard card)
    {
        var output = new List<string> { "TRAINING AID · NOT FOR OPERATIONAL USE", "", card.Title, card.Headline, card.Subtitle };
        foreach (var s in card.Sections)
        {
            output.Add("");
            output.Add($"== {s.Title} ==");
            foreach (var b in s.Blocks)
            {
                switch (b)
                {
                    case CardRows rows:
                        foreach (var r in rows.Rows)
                        {
                            output.AddRange(
                            [
                                "",
                                $"{r.Component}{(r.Live ? " (live)" : "")}",
                                $"  Dimensions: {r.Dimensions}",
                                $"  Resolution: {r.Resolution}",
                                $"  Time step: {r.TimeStep}",
                                $"  Method: {r.Method}",
                                $"  Evidence: {EVIDENCE[r.Evidence].Label}: {r.EvidenceNote} (spec {r.SpecRef})",
                            ]);
                        }

                        break;
                    case CardFacts facts:
                        if (facts.Title is not null) output.AddRange(["", facts.Title]);
                        foreach (var f in facts.Facts) output.Add($"  {f.Key}: {f.Value}{(!string.IsNullOrEmpty(f.Note) ? $" ({f.Note})" : "")}");
                        break;
                    case CardBullets bullets:
                        if (bullets.Title is not null) output.AddRange(["", bullets.Title]);
                        foreach (var x in bullets.Bullets) output.Add($"  - {x.Text}{(x.Ref is not null ? $" [{x.Ref}]" : "")}");
                        break;
                    case CardText text:
                        output.AddRange(["", text.Text]);
                        break;
                    case CardLayers layers:
                        foreach (var d in layers.Dimensions) output.Add($"  {d.Dimension}: {d.Help}");
                        foreach (var g in layers.Groups)
                        {
                            output.AddRange(["", g.Title]);
                            foreach (var l in g.Layers)
                                output.Add($"  - {l.Title} ({(l.Kind == "heat" ? "heat map" : l.Kind == "scene" ? "on/off layer" : "layer and heat map")}): {l.Dimension}; {l.Resolution}{(l.Unavailable is not null ? $" (not available now: {l.Unavailable})" : "")}");
                        }

                        break;
                    case CardGlossary glossary:
                        foreach (var t in glossary.Terms) output.Add($"  {t.Term}: {t.Gloss}");
                        break;
                    case CardLegend legend:
                        output.AddRange(["", legend.Title]);
                        foreach (var i in legend.Items) output.Add($"  {i.Label}: {i.Gloss}");
                        break;
                }
            }
        }

        return string.Join('\n', output);
    }
}
