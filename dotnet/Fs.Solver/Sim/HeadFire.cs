// The Head fire figure after the fire has stopped. Not in the TypeScript, which keeps the last speed on the screen
// (docs/validity, claim C-HEAD-TILE).
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Sim;

/// <summary>Which speed the Head fire figure may show for a part of the edge that no longer burns.</summary>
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
    /// The speed (m/s) with which the edge at the burnt cell <paramref name="k"/> goes on now: that of the fastest unburnt neighbour, in
    /// the direction of the edge. 0 when no neighbour can burn now. It reads the fire and changes nothing.
    /// </summary>
    public static double SpeedNow(FireSpreadModel fire, SpreadEnvironment env, FireField field, FireAux aux, int k)
    {
        int nx = field.Grid.Nx, ny = field.Grid.Ny;
        int i = k % nx;
        int j = (k - i) / nx;
        double best = 0;
        if (i > 0) best = Math.Max(best, Into(k - 1));
        if (i < nx - 1) best = Math.Max(best, Into(k + 1));
        if (j > 0) best = Math.Max(best, Into(k - nx));
        if (j < ny - 1) best = Math.Max(best, Into(k + nx));
        return best;

        double Into(int q)
        {
            if (field.ArrivalTime[q] < float.PositiveInfinity) return 0;
            CellEvaluation e = fire.EvaluateCell(q, env);
            if (!(e.RH > 0)) return e.Ros;
            // Two edges that meet, or a lee slope: the rate is above that of the ellipse and is taken in every direction.
            if (e.Ros > e.RH) return e.Ros;
            double d = e.HeadDir * Math.PI / 180;
            double along = aux.FrontNormalX[k] * FsMath.Sin(d) + aux.FrontNormalY[k] * FsMath.Cos(d);
            double a = 0.5 * (e.RH + e.RB);
            double c = 0.5 * (e.RH - e.RB);
            double across = Math.Max(0, 1 - along * along);
            return Math.Min(e.Ros, Math.Max(0, c * along + Math.Sqrt(a * a * along * along + e.RF * e.RF * across)));
        }
    }
}
