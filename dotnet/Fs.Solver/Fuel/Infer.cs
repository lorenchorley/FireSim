// src/fuel/infer.ts: fuel types inferred from terrain and canopy where no vegetation map exists.
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class CanopyInput
{
    public required float[] Height { get; set; }
    public required float[] Cover { get; set; }
    public byte[]? Valid { get; set; }
}

public static class Infer
{
    /// <summary>Aspect is the downhill azimuth; NaN on flat cells gives false.</summary>
    public static bool SouthernAspect(double a) => a > 90 && a < 270;

    /// <summary>A FuelType for every cell from terrain and canopy; cells with mask 0 stay NonFuel.</summary>
    public static byte[] InferFuelTypes(Terrain terrain, CanopyInput? canopy = null, byte[]? mask = null, Action<FuelParams>? @params = null)
    {
        FuelParams P = FuelParams.ResolveFuelParams(@params);
        int n = terrain.Elevation.Length;
        var @out = new byte[n];
        float[] z = terrain.Elevation;
        float[] s = terrain.SlopeDeg;
        float[] asp = terrain.AspectDeg;
        byte[] lf = terrain.Landform;
        float[]? cliff = terrain.CliffFraction;
        float[]? H = canopy?.Height;
        float[]? C = canopy?.Cover;
        byte[]? V = canopy?.Valid;
        for (int k = 0; k < n; k++)
        {
            if (mask != null && mask[k] == 0) continue;
            @out[k] = (byte)InferCell(z[k], s[k], asp[k], lf[k], cliff != null ? cliff[k] : 0,
                H != null && C != null && (V == null || V[k] == 1) ? H[k] : JsRules.NaN, C != null ? C[k] : JsRules.NaN, P);
        }
        return @out;
    }

    /// <summary>One cell; h and c are NaN when there is no valid canopy value.</summary>
    public static FuelType InferCell(double z, double slope, double aspect, int landform, double cliffFraction, double h, double c, FuelParams P)
    {
        if (cliffFraction >= P.InferCliffFraction || slope >= P.InferCliffSlopeDeg) return FuelType.NonFuel;
        bool alpine = z > P.InferAlpineTreelineM;
        if (double.IsFinite(h) && double.IsFinite(c))
        {
            if (c < P.InferCoverOpen) return h < P.InferHeightShrubM ? FuelType.Grassland : FuelType.GrassyWoodland;
            if (h < P.InferHeightTreeM) return alpine ? FuelType.AlpineHeathGrass : FuelType.Heath;
            if (c < P.InferCoverForest) return alpine ? FuelType.SnowGumWoodland : FuelType.GrassyWoodland;
            if (alpine) return FuelType.SnowGumWoodland;
            bool low = landform == (int)Landform.Gully || landform == (int)Landform.ValleyFloor || landform == (int)Landform.LowerSlope;
            if (low && SouthernAspect(aspect) && h >= P.InferHeightWetForestM) return FuelType.WetForest;
            return FuelType.DryForestShrubby;
        }
        if (z > P.InferAlpineHeathM) return FuelType.AlpineHeathGrass;
        if (alpine) return FuelType.SnowGumWoodland;
        if ((landform == (int)Landform.Gully || landform == (int)Landform.ValleyFloor) && slope < P.InferWetGullyMaxSlopeDeg && SouthernAspect(aspect))
            return FuelType.WetForest;
        return FuelType.DryForestShrubby;
    }
}
