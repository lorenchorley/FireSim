// src/core/physics.ts: physical constants, moist air, local time and the stable night layer.
namespace Fs.Solver.Core;

/// <summary>The type of STABLE_NIGHT_PARAMS.</summary>
public sealed class StableNightParams
{
    public required double DThetaMax { get; init; }
    public required double HInv { get; init; }
    public required double TauGrowH { get; init; }
    public required double TauDecayH { get; init; }
    public required (double Lo, double Hi) WindGate { get; init; }
    public required (double Lo, double Hi) CloudGate { get; init; }
    public required double BreakHours { get; init; }
    public required double BreakWetExtraHours { get; init; }
    public required double WetRain24Mm { get; init; }
    public required double SnScaleK { get; init; }
    public required double NewSunriseGapH { get; init; }
}

public static class Physics
{
    public const double G = 9.81;
    public const double CP = 1005;
    public const double RD = 287;
    public const double KappaVk = 0.4;
    public const double SigmaSb = 5.67e-8;
    public const double LV = 2500000;
    public const double Rcp = 0.2857;
    public const double HeatYieldKjPerKg = 18600;
    public const double RhoRef = 1.1;

    /// <summary>STABLE_NIGHT_PARAMS.</summary>
    public static StableNightParams StableNightParams => throw new NotImplementedException();

    public static double Esat(double tC) => throw new NotImplementedException();
    public static double RhFromTd(double tC, double tdC) => throw new NotImplementedException();
    public static double DewPointC(double tC, double rh) => throw new NotImplementedException();
    public static double PressureIsa(double zM) => throw new NotImplementedException();
    public static double Exner(double pHpa) => throw new NotImplementedException();
    public static double Theta(double tC, double pHpa) => throw new NotImplementedException();
    public static double AirDensity(double tC, double pHpa) => throw new NotImplementedException();
    public static double Logistic(double g) => throw new NotImplementedException();
    public static double VpdKpa(double tC, double rh) => throw new NotImplementedException();
    public static double LmstHour(double ms, double lonDeg) => throw new NotImplementedException();
    public static string LocalDate(double ms) => throw new NotImplementedException();
    public static int Season(double ms) => throw new NotImplementedException();
    public static StableNightState InitialStableNight(NightTemplate? template = null) => throw new NotImplementedException();
    public static double StableNightGate(double u10, double cloudPct) => throw new NotImplementedException();
    public static void StableNight(StableNightState s, StableNightInput inp, double dtS) => throw new NotImplementedException();
}
