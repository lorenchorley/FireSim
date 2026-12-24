// src/fuel/hazard.ts: hazard scores, ratings and loads.
namespace Fs.Solver.Fuel;

public enum HazardLayer
{
    [Wire("surface")] Surface,
    [Wire("nearSurface")] NearSurface,
    [Wire("elevated")] Elevated,
    [Wire("bark")] Bark,
}

public enum OfhagRating
{
    [Wire("Low")] Low,
    [Wire("Moderate")] Moderate,
    [Wire("High")] High,
    [Wire("Very High")] VeryHigh,
    [Wire("Extreme")] Extreme,
}

public static class Hazard
{
    public static IReadOnlyList<OfhagRating> OfhagRatings => throw new NotImplementedException();

    public static double FhsFromRating(HazardLayer layer, OfhagRating rating) => throw new NotImplementedException();
    public static double LoadFromFhs(HazardLayer layer, double fhs) => throw new NotImplementedException();
    public static double FhsFromLoad(HazardLayer layer, double load) => throw new NotImplementedException();
    public static double BarkHazardFromLoad(double barkLoad) => throw new NotImplementedException();
    public static double LoadFromLitterDepthMm(double depthMm) => throw new NotImplementedException();
    /// <summary>Null is the TypeScript 'None'.</summary>
    public static OfhagRating? RatingFromFhs(HazardLayer layer, double fhs) => throw new NotImplementedException();
}
