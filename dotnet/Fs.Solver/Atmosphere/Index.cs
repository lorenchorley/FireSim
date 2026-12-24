// src/atmosphere/index.ts: createAtmosphere, the atmosphere of a quality tier. The rest of index.ts only re-exports.
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public sealed partial class Atmosphere
{
    public static AtmosBase CreateAtmosphere(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        => throw new NotImplementedException();
}
