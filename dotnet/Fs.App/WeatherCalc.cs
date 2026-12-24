// Fire weather arithmetic. From src/ui/weatherCalc.ts: only dewPoint, ffdi, the rating styles and detectWindChanges so
// far (what the demo engine needs). The rest is ported with the screens that use it.
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record RatingStyle(string Key, string Label, string Colour, string TextColour);

public sealed record WindChange(double Time, double FromDir, double ToDir, double Turn, double SpeedBeforeKmh, double SpeedAfterKmh);

public static class WeatherCalc
{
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
