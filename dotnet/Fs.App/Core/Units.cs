// Unit conventions and small conversions. From src/core/units.ts.
// The solver has its own copy (Fs.Solver); this one is for the screens and the demo engine, so it uses Math, not FsMath.
namespace Fs.App.Core;

public static class Units
{
    public const double Deg = Math.PI / 180;
    public const double Rad = 180 / Math.PI;

    public static double KmhToMs(double kmh) => kmh / 3.6;
    public static double MsToKmh(double ms) => ms * 3.6;
    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static double Smoothstep(double e0, double e1, double x)
    {
        var t = Clamp((x - e0) / (e1 - e0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Degrees in [0, 360).</summary>
    public static double WrapDeg(double d) => (d % 360 + 360) % 360;

    /// <summary>Smallest signed difference a - b in degrees, in (-180, 180].</summary>
    public static double AngleDiffDeg(double a, double b)
    {
        var d = WrapDeg(a - b);
        return d > 180 ? d - 360 : d;
    }

    /// <summary>Wind FROM a direction to the components (u east, v north) of the air motion.</summary>
    public static (double U, double V) WindToUV(double speed, double dirFromDeg)
    {
        var r = dirFromDeg * Deg;
        return (-speed * Math.Sin(r), -speed * Math.Cos(r));
    }

    public static (double Speed, double Dir) UvToWind(double u, double v)
    {
        var speed = double.Hypot(u, v);
        return speed < 1e-9 ? (0, 0) : (speed, WrapDeg(Math.Atan2(-u, -v) * Rad));
    }

    private static readonly string[] Compass16 = ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];
    private static readonly string[] Words8 = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    /// <summary>16-point compass name of an azimuth ("" for NaN).</summary>
    public static string CompassName(double azDeg) => double.IsFinite(azDeg) ? Compass16[(int)Math.Floor(WrapDeg(azDeg) / 22.5 + 0.5) % 16] : "";

    /// <summary>8-point compass word ("south-west"), "" for NaN.</summary>
    public static string CompassWord(double azDeg) => double.IsFinite(azDeg) ? Words8[(int)Math.Floor(WrapDeg(azDeg) / 45 + 0.5) % 8] : "";

    /// <summary>Math.round of JavaScript: halves go up.</summary>
    public static double JsRound(double x) => Math.Floor(x + 0.5);
}
