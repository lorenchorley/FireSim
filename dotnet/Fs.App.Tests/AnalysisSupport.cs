// Fires and air made for the tests of Fs.App.Analysis: exact fields, so that the right answer is known.
using Fs.App.Analysis;

namespace Fs.App.Tests;

internal static class Made
{
    public const double BaseM = 400;
    private const double TopM = 3000;

    public static GridSpec Square(double extent, double cell)
    {
        var n = (int)(extent / cell);
        return new GridSpec { Nx = n, Ny = n, CellSize = cell, X0 = -(n - 1) * cell / 2, Y0 = -(n - 1) * cell / 2, Origin = new LatLon { Lat = -33.7, Lon = 150.3 } };
    }

    /// <summary>Air on 100 m cells: the wind (east, north, up) at (x, y, height above the ground), over a ground (m above the lowest).</summary>
    public static AtmosphereView Air(Func<double, double, double, (double U, double V, double W)> wind, Func<double, double, double>? ground = null,
        double extent = 4000, double cell = 100, double time = 600, AirLayout layout = AirLayout.TerrainFollowing)
    {
        var g = Square(extent, cell);
        var n = g.Nx * g.Ny;
        var levels = Enumerable.Range(0, 20).Select(l => 10f + 30 * l + 3 * l * l).ToArray();
        var air = new AtmosphereView
        {
            Grid = g, Nz = levels.Length, Levels = levels, TerrainHeight = new float[n], Layout = layout, Kind = AtmosphereViewKind.Prognostic, TopM = TopM, BaseM = BaseM, Time = time,
            SurfaceU = new float[n], SurfaceV = new float[n], U = new float[n * levels.Length], V = new float[n * levels.Length], W = new float[n * levels.Length], ThetaAnomaly = [], Smoke = [],
        };
        for (var c = 0; c < n; c++)
        {
            var (x, y) = (g.X0 + c % g.Nx * cell, g.Y0 + c / g.Nx * cell);
            var h = ground?.Invoke(x, y) ?? 0;
            air.TerrainHeight[c] = (float)h;
            (air.SurfaceU[c], air.SurfaceV[c]) = ((float)wind(x, y, 10).U, (float)wind(x, y, 10).V);
            for (var l = 0; l < levels.Length; l++)
            {
                var above = layout == AirLayout.Flat ? levels[l] - h : levels[l] * (1 - h / TopM);
                var (u, v, w) = wind(x, y, above);
                (air.U[l * n + c], air.V[l * n + c], air.W[l * n + c]) = ((float)u, (float)v, (float)w);
            }
        }

        return air;
    }

    /// <summary>A fire by its arrival time (s) at each place; infinity where it never comes. It burns for ten minutes in each cell.</summary>
    public static FireField Fire(Func<double, double, double> arrival, double time, double spreadTo = 90, double extent = 3000, double cell = 30)
    {
        var g = Square(extent, cell);
        var n = g.Nx * g.Ny;
        var fire = new FireField
        {
            Grid = g, ArrivalTime = new float[n], BurnState = new byte[n], Ros = new float[n], Intensity = new float[n], FlameHeight = new float[n],
            SpreadDir = new float[n], Driver = new byte[n], Phase = new byte[n],
        };
        for (var k = 0; k < n; k++)
        {
            var t = arrival(g.X0 + k % g.Nx * cell, g.Y0 + k / g.Nx * cell);
            fire.ArrivalTime[k] = (float)t;
            if (!(t <= time)) continue;
            fire.BurnState[k] = (byte)(time - t < 600 ? BurnState.Burning : BurnState.BurntOut);
            fire.Intensity[k] = 5000;
            fire.SpreadDir[k] = (float)spreadTo;
        }

        return fire;
    }
}
