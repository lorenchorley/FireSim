// The area of a run as this part needs it: its 10 m ground, the name under which its surface is kept, and the photo's marks for the map.
using System.Globalization;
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

    /// <summary>For the map: the pictures of a photo's marks and the camera they are seen with.</summary>
    public static CliffPaint Paint(WallPaint p)
    {
        var c = p.Camera;
        double[] camera = [.. ((Vec3[])[c.Position, c.Right, c.Down, c.Forward]).SelectMany(v => (double[])[v.X, v.Y, v.Z])];
        return new(camera, c.FocalPx, c.Width, c.Height, p.Marks, p.Depth, p.DepthWidth, p.DepthHeight, p.Relief);
    }
}
