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
    public static double FuelAvailabilityMk2(double df) => 1.008 / (1 + 104.9 * FsMath.Exp(-0.9306 * df));

    public static double WetForestC1(double kbdi, double wrf, bool clampW = true)
    {
        double w = clampW ? Units.Clamp(wrf, AvailabilityParams.WrfMin, AvailabilityParams.WrfMax) : wrf;
        return Units.Clamp(0.1 * ((0.0046 * w * w - 0.0079 * w - 0.0175) * kbdi + (-0.9167 * w * w + 1.5833 * w + 13.5)), 0, 1);
    }

    public static double FuelAvailabilityWet(double df, double kbdi, double wrf, bool clampW = true) =>
        FuelAvailabilityMk2(WetForestC1(kbdi, wrf, clampW) * df);

    public static bool WetForestValidated(double wrf) => !(wrf > AvailabilityParams.WrfValidatedMax);

    public static double FaBlendWeight(double tpiSmall, double aspectDeg)
    {
        double aw = double.IsNaN(aspectDeg)
            ? AvailabilityParams.BlendFlatAspectWeight
            : Units.Clamp(0.5 + 0.5 * FsMath.Cos((aspectDeg - AvailabilityParams.BlendAspectDeg) * Units.Deg), 0, 1);
        return Units.Smoothstep(0, AvailabilityParams.BlendTpiM, double.IsFinite(tpiSmall) ? tpiSmall : 0) * aw;
    }

    public static double CellAvailability(MoistureFamily family, double df, double kbdi, double wrf, double blendW = 0)
    {
        switch (family)
        {
            case MoistureFamily.Forest:
                return FuelAvailabilityMk2(df);
            case MoistureFamily.WetForest:
                {
                    double dry = FuelAvailabilityMk2(df);
                    double wet = FuelAvailabilityWet(df, kbdi, wrf);
                    return blendW * dry + (1 - blendW) * wet;
                }
            case MoistureFamily.Pine:
                return FuelAvailabilityWet(df, kbdi, wrf, false);
            case MoistureFamily.Grass:
            case MoistureFamily.Heath:
                return 1;
            default:
                return 0;
        }
    }

    public static double AfdrsAvailability(MoistureFamily family, double df, double kbdi, double wrf)
    {
        double lin = Units.Clamp(0.1 * df, 0, 1);
        switch (family)
        {
            case MoistureFamily.Forest:
                return lin;
            case MoistureFamily.WetForest:
                return Math.Min(FuelAvailabilityWet(df, kbdi, wrf), lin);
            case MoistureFamily.Pine:
                return FuelAvailabilityWet(df, kbdi, wrf, false);
            case MoistureFamily.Grass:
            case MoistureFamily.Heath:
                return 1;
            default:
                return 0;
        }
    }
}
