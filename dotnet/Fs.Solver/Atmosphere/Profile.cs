// src/atmosphere/profile.ts: the background vertical profile of wind, temperature and humidity.
namespace Fs.Solver.Atmosphere;

public sealed class BackgroundProfile
{
    public required double Time { get; set; }
    public required double Zgp { get; set; }
    public required UpperAirSource Source { get; set; }
    public required bool Synthetic { get; set; }
    public required double SunElevation { get; set; }
    public required double[] Wz { get; set; }
    public required double[] Ws { get; set; }
    public required double[] Wu { get; set; }
    public required double[] Wv { get; set; }
    public required double U10 { get; set; }
    public required double V10 { get; set; }
    public required double[] Tz { get; set; }
    public required double[] Th { get; set; }
    public required double[] Thd { get; set; }
    public required double[] Qv { get; set; }
    public required double PSfc { get; set; }
    public required double T2 { get; set; }
    public required double Td2 { get; set; }
    public required double MixedLayer { get; set; }
    public required double NSquared { get; set; }
    public required double Froude { get; set; }
    public required double FroudeU { get; set; }
}

public sealed class KappaTable
{
    public required float[] Mag { get; set; }
    public required float[] Re { get; set; }
    public required float[] Im { get; set; }
}

public static class Profile
{
    public static double PressureAt(BackgroundProfile p, double z) => throw new NotImplementedException();
    public static BackgroundProfile BuildProfile(WeatherHour w, WeatherSeries series, double zDomainMin, double relief) => throw new NotImplementedException();
    public static void ProfileWind(BackgroundProfile p, double zAgl, double[] @out) => throw new NotImplementedException();
    public static void ProfileWind(BackgroundProfile p, double zAgl, float[] @out) => throw new NotImplementedException();
    public static double ThetaRaw(BackgroundProfile p, double zAsl) => throw new NotImplementedException();
    public static double ThetaEnv(BackgroundProfile p, double zAsl) => throw new NotImplementedException();
    public static double MixingRatioAt(BackgroundProfile p, double zAsl) => throw new NotImplementedException();
    public static double DThetaEnvDz(BackgroundProfile p, double zAsl, double dz = 10) => throw new NotImplementedException();
    public static double TempAt(BackgroundProfile p, double zAsl) => throw new NotImplementedException();
    public static double NSquaredBetween(BackgroundProfile p, double z0, double z1) => throw new NotImplementedException();
    public static double LogLawKappa(double z) => throw new NotImplementedException();
    public static KappaTable KappaTable(BackgroundProfile p, double[] levelZ, double zMax = 400) => throw new NotImplementedException();
    public static double KappaLookup(float[] tab, double z) => throw new NotImplementedException();
    public static double AlphaVRatio(BackgroundProfile p) => throw new NotImplementedException();
}
