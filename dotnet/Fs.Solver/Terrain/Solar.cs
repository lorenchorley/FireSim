// src/terrain/solar.ts: sun position, clear-sky irradiance, shadows and insolation of the terrain.
namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class SolarPosition
{
    public required double Azimuth { get; set; }
    public required double Elevation { get; set; }
    public required double TrueElevation { get; set; }
    public required double Declination { get; set; }
    public required double EquationOfTime { get; set; }
    public required double HourAngle { get; set; }
    public required double DistanceAU { get; set; }
}

public sealed class SunTimes
{
    public required double Sunrise { get; set; }
    public required double SolarNoon { get; set; }
    public required double Sunset { get; set; }
    public required double DayLengthHours { get; set; }
    public required double NoonElevation { get; set; }
}

public sealed class Irradiance
{
    public required double Ghi { get; set; }
    public required double Dni { get; set; }
    public required double Dhi { get; set; }
}

public class InsolationOptions
{
    public double? Ghi { get; set; }
    public double? CloudCover { get; set; }
    public double? Albedo { get; set; }
    public double? LinkeTurbidity { get; set; }
    public LatLon? Location { get; set; }
}

public sealed class DailyInsolationOptions : InsolationOptions
{
    public double? StepMinutes { get; set; }
}

public sealed class InsolationResult
{
    public required float[] Total { get; set; }
    public required float[] Direct { get; set; }
    public required byte[] Shaded { get; set; }
    public required double SunAzimuth { get; set; }
    public required double SunElevation { get; set; }
    public required double Ghi { get; set; }
    public required double Dni { get; set; }
    public required double Dhi { get; set; }
}

public sealed class DailyInsolation
{
    public required float[] Energy { get; set; }
    public required float[] SunHours { get; set; }
}

public static class Solar
{
    public const double SolarConstant = 1361;
    public const double MaxClearSkyRatio = 1.2;

    public static SolarPosition SolarPosition(double timeMs, double lat, double lon) => throw new NotImplementedException();
    public static SunTimes SunTimes(double timeMs, double lat, double lon) => throw new NotImplementedException();
    public static double Extraterrestrial(double distanceAU) => throw new NotImplementedException();
    public static double AirMass(double elevationDeg) => throw new NotImplementedException();
    public static double ClearSkyGhiHaurwitz(double elevationDeg) => throw new NotImplementedException();
    public static Irradiance ClearSkyIrradiance(double elevationDeg, double altitude = 0, double linkeTurbidity = 3, double distanceAU = 1) => throw new NotImplementedException();
    public static double CloudAttenuation(double cloudCover) => throw new NotImplementedException();
    public static Irradiance ErbsDecomposition(double ghi, double elevationDeg, double distanceAU = 1) => throw new NotImplementedException();
    public static float[] CastShadows(Terrain terrain, double sunAzimuth, double sunElevation) => throw new NotImplementedException();
    public static float[] SkyViewFactor(Terrain terrain, int directions = 16) => throw new NotImplementedException();
    public static Irradiance HorizontalIrradiance(SolarPosition sun, double altitude, InsolationOptions? opts = null) => throw new NotImplementedException();
    public static InsolationResult Insolation(Terrain terrain, double timeMs, InsolationOptions? opts = null) => throw new NotImplementedException();
    public static DailyInsolation DailyInsolation(Terrain terrain, double dayTimeMs, DailyInsolationOptions? opts = null) => throw new NotImplementedException();
}
