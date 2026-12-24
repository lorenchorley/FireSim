// src/fuel/svtm.ts: the NSW vegetation map (SVTM) to fuel classes.
using System.Text.Json;

namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class VegetationRaster
{
    public required byte[] ClassId { get; set; }
    public required byte[] MinorityWet { get; set; }
}

public static class Svtm
{
    public const string SvtmSource = "SVTM C2.0 via NSW DCCEEW (CC BY 4.0)";

    public static int SvtmToClass(string vegForm, string vegClass, double elevationM) => throw new NotImplementedException();
    public static List<VegetationRecord> ParseVegetation(JsonElement geojson) => throw new NotImplementedException();
    public static VegetationRaster RasteriseVegetation(GridSpec grid, IReadOnlyList<VegetationRecord> recs, Terrain terrain) => throw new NotImplementedException();
}
