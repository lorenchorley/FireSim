// src/sim/fireWindPublish.ts: the wind that drives the fire, as a raster for the picture. A pure read of the engine's arrays.
namespace Fs.Solver.Sim;

public static class FireWindPublish
{
    const double PerMs = 1 / FireWind.FireWindQuantum;
    const double QMax = 32767;

    public static FireWindRaster PublishFireWind(GridSpec g, float[] u, float[] v, double time)
    {
        int k = FireWind.FireWindBlock(g.CellSize);
        GridSpec grid = FireWind.FireWindGrid(g, k);
        int nx = g.Nx, ny = g.Ny;
        int bx = grid.Nx, by = grid.Ny;
        var qu = new short[bx * by];
        var qv = new short[bx * by];
        int o = 0;
        for (int bj = 0; bj < by; bj++)
        {
            int j0 = bj * k;
            int j1 = Math.Min(ny, j0 + k);
            for (int bi = 0; bi < bx; bi++, o++)
            {
                int i0 = bi * k;
                int i1 = Math.Min(nx, i0 + k);
                double su = 0, sv = 0;
                for (int j = j0; j < j1; j++)
                {
                    int row = j * nx;
                    for (int i = i0; i < i1; i++)
                    {
                        su += u[row + i];
                        sv += v[row + i];
                    }
                }
                int n = (i1 - i0) * (j1 - j0);
                qu[o] = Quantise(su / n);
                qv[o] = Quantise(sv / n);
            }
        }
        return new FireWindRaster { Grid = grid, U = qu, V = qv, Block = k, Time = time };
    }

    static short Quantise(double mean)
    {
        if (!double.IsFinite(mean)) return 0;
        double q = FsConv.Round(mean * PerMs);
        return FsConv.ToInt16(q > QMax ? QMax : q < -QMax ? -QMax : q);
    }
}
