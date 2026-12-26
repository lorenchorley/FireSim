// The Head fire figure after the fire has stopped. Not in the TypeScript, which keeps the last speed on the screen
// (docs/validity, claim C-HEAD-TILE).
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Sim;

/// <summary>Which speed the Head fire figure shows once no cell burns. While one burns, both rules give the same.</summary>
public enum HeadFireRule
{
    /// <summary>The speed with which the edge can go on now, at most the speed with which it came. None when it cannot go on.</summary>
    Moving,
    /// <summary>The speed with which the edge came, for ever. As in the TypeScript: for the comparison with its recordings.</summary>
    AsInTypeScript,
}

public static class HeadFire
{
    /// <summary>
    /// The speed (m/s) with which the edge at the burnt cell <paramref name="k"/> goes on now: the fastest entry into an unburnt
    /// neighbour. 0 when no neighbour can burn now. It reads the fire and changes nothing.
    /// </summary>
    public static double SpeedNow(FireSpreadModel fire, SpreadEnvironment env, FireField field, int k)
    {
        int nx = field.Grid.Nx, ny = field.Grid.Ny;
        int i = k % nx;
        int j = (k - i) / nx;
        double best = 0;
        if (i > 0) best = Math.Max(best, Into(fire, env, field, k - 1));
        if (i < nx - 1) best = Math.Max(best, Into(fire, env, field, k + 1));
        if (j > 0) best = Math.Max(best, Into(fire, env, field, k - nx));
        if (j < ny - 1) best = Math.Max(best, Into(fire, env, field, k + nx));
        return best;
    }

    /// <summary>
    /// The level set's own speed at the unburnt cell <paramref name="q"/>, in the direction in which the edge comes to it. That is not
    /// always the direction in which the edge left the burnt cell: round a corner a fast flank becomes a slow back.
    /// </summary>
    private static double Into(FireSpreadModel fire, SpreadEnvironment env, FireField field, int q)
    {
        if (field.ArrivalTime[q] < float.PositiveInfinity) return 0;
        CellEvaluation e = fire.EvaluateCell(q, env);
        if (!(e.Ros > 0)) return 0;
        LevelSetCore ls = fire.LevelSet;
        double[] phi = ls.Phi;
        int nx = field.Grid.Nx, ny = field.Grid.Ny;
        int i = q % nx;
        int j = (q - i) / nx;
        double p = phi[q];
        double left = i > 0 ? phi[q - 1] : 2 * p - phi[q + 1], right = i < nx - 1 ? phi[q + 1] : 2 * p - phi[q - 1];
        double down = j > 0 ? phi[q - nx] : 2 * p - phi[q + nx], up = j < ny - 1 ? phi[q + nx] : 2 * p - phi[q - nx];
        double vls = FsConv.D(ls.SVls[q]);
        double d = e.HeadDir * Math.PI / 180;
        double ex = FsMath.Sin(d), ey = FsMath.Cos(d);
        // The normal of LevelSetCore: from both sides, or from the side of the fire in a zone of sideways runs.
        double x = vls > 0 ? OneSided(p - left, right - p) : right - left;
        double y = vls > 0 ? OneSided(p - down, up - p) : up - down;
        double g = Math.Sqrt(x * x + y * y);
        (x, y) = g > 1e-6 ? (x / g, y / g) : (ex, ey);
        double r = SpreadMath.OffsetEllipseSpeed(e.RH, e.RB, e.RF, x * ex + y * ey);
        double side = vls * Math.Abs(x * FsConv.D(ls.STx[q]) + y * FsConv.D(ls.STy[q]));
        return Math.Max(r, side) * FsConv.D(ls.SJun[q]);
    }

    private static double OneSided(double before, double after) => before > 0 && before >= -after ? before : after < 0 ? after : 0;
}
