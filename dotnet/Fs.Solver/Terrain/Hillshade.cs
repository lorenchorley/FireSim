// src/terrain/hillshade.ts: hillshade of the terrain.
namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public enum HillshadeWeighting
{
    [Wire("aspect")] Aspect,
    [Wire("equal")] Equal,
}

public sealed class MultiHillshadeOptions
{
    public double[]? Azimuths { get; set; }
    public double? Elevation { get; set; }
    public double? ZFactor { get; set; }
    public HillshadeWeighting? Weighting { get; set; }
}

public static class Hillshades
{
    public static float[] Hillshade(Terrain terrain, double azimuth = 315, double elevation = 45, double zFactor = 1) => throw new NotImplementedException();
    public static float[] MultiHillshade(Terrain terrain, MultiHillshadeOptions? opts = null) => throw new NotImplementedException();
}
