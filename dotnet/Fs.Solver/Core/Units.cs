// src/core/units.ts: unit conversions, angles and wind components.
namespace Fs.Solver.Core;

public static class Units
{
    public static double Deg => Math.PI / 180;
    public static double Rad => 180 / Math.PI;

    public static double KmhToMs(double kmh) => kmh / 3.6;
    public static double MsToKmh(double ms) => ms * 3.6;
    /// <summary>m/s to m/h.</summary>
    public static double MsToMh(double ms) => ms * 3600;
    /// <summary>m/h to m/s.</summary>
    public static double MhToMs(double mh) => mh / 3600;

    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static double Smoothstep(double e0, double e1, double x)
    {
        double t = Clamp((x - e0) / (e1 - e0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Normalise an angle in degrees to [0, 360).</summary>
    public static double WrapDeg(double d) => ((d % 360) + 360) % 360;

    /// <summary>Smallest signed difference a - b in degrees, in (-180, 180].</summary>
    public static double AngleDiffDeg(double a, double b)
    {
        double d = WrapDeg(a - b);
        if (d > 180) d -= 360;
        return d;
    }

    /// <summary>
    /// Meteorological wind (speed, direction FROM, degrees) to vector components (u east, v north) of the air motion.
    /// A northerly (from 0°) blows towards the south: v &lt; 0.
    /// </summary>
    public static (double U, double V) WindToUV(double speed, double dirFromDeg)
    {
        double r = dirFromDeg * Deg;
        return (-speed * FsMath.Sin(r), -speed * FsMath.Cos(r));
    }

    /// <summary>Vector (u east, v north) to speed and meteorological direction FROM in degrees.</summary>
    public static (double Speed, double Dir) UvToWind(double u, double v)
    {
        double speed = FsMath.Hypot(u, v);
        if (speed < 1e-9) return (0, 0);
        return (speed, WrapDeg(FsMath.Atan2(-u, -v) * Rad));
    }

    /// <summary>The azimuth that the vector (u east, v north) points TOWARDS, degrees clockwise from north.</summary>
    public static double VectorAzimuthDeg(double u, double v) => WrapDeg(FsMath.Atan2(u, v) * Rad);

    /// <summary>Azimuth (towards) to unit vector (east, north).</summary>
    public static (double X, double Y) AzimuthToUnit(double azDeg) => (FsMath.Sin(azDeg * Deg), FsMath.Cos(azDeg * Deg));

    private static readonly string[] Compass16 = ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];

    /// <summary>16-point compass name for an azimuth in degrees; "" when the azimuth is not finite.</summary>
    public static string CompassName(double azDeg) =>
        double.IsFinite(azDeg) ? Compass16[FsConv.ToInt32(FsConv.Round(WrapDeg(azDeg) / 22.5) % 16)] : "";

    private static readonly string[] Words8 = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    /// <summary>8-point compass word of an azimuth ("south-west"); "" for NaN.</summary>
    public static string CompassWord(double azDeg) =>
        double.IsFinite(azDeg) ? Words8[FsConv.ToInt32(FsConv.Round(WrapDeg(azDeg) / 45) % 8)] : "";

    public static double CelsiusToKelvin(double c) => c + 273.15;
}
