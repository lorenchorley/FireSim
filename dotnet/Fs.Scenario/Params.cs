// src/scenario/params.ts: the tunable constants of the scenario builder.
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class PresetLevel
{
    public required double HPa { get; init; }
    public required double Height { get; init; }
    public required double WindFactor { get; init; }
}

public enum BeltExposure
{
    [Wire("open")] Open,
    [Wire("woodland")] Woodland,
    [Wire("forest")] Forest,
}

/// <summary>SCENARIO_PARAMS. The sources of the values are in params.ts.</summary>
public static class ScenarioParams
{
    // Grids and extents (spec 11.6, 12.6).
    public const double MinExtentM = 3000;
    public const double MaxExtentM = 12000;
    public static double DemoExtentM => DemoSites.DemoExtentM;
    public const double HiResCellM = 10;
    public const double FireCellM = 30;
    public const double HighDetailCellM = 20;
    public const double HighDetailMaxExtentM = 6000;
    /// <summary>The fire cell (m) of each desktop level.</summary>
    public static double DesktopDetailCellM(DesktopDetailLevel level) => level == DesktopDetailLevel.Finer ? 20 : 10;
    public const double DesktopDetailMaxExtentM = 9000;
    public const double CliffSlopeDeg = 60;
    public const double SlopePercentile = 0.9;
    public const double DefaultDurationS = 4 * 3600;
    public static bool SyntheticTerrainFallback => true;
    public const string SyntheticTerrainKind = "escarpment";

    // Weather (spec 11.1, 11.2).
    public const double ForecastPastDays = 7;
    public const double ForecastDays = 7;
    public const double MaxForecastDays = 16;
    public const double MaxPastDays = 92;
    /// <summary>Date.UTC(2016, 0, 1).</summary>
    public const double HistoricalForecastFromMs = 1451606400000;
    public const double SpinupHours = 168;
    public const double TailHours = 3;
    public const double MaxGapHours = 3;
    public const double ClearnessMax = 1.2;
    public const double ClearSkyMinGhi = 20;
    public const double LinkeTurbidity = 3;
    public const int MinPressureLevels = 3;
    public const double RateLimitBackoffMs = 60_000;
    public const int RateLimitRetries = 3;
    public const double MinCachedSpinupHours = 24;
    public const double MinWeatherAfterStartH = 1;
    /// <summary>Null restores the spec behaviour (throw).</summary>
    public static string? OfflineWeatherFallbackPreset => "hot-nw-sw-change";
    public const int HistoryDays = 365;
    public const int AnnualRainfallYears = 10;
    public const double AnnualRainfallKeyDeg = 0.05;
    public const int MinHistoryDays = 60;
    public const double DefaultDf = 7;
    public const double DefaultKbdi = 60;
    /// <summary>Mean annual rainfall (mm) of the demo sites.</summary>
    public static readonly IReadOnlyDictionary<string, double> DemoAnnualRainfallTable = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["katoomba"] = 1400,
        ["grose"] = 1100,
        ["tomah"] = 1100,
        ["kanangra"] = 900,
        ["thredbo"] = 1500,
        ["gospers"] = 750,
        ["budawangs"] = 1250,
        ["barrington"] = 1300,
        ["warrumbungles"] = 750,
    };
    public const string Timezone = "Australia/Sydney";

    // Presets (spec 11.3).
    public const double PresetSpinupHours = 72;
    public const double PresetChangeTauMin = 7.5;
    public const double PresetChangeHalfWidthMin = 30;
    public const double PresetChangeStampMin = 10;
    public const double PresetChangeWindowBeforeH = 1;
    public const double PresetChangeWindowAfterH = 2;
    public static readonly IReadOnlyList<PresetLevel> PresetLevels =
    [
        new() { HPa = 850, Height = 1500, WindFactor = 1.3 },
        new() { HPa = 700, Height = 3100, WindFactor = 1.6 },
        new() { HPa = 500, Height = 5800, WindFactor = 2.0 },
    ];
    public const double PresetT500Drop = 20;
    public const double DryAdiabaticKPerKm = 9.8;

    // Replays (spec 11.4).
    public const double ReplayDefaultStartLmst = 10;
    public const double ReplayMinWeatherAfterH = 4;

    // Belt kit and manual entry (spec 11.5).
    public const double PsychroA = 6.53e-4;
    public const double PsychroB = 9.44e-4;
    public static double BeltWindRatio(BeltExposure exposure) => exposure switch { BeltExposure.Open => 1.25, BeltExposure.Woodland => 1.67, _ => 2.4 };
    public const double BeltOffsetDecayH = 3;
    public const double BeltOffsetLeadH = 1;
    public const double BeltWindEditRadiusM = 1000;
    public const double LapseTKPerKm = 6.5;
    public const double LapseTdKPerKm = 1.8;

    // Vegetation, fire history, live feeds (spec 11.6, 11.7).
    public const int ArcgisPageSize = 1000;
    public const int SvtmMaxPages = 8;
    public const double SvtmMaxAllowableOffset = 0.0002;
    public const int SvtmGeometryPrecision = 5;
    public const double FireHistoryMaxAllowableOffset = 0.00005;
    public const int FireHistoryGeometryPrecision = 6;
    public const int FireHistoryMaxPages = 4;
    public const double QueryMarginM = 300;
    public const double ContextRadiusM = 60_000;
    public const int HotspotsMaxFeatures = 500;
    public const double PackCanopyCellM = 20;
    public const double ContextFreshDays = 7;
    public const double ContextLiveTimeoutMs = 45_000;
    public const double RemoteCanopyMaxExtentM = 3000;

    /// <summary><c>demoAnnualRainfall(siteId)</c>: from the table, or null.</summary>
    public static double? DemoAnnualRainfall(string? siteId) => siteId != null && DemoAnnualRainfallTable.TryGetValue(siteId, out double mm) ? mm : null;

    /// <summary>The fire cell the builder really uses; <c>Coarsened</c> says High detail was asked for an area too large for it.</summary>
    public static (double CellM, bool Coarsened) BuiltFireCell(double extentM, double? requestedCellM = null, TierRequest? tier = null, DesktopDetailLevel? desktopDetail = null)
    {
        if (desktopDetail is { } level) return (DesktopDetailCellM(level), false);
        bool wantsHigh = (requestedCellM is { } cell && cell <= HighDetailCellM) || tier == TierRequest.High;
        if (!wantsHigh) return (FireCellM, false);
        return extentM <= HighDetailMaxExtentM ? (HighDetailCellM, false) : (FireCellM, true);
    }
}
