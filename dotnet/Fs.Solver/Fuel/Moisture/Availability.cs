// src/fuel/moisture/availability.ts: how much of the fine fuel is available to burn.
namespace Fs.Solver.Fuel.Moisture;

/// <summary>AVAILABILITY_PARAMS.</summary>
public static class AvailabilityParams
{
    public const double BlendTpiM = 30;
    public const double BlendAspectDeg = 315;
    public const double BlendFlatAspectWeight = 0.5;
    public const double WrfMin = 3;
    public const double WrfMax = 6;
    public const double WrfValidatedMax = 5;
}

public static class Availability
{
    public static double FuelAvailabilityMk2(double df) => throw new NotImplementedException();
    public static double WetForestC1(double kbdi, double wrf, bool clampW = true) => throw new NotImplementedException();
    public static double FuelAvailabilityWet(double df, double kbdi, double wrf, bool clampW = true) => throw new NotImplementedException();
    public static bool WetForestValidated(double wrf) => throw new NotImplementedException();
    public static double FaBlendWeight(double tpiSmall, double aspectDeg) => throw new NotImplementedException();
    public static double CellAvailability(MoistureFamily family, double df, double kbdi, double wrf, double blendW = 0) => throw new NotImplementedException();
    public static double AfdrsAvailability(MoistureFamily family, double df, double kbdi, double wrf) => throw new NotImplementedException();
}
