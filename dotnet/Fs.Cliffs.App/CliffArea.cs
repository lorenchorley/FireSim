// The area of a run as this part needs it: its 10 m ground, the name under which its surface is kept, and the arrays for the map.
using System.Globalization;
using System.Runtime.InteropServices;
using Fs.Map;
using Fs.Solver.Core;

namespace Fs.Cliffs.App;

public static class CliffArea
{
    /// <summary>The same for every run of the same ground, whatever the day, weather or fire.</summary>
    public static string Key(GridSpec g) =>
        string.Create(CultureInfo.InvariantCulture, $"area-{g.Origin.Lat:0.00000}-{g.Origin.Lon:0.00000}-{g.Nx}x{g.Ny}-{g.CellSize:0.##}m");

    /// <summary>The 10 m ground of the run, or null when it has none: then there are no cliffs to make.</summary>
    public static SiteTerrain? Terrain(ScenarioData scenario)
    {
        if (scenario.TerrainHiRes is not { } hi) return null;
        var g = hi.Grid;
        return new SiteTerrain(Key(g), new TerrainGrid(g.Nx, g.Ny, g.CellSize, g.X0, g.Y0, new GeoPoint(g.Origin.Lat, g.Origin.Lon)), hi.Elevation);
    }

    /// <summary>For the map. The file must have been made or read against this terrain.</summary>
    public static CliffArrays Arrays(CliffFile file, SiteTerrain terrain)
    {
        var m = file.Mesh;
        var under = new float[m.VertexCount];
        for (var v = 0; v < under.Length; v++)
            if (m.RimWeight[v] > 0)
                under[v] = (float)terrain.Height(m.Positions[v * 3], m.Positions[v * 3 + 1]);
        var g = terrain.Grid;
        return new(new(g.Nx, g.Ny, g.CellSize, g.X0, g.Y0),
            MemoryMarshal.AsBytes(m.Cells.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(m.Positions.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(m.Sure.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(m.Kind.AsSpan()).ToArray(),
            m.RimWeight,
            MemoryMarshal.AsBytes(m.Triangles.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(under.AsSpan()).ToArray());
    }
}
