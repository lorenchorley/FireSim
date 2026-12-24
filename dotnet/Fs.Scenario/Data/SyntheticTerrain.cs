// src/data/syntheticTerrain.ts: deterministic made-up terrain like the sandstone ranges of NSW.
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum SyntheticTerrainKind
{
    [Wire("escarpment")] Escarpment,
    [Wire("gorge")] Gorge,
    [Wire("ridges")] Ridges,
}

public static class SyntheticTerrain
{
    public static double ValueNoise2(double x, double y, int seed) => throw new NotImplementedException();
    public static double Fbm(double x, double y, double wavelength, int octaves, int seed, double gain = 0.5) => throw new NotImplementedException();
    public static float[] SyntheticElevation(GridSpec grid, SyntheticTerrainKind kind = SyntheticTerrainKind.Escarpment, int seed = 1) => throw new NotImplementedException();
    public static string SyntheticSource(SyntheticTerrainKind kind) => throw new NotImplementedException();
}
