// src/scenario/messages.ts: the warnings a build can show. A warning never stops the build.
namespace Fs.Scenario;

public static class Messages
{
    public const string VegetationInferred = "Vegetation inferred from terrain (no vegetation map for this area): fuel types are estimates.";
    public const string VegetationPartial = "The vegetation map covers only part of the area; fuel elsewhere is inferred from terrain.";
    public const string NoFireRecord = "No fire record: steady-state fuel assumed";
    public const string FireHistoryUnavailable = "Fire history unavailable: steady-state fuel assumed (no recent burns).";
    public const string FireHistoryPartial = "Fire history covers only part of the area; elsewhere steady-state fuel is assumed.";
    public const string SyntheticUpperAir = "No upper-air data for this weather: a synthetic temperature profile is used and C-Haines is unavailable.";
    public static string WeatherModelFallback(string model) => $"Weather model fallback used: {model}.";
    public static string PressureLevelFallback(string model) => $"Upper-air (pressure-level) data from {model}.";
    public static string KbdiShortHistory(double days) => $"KBDI from {Js.Str(days)} days of rainfall history (< 365): drought may be under-read.";
    public static string DailyGapFilled(double days) => $"Daily rainfall history gap-filled from the forecast for the last {Js.Str(days)} day{(days == 1 ? "" : "s")}.";
    public static string DailyGapDefaulted(double days) => $"{Js.Str(days)} day{(days == 1 ? "" : "s")} of rainfall history missing: assumed dry.";
    public const string CanopyUnavailable = "Canopy unavailable (type defaults)";
    public const string CanopyPartial = "Canopy height measured on only part of the area (type defaults elsewhere).";
    public const string DroughtDefaults = "Drought defaults used (drought factor 7, KBDI 60): enter the local drought factor if known.";
    public static string KbdiFromDf(double df, double kbdi) => $"KBDI {Js.Fixed(kbdi)} inferred from the entered drought factor {Js.Fixed(df, 1)} (no recent rain assumed).";
    public static string AnnualRainfallTable(double mm) => $"Annual rainfall {Js.Fixed(mm)} mm from the demo-site table.";
    public static string AnnualRainfallEstimated(double mm) => $"Annual rainfall unknown: estimated {Js.Fixed(mm)} mm from the last year.";
    public const string SyntheticTerrain = "No elevation data offline for this location: SYNTHETIC TERRAIN is used (not the real place). Connect, download an area pack, or pick a demo site.";
    public static string TerrainFromPack(string name) => $"Terrain from area pack '{name}'.";
    public static string ExtentClamped(double km, string why) => $"Area limited to {Js.Str(km)} km ({why}).";
    public static string CellCoarsened(double m) => $"Fire grid {Js.Str(m)} m (20 m detail needs an area of 6 km or less).";
    public const string OfflineWeather = "offline: choose a preset, manual entry or a replay";
    public static string OfflineWeatherFallback(string preset) => $"Offline and no stored weather covers this time: using the '{preset}' preset instead (choose a preset, manual entry or a replay).";
    public static string WeatherUnavailableFallback(string preset) =>
        $"No usable forecast from the weather service for this time and nothing stored: using the '{preset}' preset instead (choose a preset, manual entry or a replay).";
    public static string StaleWeather(double hoursOld) => $"Offline: using weather stored {Js.Fixed(hoursOld)} h ago.";
    public static string ShortSpinup(double hours) => $"Only {Js.Fixed(hours)} h of weather before the start (moisture spin-up shortened).";
    public static string DurationClamped(double hours) => $"Duration limited to {Js.Fixed(hours, 1)} h by the available weather.";
    public const string ReplayStartClamped = "Replay start moved to keep at least 4 h of weather after it.";
    public const string ManualNoCloud = "No cloud cover entered: clear sky assumed.";
    // Places context (roads, fire trails, homes, zones, place names). Plain English for the Setup / build screens.
    public const string ContextOffline = "Roads and homes are not available offline for this place — save an area pack in Setup while you have signal";
    public const string ContextFailed = "Roads, homes and place names could not be loaded (the map service did not answer): try again with signal, or save an area pack in Setup.";
    public static string ContextTimedOut(double s) => $"Roads, homes and place names took longer than {Js.Str(s)} s to load and were left out: try again with a better signal, or save an area pack in Setup.";
    public static string ContextSlow(string layers, double s) => $"Some map data ({layers}) took longer than {Js.Str(s)} s to load and was left out: try again with a better signal, or save an area pack in Setup.";
    public static string ContextMissing(string layers) => $"Some map data could not be loaded ({layers}): those layers will be empty.";
    public static string ContextStale(string date) => $"Roads and homes are from a copy saved on {date}: they could not be refreshed.";
    public const string ContextPartial = "Roads and homes cover only part of this area (the bundled map of the demo site ends before the edge).";
    public static string NetworkFailed(string layer) => $"{layer}: network unavailable, using the next source.";
    public static string RateLimited(double s) => $"Weather service busy (rate limit): retrying in {Js.Str(s)} s.";
    public static string BeltKitRejected(string why) => $"Belt-kit reading ignored: {why}";
    public static string ForecastBeltOffset(double dT, double dTd) =>
        $"Belt-kit reading applied: forecast adjusted by {(dT >= 0 ? "+" : "")}{Js.Fixed(dT, 1)} °C, dew point {(dTd >= 0 ? "+" : "")}{Js.Fixed(dTd, 1)} °C (fading over 3 h).";
}
