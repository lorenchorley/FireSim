// The factor breakdown and the source line of "Why here?". From src/ui/screens/sim/whyPanel.ts.
namespace Fs.App.Screens.Sim;

public sealed record FactorRow(string Label, double Factor, string Note);

public static class WhyWords
{
    /// <summary>Where the "Where you are" facts come from, in one line.</summary>
    public static string PlaceSourceNote(ContextLayers? c)
    {
        if (c is null) return "This place has no roads, trails, homes or zones in the app: none were bundled, saved or downloaded for it.";
        var providers = c.Sources.Select(s => s.Provider).Distinct().ToList();
        var who = providers.Count > 0 ? string.Join(" and ", providers) : "NSW government open data";
        var origin = c.Origin switch
        {
            ContextOrigin.Bundled => "built into the app",
            ContextOrigin.Live => "downloaded for this run",
            ContextOrigin.Cache => "a stored copy of an earlier download",
            _ => "a saved area pack",
        };
        var fetched = c.Fetched.Length > 0 ? $", fetched {c.Fetched}" : "";
        return $"Roads, trails, homes, zones and names: {who}, {origin}{fetched}. Ground: the scenario's terrain.";
    }

    public static IReadOnlyList<FactorRow> FactorRows(CellExplanation e)
    {
        var f = e.Factors;
        // The wind multiplier applies to the near-zero still-air rate of the row above, so its note says what it does to
        // that rate on flat ground: "NW 32 km/h: 300 m/h → 16 km/h".
        var wind = $"{Units.CompassName(e.WindDir10)} {Units.JsRound(e.WindSpeed10 * 3.6)} km/h";
        var windNote = f.Base > 0 && f.Wind >= 1.5 ? $"{wind}: {Format.FormatRos(f.Base)} → {Format.FormatRos(f.Base * f.Wind)}" : wind;
        var slope = e.SlopeDeg < 2 ? "flat"
            : Math.Abs(f.Slope - 1) < 0.03 ? $"{Units.JsRound(e.SlopeDeg)}° across the slope"
            : f.Slope > 1 ? $"{Units.JsRound(e.SlopeDeg)}° uphill · doubles every 10°"
            : $"{Units.JsRound(e.SlopeDeg)}° downhill";
        return
        [
            new("Wind", f.Wind, windNote),
            new("Slope", f.Slope, slope),
            new("Litter moisture", f.Moisture, $"{e.DeadFuelMoisture.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}%"),
            new("Fuel", f.Fuel, "load and structure"),
            new("Terrain effects", f.Terrain, f.Terrain > 1.05 ? "eruptive / channelling" : "none"),
        ];
    }

    /// <summary>A multiplier on a log scale centred at ×1 (±50 % of the track at ×maxF or ÷maxF).</summary>
    public static (double Left, double Width, bool Up) BarGeometry(double factor, double maxF = 16)
    {
        var f = double.IsFinite(factor) && factor > 0 ? factor : 1;
        var frac = Math.Min(1, Math.Abs(Math.Log(f)) / Math.Log(maxF)) * 50;
        var up = f >= 1;
        return (up ? 50 : 50 - frac, Math.Max(frac, 0.8), up);
    }
}
