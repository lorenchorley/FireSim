// Fire weather arithmetic. From src/ui/weatherCalc.ts: dewPoint, ffdi, the rating styles, detectWindChanges, and the
// belt-kit psychrometry and Beaufort scale of the Setup screen. The rest is ported with the screens that use it.
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record RatingStyle(string Key, string Label, string Colour, string TextColour);

public sealed record WindChange(double Time, double FromDir, double ToDir, double Turn, double SpeedBeforeKmh, double SpeedAfterKmh);

/// <summary><see cref="MaxKmh"/> is exclusive, infinity for force 12; <see cref="Cue"/> is what you see on land.</summary>
public sealed record BeaufortForce(int Force, string Name, double MinKmh, double MaxKmh, string Cue);

public static class WeatherCalc
{
    public const double PSYCHROMETER_A_WATER = 6.62e-4;
    public const double PSYCHROMETER_A_ICE = 5.84e-4;

    /// <summary>Standard-atmosphere pressure (hPa) at an elevation (m ASL).</summary>
    public static double PressureAtElevation(double elevationM) => 1013.25 * Math.Pow(1 - 2.25577e-5 * Math.Max(-500, elevationM), 5.25588);

    /// <summary>RH (%) from dry and wet bulb (°C) of a ventilated psychrometer; NaN when the wet bulb reads warmer.</summary>
    public static double RelativeHumidityFromWetBulb(double dryC, double wetC, double pressureHpa = 1013.25)
    {
        if (!double.IsFinite(dryC) || !double.IsFinite(wetC)) return double.NaN;
        if (wetC > dryC + 0.05) return double.NaN;
        var a = wetC < 0 ? PSYCHROMETER_A_ICE : PSYCHROMETER_A_WATER;
        var e = SaturationVapourPressure(wetC) - a * pressureHpa * (dryC - wetC);
        var rh = 100 * e / SaturationVapourPressure(dryC);
        return Math.Min(100, Math.Max(0, rh));
    }

    /// <summary>Beaufort scale (WMO / BoM km/h bands) with land descriptions.</summary>
    public static readonly IReadOnlyList<BeaufortForce> BEAUFORT =
    [
        new(0, "Calm", 0, 1, "Smoke rises straight up."),
        new(1, "Light air", 1, 6, "Smoke drifts; leaves barely move."),
        new(2, "Light breeze", 6, 12, "Wind felt on the face; leaves rustle."),
        new(3, "Gentle breeze", 12, 20, "Leaves and small twigs constantly moving; flags extend."),
        new(4, "Moderate breeze", 20, 29, "Raises dust and loose paper; small branches move."),
        new(5, "Fresh breeze", 29, 39, "Small trees in leaf begin to sway."),
        new(6, "Strong breeze", 39, 50, "Large branches move; wires whistle."),
        new(7, "Near gale", 50, 62, "Whole trees move; hard to walk into the wind."),
        new(8, "Gale", 62, 75, "Twigs break off trees; walking is difficult."),
        new(9, "Strong gale", 75, 89, "Branches break; slight structural damage."),
        new(10, "Storm", 89, 103, "Trees uprooted; considerable damage."),
        new(11, "Violent storm", 103, 118, "Widespread damage."),
        new(12, "Hurricane", 118, double.PositiveInfinity, "Devastation."),
    ];

    public static BeaufortForce BeaufortFromKmh(double kmh)
    {
        var v = double.IsFinite(kmh) && kmh > 0 ? kmh : 0;
        foreach (var b in BEAUFORT)
            if (v < b.MaxKmh) return b;
        return BEAUFORT[^1];
    }

    /// <summary>A representative speed (km/h, rounded) for a force picked by its cue.</summary>
    public static double BeaufortRepresentativeKmh(double force)
    {
        var b = BEAUFORT[(int)Math.Max(0, Math.Min(12, JsRound(force)))];
        if (!double.IsFinite(b.MaxKmh)) return 125;
        if (b.Force == 0) return 0;
        return JsRound((b.MinKmh + b.MaxKmh - 1) / 2);
    }

    private static readonly RatingStyle None = new("none", "No rating", "#e8eaed", "#111418");
    private static readonly RatingStyle Moderate = new("moderate", "Moderate", "#62b346", "#0b1a05");
    private static readonly RatingStyle High = new("high", "High", "#ffd23f", "#1a1400");
    private static readonly RatingStyle Extreme = new("extreme", "Extreme", "#f47b20", "#1a0a00");
    private static readonly RatingStyle Catastrophic = new("catastrophic", "Catastrophic", "#9e1b1b", "#ffffff");

    public static double SaturationVapourPressure(double tC) => 6.112 * Math.Exp(17.67 * tC / (tC + 243.5));

    public static double DewPoint(double tC, double rh)
    {
        var e = Math.Max(0.1, Math.Min(100, rh)) / 100 * SaturationVapourPressure(tC);
        var g = Math.Log(e / 6.112);
        return 243.5 * g / (17.67 - g);
    }

    public static double Ffdi(double tC, double rh, double windKmh, double droughtFactor)
    {
        var d = Math.Max(0.01, Math.Min(10, droughtFactor));
        return 2 * Math.Exp(-0.45 + 0.987 * Math.Log(d) - 0.0345 * rh + 0.0338 * tC + 0.0234 * Math.Max(0, windKmh));
    }

    public static RatingStyle RatingFromIndex(double index)
    {
        if (!double.IsFinite(index) || index < 12) return None;
        if (index < 24) return Moderate;
        if (index < 50) return High;
        return index < 100 ? Extreme : Catastrophic;
    }

    public static RatingStyle RatingStyleOf(string? label)
    {
        var s = (label ?? "").ToLowerInvariant().Trim();
        string Title(string fallback)
        {
            var words = (label ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 0 ? fallback : string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
        }

        if (s.Contains("catastrophic") || s.Contains("code red")) return Catastrophic;
        if (s.Contains("extreme") || s.Contains("severe")) return Extreme with { Label = Title("Extreme") };
        if (s.Contains("high")) return High with { Label = Title("High") };
        if (s.Contains("moderate") || s == "low" || s.Contains("low-")) return Moderate with { Label = Title("Moderate") };
        return None;
    }

    public static IReadOnlyList<WindChange> DetectWindChanges(IReadOnlyList<WeatherHour> hours, double minTurn = 45, double windowHours = 2, double minSpeedKmh = 15)
    {
        var windowMs = windowHours * 3600_000;
        var output = new List<WindChange>();
        var lastChangeEnd = double.NegativeInfinity;
        for (var a = 0; a < hours.Count; a++)
        {
            var ha = hours[a];
            if (ha.Time < lastChangeEnd) continue;
            for (var b = a + 1; b < hours.Count; b++)
            {
                var hb = hours[b];
                if (hb.Time - ha.Time > windowMs) break;
                var turn = AngleDiffDeg(hb.WindDir10, ha.WindDir10);
                var after = MsToKmh(hb.WindSpeed10);
                if (Math.Abs(turn) >= minTurn && after >= minSpeedKmh && MsToKmh(ha.WindSpeed10) >= 3)
                {
                    output.Add(new WindChange(hb.Time, ha.WindDir10, hb.WindDir10, turn, MsToKmh(ha.WindSpeed10), after));
                    lastChangeEnd = hb.Time + windowMs;
                    break;
                }
            }
        }

        return output;
    }
}
