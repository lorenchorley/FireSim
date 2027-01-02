// "Is this location in NSW?" for the Setup screen, and the reading of free-text coordinates. From src/ui/nsw.ts.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fs.App;

public static partial class Nsw
{
    /// <summary>[lon, lat] vertices of a coarse outline of NSW with the ACT inside it, clockwise from the north-west corner. A hint, not a legal boundary.</summary>
    public static readonly IReadOnlyList<(double X, double Y)> NSW_OUTLINE =
    [
        (141.0, -29.0), // Cameron Corner
        (148.95, -28.999),
        (149.6, -28.6),
        (150.35, -28.55), // Goondiwindi (Macintyre River)
        (151.0, -28.8),
        (151.95, -28.95), // Tenterfield area
        (152.5, -28.3),
        (153.2, -28.25),
        (153.55, -28.16), // Point Danger
        (153.64, -28.64), // Cape Byron
        (153.37, -29.4),
        (153.2, -30.0),
        (153.15, -30.35), // Coffs Harbour
        (152.95, -31.45), // Port Macquarie
        (152.55, -32.3),
        (151.8, -32.95), // Newcastle
        (151.35, -33.55),
        (151.3, -33.95), // Sydney
        (150.95, -34.45), // Wollongong
        (150.85, -34.95),
        (150.8, -35.15), // Jervis Bay
        (150.2, -35.75), // Batemans Bay
        (150.05, -36.4),
        (149.95, -37.07), // Eden
        (149.98, -37.51), // Cape Howe
        (148.2, -36.8), // Murray source (straight border)
        (147.7, -36.0),
        (146.9, -36.07), // Albury
        (146.35, -36.0), // Corowa
        (145.55, -35.8), // Tocumwal
        (144.75, -36.1), // Echuca / Moama
        (144.0, -35.6),
        (143.55, -35.33), // Swan Hill
        (142.8, -34.6), // Robinvale
        (142.2, -34.15), // Mildura (NSW is the north bank)
        (141.0, -34.0),
    ];

    /// <summary>
    /// [lon, lat] vertices of the Australian Capital Territory, which is not in NSW, clockwise from its northern point. Drawn by hand
    /// from known places and the four extreme points of the territory, with no boundary data set: expect errors of a few kilometres,
    /// so a place that near to the border can come out on the wrong side. A hint, not a legal boundary.
    /// </summary>
    public static readonly IReadOnlyList<(double X, double Y)> ACT_OUTLINE =
    [
        (149.08, -35.124), // northern point, beyond Hall
        (149.15, -35.15),
        (149.21, -35.20),
        (149.25, -35.23),
        (149.32, -35.28),
        (149.399, -35.317), // eastern point, Kowen
        (149.32, -35.335),
        (149.25, -35.33),
        (149.22, -35.338), // Oaks Estate, beside Queanbeyan
        (149.19, -35.355),
        (149.18, -35.40),
        (149.15, -35.45),
        (149.135, -35.50),
        (149.14, -35.56), // Williamsdale
        (149.10, -35.60),
        (149.09, -35.66),
        (149.09, -35.73),
        (149.05, -35.79),
        (148.99, -35.87),
        (148.92, -35.921), // southern point
        (148.88, -35.87),
        (148.89, -35.76),
        (148.82, -35.72),
        (148.765, -35.65), // western side, Mount Bimberi
        (148.77, -35.53), // Mount Ginini
        (148.78, -35.45),
        (148.81, -35.39),
        (148.805, -35.31), // Mount Coree
        (148.90, -35.23),
    ];

    /// <summary>Ray-casting point-in-polygon on (x, y) vertices.</summary>
    public static bool PointInPolygon(double x, double y, IReadOnlyList<(double X, double Y)> poly)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var (xi, yi) = poly[i];
            var (xj, yj) = poly[j];
            if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }

        return inside;
    }

    /// <summary>In NSW, and so where its fuel, fire-history and vegetation data are. The Australian Capital Territory is not.</summary>
    public static bool IsInNsw(LatLon p) => IsInNswOrAct(p) && !PointInPolygon(p.Lon, p.Lat, ACT_OUTLINE);

    /// <summary>In the outline with the ACT inside it: "is this the part of the country where the app is used?".</summary>
    public static bool IsInNswOrAct(LatLon p) => PointInPolygon(p.Lon, p.Lat, NSW_OUTLINE);

    public static bool IsValidLatLon(double lat, double lon) =>
        double.IsFinite(lat) && double.IsFinite(lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;

    // [0-9] and the JavaScript \s: .NET's \d and \s take other characters.
    private const string S = "[\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff]*";

    [GeneratedRegex("(-?[0-9]+(?:\\.[0-9]+)?)" + S + "°?" + S + "(?:([0-9]+(?:\\.[0-9]+)?)" + S + "['′]" + S + ")?(?:([0-9]+(?:\\.[0-9]+)?)" + S + "[\"″]" + S + ")?([NSEW])?")]
    private static partial Regex Degrees();

    /// <summary>"-33.715, 150.285", "33.715 S 150.285 E", "33°42.9'S 150°17.1'E"; null when it cannot be read.</summary>
    public static LatLon? ParseLatLon(string input)
    {
        var s = input.Trim().ToUpperInvariant().Replace(',', ' ').Replace(';', ' ');
        var vals = new List<(double V, string H)>();
        for (var m = Degrees().Match(s); m.Success && vals.Count < 2; m = m.NextMatch())
        {
            static double Num(Group g) => g.Success ? double.Parse(g.Value, CultureInfo.InvariantCulture) : 0;
            var deg = Num(m.Groups[1]);
            var min = Num(m.Groups[2]);
            var sec = Num(m.Groups[3]);
            var sign = deg < 0 || m.Groups[1].Value.StartsWith('-') ? -1 : 1;
            vals.Add((sign * (Math.Abs(deg) + min / 60 + sec / 3600), m.Groups[4].Value));
        }

        if (vals.Count != 2) return null;
        var (a, b) = (vals[0], vals[1]);
        // Hemisphere letters decide order and sign.
        if (a.H is "E" or "W") (a, b) = (b, a);
        var lat = a.V;
        var lon = b.V;
        if (a.H == "S") lat = -Math.Abs(lat);
        if (a.H == "N") lat = Math.Abs(lat);
        if (b.H == "W") lon = -Math.Abs(lon);
        if (b.H == "E") lon = Math.Abs(lon);
        return IsValidLatLon(lat, lon) ? new LatLon { Lat = lat, Lon = lon } : null;
    }
}
