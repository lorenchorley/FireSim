// makeGridSpec and cellAt of src/core/grid.ts for the demo engine, until the solver's Grid is ported (it throws today).
namespace Fs.App.Core;

public static class Grids
{
    public static GridSpec MakeGridSpec(LatLon origin, double extentM, double cellSize)
    {
        var n = (int)Math.Max(2, Math.Floor(extentM / cellSize + 0.5));
        var half = (n - 1) * cellSize / 2;
        return new GridSpec { Nx = n, Ny = n, CellSize = cellSize, X0 = -half, Y0 = -half, Origin = origin };
    }

    /// <summary>Nearest cell index for a local point, or -1 outside the grid.</summary>
    public static int CellAt(GridSpec g, double x, double y)
    {
        var i = (int)Math.Floor((x - g.X0) / g.CellSize + 0.5);
        var j = (int)Math.Floor((y - g.Y0) / g.CellSize + 0.5);
        return i >= 0 && j >= 0 && i < g.Nx && j < g.Ny ? j * g.Nx + i : -1;
    }
}
