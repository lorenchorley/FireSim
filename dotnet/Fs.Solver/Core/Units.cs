// src/core/units.ts: unit conversions, angles and wind components.
namespace Fs.Solver.Core;

public static class Units
{
    public static double Deg => throw new NotImplementedException();
    public static double Rad => throw new NotImplementedException();
    public static double KmhToMs(double kmh) => throw new NotImplementedException();
    public static double MsToKmh(double ms) => throw new NotImplementedException();
    public static double MsToMh(double ms) => throw new NotImplementedException();
    public static double MhToMs(double mh) => throw new NotImplementedException();
    public static double Clamp(double v, double lo, double hi) => throw new NotImplementedException();
    public static double Lerp(double a, double b, double t) => throw new NotImplementedException();
    public static double Smoothstep(double e0, double e1, double x) => throw new NotImplementedException();
    public static double WrapDeg(double d) => throw new NotImplementedException();
    public static double AngleDiffDeg(double a, double b) => throw new NotImplementedException();
    public static (double U, double V) WindToUV(double speed, double dirFromDeg) => throw new NotImplementedException();
    public static (double Speed, double Dir) UvToWind(double u, double v) => throw new NotImplementedException();
    public static double VectorAzimuthDeg(double u, double v) => throw new NotImplementedException();
    public static (double X, double Y) AzimuthToUnit(double azDeg) => throw new NotImplementedException();
    public static string CompassName(double azDeg) => throw new NotImplementedException();
    public static string CompassWord(double azDeg) => throw new NotImplementedException();
    public static double CelsiusToKelvin(double c) => throw new NotImplementedException();
}
