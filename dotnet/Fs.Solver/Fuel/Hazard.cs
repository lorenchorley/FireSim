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
    public static IReadOnlyList<OfhagRating> OfhagRatings { get; } =
        Array.AsReadOnly(new[] { OfhagRating.Low, OfhagRating.Moderate, OfhagRating.High, OfhagRating.VeryHigh, OfhagRating.Extreme });

    // Rating to FHS for surface / near-surface / elevated, and for bark.
    static readonly double[] RatingFhs = [1, 2, 3, 3.5, 4];
    static readonly double[] RatingFhsBark = [0, 1, 2, 3, 4];

    /// <summary>Rating to load (t/ha), indexed by <see cref="HazardLayer"/>.</summary>
    static readonly double[][] RatingLoad =
    [
        [4, 8, 12, 14, 20],
        [1, 2, 3, 3.5, 4],
        [1, 2, 3, 4, 6],
        [0, 1, 2, 5, 7],
    ];

    // Polylines (FHS, load) through (0, 0) and the table points, per layer.
    static readonly (double[] Fhs, double[] Load)[] Poly =
        [Polyline(HazardLayer.Surface), Polyline(HazardLayer.NearSurface), Polyline(HazardLayer.Elevated), Polyline(HazardLayer.Bark)];

    static (double[] Fhs, double[] Load) Polyline(HazardLayer layer)
    {
        double[] fhsPts = layer == HazardLayer.Bark ? RatingFhsBark : RatingFhs;
        double[] loads = RatingLoad[(int)layer];
        var f = new List<double> { 0 };
        var l = new List<double> { 0 };
        for (int r = 0; r < fhsPts.Length; r++)
        {
            // Skip a point equal to the origin (bark "Low").
            if (fhsPts[r] == 0 && loads[r] == 0) continue;
            f.Add(fhsPts[r]);
            l.Add(loads[r]);
        }
        return (f.ToArray(), l.ToArray());
    }

    static double Interp(double[] xs, double[] ys, double x)
    {
        int n = xs.Length;
        if (!(x > xs[0])) return ys[0];
        if (x >= xs[n - 1]) return ys[n - 1];
        int i = 1;
        while (xs[i] < x) i++;
        double t = (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
        return ys[i - 1] + t * (ys[i] - ys[i - 1]);
    }

    public static double FhsFromRating(HazardLayer layer, OfhagRating rating)
    {
        int r = (int)rating;
        if ((uint)r >= (uint)RatingFhs.Length) throw new ArgumentException($"unknown OFHAG rating '{rating}'");
        return layer == HazardLayer.Bark ? RatingFhsBark[r] : RatingFhs[r];
    }

    /// <summary>Load (t/ha) of a layer at hazard score <c>fhs</c> (clamped to 0-4).</summary>
    public static double LoadFromFhs(HazardLayer layer, double fhs)
    {
        var p = Poly[(int)layer];
        double f = fhs < 0 ? 0 : fhs > 4 ? 4 : fhs;
        return Interp(p.Fhs, p.Load, f);
    }

    /// <summary>Hazard score (0-4) of a user-entered load: inverse polyline, or the step table for bark.</summary>
    public static double FhsFromLoad(HazardLayer layer, double load)
    {
        if (layer == HazardLayer.Bark) return BarkHazardFromLoad(load);
        if (!(load > 0)) return 0;
        var p = Poly[(int)layer];
        return Interp(p.Load, p.Fhs, load);
    }

    public static double BarkHazardFromLoad(double barkLoad)
    {
        if (!(barkLoad > 0)) return 0;
        if (barkLoad <= 1) return 1;
        if (barkLoad <= 2) return 2;
        if (barkLoad <= 5) return 3;
        return 4;
    }

    /// <summary>Litter load from measured litter depth: 0.4 t/ha per mm.</summary>
    public static double LoadFromLitterDepthMm(double depthMm) => 0.4 * Math.Max(0, depthMm);

    /// <summary>Nearest OFHAG rating of a hazard score. Null is the TypeScript 'None'.</summary>
    public static OfhagRating? RatingFromFhs(HazardLayer layer, double fhs)
    {
        double[] pts = layer == HazardLayer.Bark ? RatingFhsBark : RatingFhs;
        if (layer != HazardLayer.Bark && fhs < 0.5) return null;
        int best = 0;
        for (int r = 1; r < pts.Length; r++) if (Math.Abs(pts[r] - fhs) < Math.Abs(pts[best] - fhs)) best = r;
        return OfhagRatings[best];
    }
}
