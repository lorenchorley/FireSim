// src/sim/stats.ts: the statistics of the fire for the picture and the panels.
namespace Fs.Solver.Sim;

public sealed class FireStats
{
    public required double BurntAreaHa { get; set; }
    public required int BurningCells { get; set; }
    public required double PerimeterKm { get; set; }
    public required double MaxRos { get; set; }
    public required double MaxIntensity { get; set; }
    public required double HeadDir { get; set; }
    public required double HeadRos { get; set; }
    public required int HeadIndex { get; set; }
    public required double ConvectiveNumber { get; set; }
    public required int BurntCells { get; set; }
}

public static class Stats
{
    /// <param name="speedNow">The speed with which the edge at a front cell goes on now (<see cref="HeadFire"/>). Null: as in the TypeScript.</param>
    public static FireStats FireStats(FireField field, FireAux aux, double t, Func<int, double>? speedNow = null)
    {
        GridSpec g = field.Grid;
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        float[] tArr = field.ArrivalTime;
        byte[] bs = field.BurnState;
        int n = nx * ny;
        int burnt = 0, edges = 0, burning = 0;
        double maxRos = 0, maxI = 0;
        double lim = t + 1e-6;
        for (int j = 0; j < ny; j++)
        {
            int row = j * nx;
            for (int i = 0; i < nx; i++)
            {
                int k = row + i;
                if (tArr[k] <= lim)
                {
                    burnt++;
                    if (i + 1 < nx && !(tArr[k + 1] <= lim)) edges++;
                    if (j + 1 < ny && !(tArr[k + nx] <= lim)) edges++;
                    if (i > 0 && !(tArr[k - 1] <= lim)) edges++;
                    if (j > 0 && !(tArr[k - nx] <= lim)) edges++;
                }
                if (bs[k] == (byte)BurnState.Burning)
                {
                    burning++;
                    double r = field.Ros[k];
                    if (r > maxRos) maxRos = r;
                    double intensity = field.Intensity[k];
                    if (intensity > maxI) maxI = intensity;
                }
            }
        }
        // Head: freshest part of the front first.
        int[] front = aux.Front;
        int head = -1;
        double headR = -1;
        double win = SimParams.HeadWindowS;
        for (int pass = 0; pass < 2 && head < 0; pass++)
        {
            for (int a = 0; a < front.Length; a++)
            {
                int k = front[a];
                if (k < 0 || k >= n) continue;
                if (pass == 0 && !(t - tArr[k] <= win)) continue;
                double r = field.Ros[k];
                if (r > headR && speedNow is not null && bs[k] != (byte)BurnState.Burning)
                {
                    r = Math.Min(r, speedNow(k));
                    if (!(r > 0)) continue; // the fire has stopped here
                }
                if (r > headR)
                {
                    headR = r;
                    head = k;
                }
            }
        }
        // Convective number: 5-cell window mean over front cells, max over head cells.
        const int hw = SimParams.NcHalfWidth;
        float[] nc = aux.Nc;
        float[] dir = aux.Direction;
        double ncMax = 0;
        for (int a = 0; a < front.Length; a++)
        {
            int k = front[a];
            if (k < 0 || k >= n || !(dir[k] >= SimParams.HeadDirection)) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            double s = 0;
            int c = 0;
            for (int dj = -hw; dj <= hw; dj++)
            {
                int jj = j + dj;
                if (jj < 0 || jj >= ny) continue;
                for (int di = -hw; di <= hw; di++)
                {
                    int ii = i + di;
                    if (ii < 0 || ii >= nx) continue;
                    double v = nc[jj * nx + ii];
                    if (v > 0)
                    {
                        s += v;
                        c++;
                    }
                }
            }
            if (c > 0 && s / c > ncMax) ncMax = s / c;
        }
        double spread = head >= 0 ? field.SpreadDir[head] : double.NaN;
        return new FireStats
        {
            BurntAreaHa = burnt * h * h / 1e4,
            BurningCells = burning,
            PerimeterKm = edges * h * Math.PI / 4 / 1000,
            MaxRos = maxRos,
            MaxIntensity = maxI,
            HeadDir = double.IsFinite(spread) ? spread : 0,
            HeadRos = head >= 0 ? Math.Max(0, headR) : 0,
            HeadIndex = head,
            ConvectiveNumber = ncMax,
            BurntCells = burnt,
        };
    }

    public static double MoistureMean(float[] moisture, FireField field, float[] frontDist, bool hasFire, double radius = SimParams.MoistureMeanRadiusM)
    {
        double s = 0;
        int c = 0;
        byte[] bs = field.BurnState;
        float[] tArr = field.ArrivalTime;
        for (int pass = 0; pass < 2 && c == 0; pass++)
        {
            bool near = pass == 0 && hasFire;
            for (int k = 0; k < moisture.Length; k++)
            {
                if (bs[k] == (byte)BurnState.NonFlammable || tArr[k] < float.PositiveInfinity) continue;
                if (near && !(frontDist[k] <= radius)) continue;
                double m = moisture[k];
                if (!double.IsFinite(m)) continue;
                s += m;
                c++;
            }
            if (!near) break;
        }
        return c > 0 ? s / c : double.NaN;
    }

    public static FuelType DominantFuelType(FuelMap fuel)
    {
        Span<double> counts = stackalloc double[32];
        counts.Clear();
        byte[] t = fuel.Type;
        for (int k = 0; k < t.Length; k++)
            if (t[k] < counts.Length) counts[t[k]]++;
        int best = (int)FuelType.DryForestShrubby;
        double bestN = -1;
        for (int f = 0; f < counts.Length; f++)
        {
            if (f == (int)FuelType.NonFuel || f == (int)FuelType.Water || !(counts[f] > 0)) continue;
            if (counts[f] > bestN)
            {
                bestN = counts[f];
                best = f;
            }
        }
        return (FuelType)best;
    }

    public static void FrontRosBlocks(FireField field, FireAux aux, int b, float[] @out, int bnx)
    {
        Array.Clear(@out);
        int nx = field.Grid.Nx;
        int[] front = aux.Front;
        int n = field.Ros.Length;
        for (int a = 0; a < front.Length; a++)
        {
            int k = front[a];
            if (k < 0 || k >= n) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            int q = j / b * bnx + i / b;
            float r = field.Ros[k];
            if (r > @out[q]) @out[q] = r;
        }
    }

    public static double FrontRosAt(GridSpec grid, float[] blocks, int b, int bnx, int bny, int k)
    {
        int i = k % grid.Nx;
        int j = (k - i) / grid.Nx;
        int bi = i / b;
        int bj = j / b;
        double r = 0;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = bj + dj;
            if (jj < 0 || jj >= bny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = bi + di;
                if (ii < 0 || ii >= bnx) continue;
                double v = blocks[jj * bnx + ii];
                if (v > r) r = v;
            }
        }
        return r;
    }
}
