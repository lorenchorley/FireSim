// src/fire/terrainFeatures.ts: drainage, gullies, saddles, ridges, cliffs and crests of the terrain.
// The functions are statics of TerrainFeaturesExt (a class named TerrainFeatures would hide Core.TerrainFeatures).
using System.Diagnostics.CodeAnalysis;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fire;

using Terrain = Fs.Solver.Core.Terrain;

public static class TerrainFeatureParams
{
    public const double DrainageMinAreaM2 = 50000;
    public const double FillEpsilonM = 0.0001;
    public const double AxisHalfSpanM = 90;
    public const double SlopeScaleM = 30;
    public const double PathFlatDeg = 4;
    public const double PathWindowM = 90;

    public static class Trench
    {
        public const double StepM = 10, HalfWidthM = 150, SlopeLoDeg = 10, SlopeSpanDeg = 10, RiseLoM = 10, RiseSpanM = 20, WallInfluenceM = 60, BaseMinT = 0.3;
    }

    public static class Saddle
    {
        public const double MaxSlopeDeg = 10, MinRelPos = 0.6, MinCurvatureFactor = 2;
    }

    public static class Ridge
    {
        public const double MinRelPos = 0.9;
    }

    public static class Cliff
    {
        public const double MinFraction = 0.3, P90SlopeDeg = 60, SubCellCliffDeg = 60;
    }

    public static class NarrowValley
    {
        public const double MaxFloorWidthM = 200, MinWallSlopeDeg = 15, SearchM = 300, FootRiseM = 10;
    }

    public static class Crest
    {
        public const double StepM = 30, MaxDistM = 600, SectorDeg = 22.5;
    }
}

public sealed class TerrainFeaturesData
{
    public required float[] FlowAcc { get; set; }
    public required byte[] Drainage { get; set; }
    public required float[] Trench { get; set; }
    public required float[] GullyAxis { get; set; }
    public required int[] GullyBase { get; set; }
    public required byte[] Saddle { get; set; }
    public required byte[] Ridge { get; set; }
    public required byte[] Cliff { get; set; }
    public float[]? Rock { get; set; }
    public byte[]? Chute { get; set; }
    public required byte[] NarrowValley { get; set; }
    public required float[] Slope30 { get; set; }
    public required float[] ValleyDrop { get; set; }
    public required float[] CrestRise { get; set; }
    public required float[] CrestDist { get; set; }
    public required int[] Receiver { get; set; }
    public required int[] Ascent { get; set; }
}

/// <summary>The crest answers of one wind sector.</summary>
public sealed class CrestSectorMaps
{
    public required double SectorFromDeg { get; set; }
    public required float[] D { get; set; }
    public required float[] ZCrest { get; set; }
    public required float[] Relief { get; set; }
    public required int[] KCrest { get; set; }
}

public sealed class TerrainFeaturesExt : TerrainFeatures
{
    const double Deg = Math.PI / 180;
    const double Rad = 180 / Math.PI;

    public required int[] Receiver { get; init; }
    public required int[] Ascent { get; init; }

    GridSpec _grid = null!;
    float[] _z = null!;
    float[] _hav = null!;
    // Current-sector crest cache: kCrest -2 = not computed, -1 = none. The sector is NaN for a NaN wind direction.
    double _sector = -1;
    float[]? _cD;
    float[]? _cZ;
    float[]? _cRel;
    int[]? _cK;
    bool _complete;

    public TerrainFeaturesExt()
    {
    }

    [SetsRequiredMembers]
    TerrainFeaturesExt(TerrainFeaturesData d, Terrain terrain, TerrainDerived derived)
    {
        FlowAcc = d.FlowAcc;
        Drainage = d.Drainage;
        Trench = d.Trench;
        GullyAxis = d.GullyAxis;
        GullyBase = d.GullyBase;
        Saddle = d.Saddle;
        Ridge = d.Ridge;
        Cliff = d.Cliff;
        NarrowValley = d.NarrowValley;
        Slope30 = d.Slope30;
        ValleyDrop = d.ValleyDrop;
        CrestRise = d.CrestRise;
        CrestDist = d.CrestDist;
        Receiver = d.Receiver;
        Ascent = d.Ascent;
        _grid = terrain.Grid;
        _z = terrain.Elevation;
        _hav = derived.HeightAboveValley;
        Crest = CrestOf;
    }

    /// <summary>Plain arrays of the features.</summary>
    public TerrainFeaturesData Data() => new()
    {
        FlowAcc = FlowAcc,
        Drainage = Drainage,
        Trench = Trench,
        GullyAxis = GullyAxis,
        GullyBase = GullyBase,
        Saddle = Saddle,
        Ridge = Ridge,
        Cliff = Cliff,
        NarrowValley = NarrowValley,
        Slope30 = Slope30,
        ValleyDrop = ValleyDrop,
        CrestRise = CrestRise,
        CrestDist = CrestDist,
        Receiver = Receiver,
        Ascent = Ascent,
    };

    double UseSector(double windFromDeg)
    {
        double w = TerrainFeatureParams.Crest.SectorDeg;
        double nSec = FsConv.Round(360 / w);
        double s = FsConv.Round(Wrap360(windFromDeg) / w) % nSec;
        if (s != _sector || _cK == null)
        {
            int n = _grid.Nx * _grid.Ny;
            if (_cK == null)
            {
                _cD = new float[n];
                _cZ = new float[n];
                _cRel = new float[n];
                _cK = new int[n];
            }
            Array.Fill(_cK, -2);
            _sector = s;
            _complete = false;
        }
        return s * w;
    }

    /// <summary>Raw march for one cell and direction (no cache).</summary>
    int Search(int k, double fromDeg)
    {
        GridSpec g = _grid;
        float[] z = _z;
        int nx = g.Nx;
        int i = k % nx;
        int j = (k - i) / nx;
        double x0 = g.X0 + i * g.CellSize;
        double y0 = g.Y0 + j * g.CellSize;
        double ux = FsMath.Sin(fromDeg * Deg);
        double uy = FsMath.Cos(fromDeg * Deg);
        double zk = z[k];
        double step = TerrainFeatureParams.Crest.StepM;
        double nMax = Math.Floor(TerrainFeatureParams.Crest.MaxDistM / step + 1e-9);
        byte[] ridge = Ridge;
        for (int s = 1; s <= nMax; s++)
        {
            double d = s * step;
            double x = x0 + d * ux;
            double y = y0 + d * uy;
            double ci = FsConv.Round((x - g.X0) / g.CellSize);
            double cj = FsConv.Round((y - g.Y0) / g.CellSize);
            if (ci < 0 || cj < 0 || ci >= nx || cj >= g.Ny) return -1;
            // A NaN direction indexes nothing in the TypeScript.
            if (double.IsNaN(ci) || double.IsNaN(cj)) continue;
            int c = FsConv.ToInt32(cj) * nx + FsConv.ToInt32(ci);
            if (ridge[c] == 0 || !(z[c] > zk)) continue;
            double zHere = ZAt(g, z, x, y);
            double zNext = ZAt(g, z, x + step * ux, y + step * uy);
            if (!double.IsFinite(zNext)) return -1; // cannot confirm the break of slope beyond the domain edge
            if (zNext < zHere)
            {
                _cD![k] = (float)d;
                return c;
            }
        }
        return -1;
    }

    /// <summary>Allocation-free crest search: fills <c>out</c> and returns true, or returns false when there is no crest.</summary>
    public bool CrestInto(int k, double windFromDeg, CrestInfo @out)
    {
        double from = UseSector(windFromDeg);
        int[] cK = _cK!;
        int kc = cK[k];
        if (kc == -2)
        {
            kc = Search(k, from);
            cK[k] = kc;
            if (kc >= 0)
            {
                double zc = _z[kc];
                _cZ![k] = (float)zc;
                _cRel![k] = (float)(zc - ((double)_z[k] - _hav[k]));
            }
        }
        if (kc < 0) return false;
        @out.D = _cD![k];
        @out.ZCrest = _cZ![k];
        @out.Relief = _cRel![k];
        @out.KCrest = kc;
        return true;
    }

    static CrestInfo NewCrest() => new() { D = 0, ZCrest = 0, Relief = 0, KCrest = -1 };

    CrestInfo? CrestOf(int k, double windFromDeg)
    {
        CrestInfo o = NewCrest();
        return CrestInto(k, windFromDeg, o) ? o : null;
    }

    /// <summary>Crest arrays of the whole grid for the sector of <c>windFromDeg</c>: the live sector cache.</summary>
    public CrestSectorMaps CrestSector(double windFromDeg)
    {
        double from = UseSector(windFromDeg);
        if (!_complete)
        {
            int n = _grid.Nx * _grid.Ny;
            CrestInfo tmp = NewCrest();
            for (int k = 0; k < n; k++) if (_cK![k] == -2) CrestInto(k, from, tmp);
            _complete = true;
        }
        return new CrestSectorMaps { SectorFromDeg = from, D = _cD!, ZCrest = _cZ!, Relief = _cRel!, KCrest = _cK! };
    }

    // ── Small helpers ──

    static readonly int[] DI = [1, 1, 0, -1, -1, -1, 0, 1];
    static readonly int[] DJ = [0, 1, 1, 1, 0, -1, -1, -1];
    const double Sqrt2 = 1.4142135623730951;
    static readonly double[] Dist = [1, Sqrt2, 1, Sqrt2, 1, Sqrt2, 1, Sqrt2];

    static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    static double Wrap360(double d) => ((d % 360) + 360) % 360;

    /// <summary>Min-heap of cell indices keyed by elevation (Priority-Flood). Equal keys pop in the order the sift gives.</summary>
    sealed class MinHeap(int cap)
    {
        readonly double[] _keys = new double[cap];
        readonly int[] _vals = new int[cap];
        public int Size;

        public void Push(int v, double key)
        {
            double[] keys = _keys;
            int[] vals = _vals;
            int i = Size++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (keys[p] <= key) break;
                keys[i] = keys[p];
                vals[i] = vals[p];
                i = p;
            }
            keys[i] = key;
            vals[i] = v;
        }

        public int Pop()
        {
            double[] keys = _keys;
            int[] vals = _vals;
            int top = vals[0];
            int n = --Size;
            double lk = keys[n];
            int lv = vals[n];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= n) break;
                if (c + 1 < n && keys[c + 1] < keys[c]) c++;
                if (keys[c] >= lk) break;
                keys[i] = keys[c];
                vals[i] = vals[c];
                i = c;
            }
            keys[i] = lk;
            vals[i] = lv;
            return top;
        }
    }

    /// <summary>Bilinear elevation at local (x, y), NaN outside the grid.</summary>
    static double ZAt(GridSpec g, float[] z, double x, double y)
    {
        double fx = (x - g.X0) / g.CellSize;
        double fy = (y - g.Y0) / g.CellSize;
        if (!(fx >= 0 && fy >= 0 && fx <= g.Nx - 1 && fy <= g.Ny - 1)) return JsRules.NaN;
        int i0 = FsConv.ToInt32(Math.Floor(fx));
        int j0 = FsConv.ToInt32(Math.Floor(fy));
        if (i0 > g.Nx - 2) i0 = g.Nx - 2;
        if (j0 > g.Ny - 2) j0 = g.Ny - 2;
        double tx = fx - i0;
        double ty = fy - j0;
        int k = j0 * g.Nx + i0;
        return (z[k] * (1 - tx) + z[k + 1] * tx) * (1 - ty) + (z[k + g.Nx] * (1 - tx) + z[k + g.Nx + 1] * tx) * ty;
    }

    // ── Flow: Priority-Flood + epsilon, D8 receivers, accumulation ──

    /// <summary>Priority-Flood + epsilon depression filling (every interior cell drains to the edge).</summary>
    public static double[] PriorityFloodFill(GridSpec g, float[] z, double eps = TerrainFeatureParams.FillEpsilonM)
    {
        int n = g.Nx * g.Ny;
        var zf = new double[n];
        for (int k = 0; k < n; k++) zf[k] = float.IsFinite(z[k]) ? z[k] : -1e9;
        return Flood(g, zf, eps);
    }

    public static double[] PriorityFloodFill(GridSpec g, double[] z, double eps = TerrainFeatureParams.FillEpsilonM)
    {
        int n = g.Nx * g.Ny;
        var zf = new double[n];
        for (int k = 0; k < n; k++) zf[k] = double.IsFinite(z[k]) ? z[k] : -1e9;
        return Flood(g, zf, eps);
    }

    static double[] Flood(GridSpec g, double[] zf, double eps)
    {
        int nx = g.Nx, ny = g.Ny;
        int n = nx * ny;
        var closed = new byte[n];
        var heap = new MinHeap(n);
        var pit = new int[n];
        int pitHead = 0;
        int pitTail = 0;
        void Seed(int k)
        {
            if (closed[k] == 0)
            {
                closed[k] = 1;
                heap.Push(k, zf[k]);
            }
        }
        for (int i = 0; i < nx; i++)
        {
            Seed(i);
            if (ny > 1) Seed((ny - 1) * nx + i);
        }
        for (int j = 1; j < ny - 1; j++)
        {
            Seed(j * nx);
            if (nx > 1) Seed(j * nx + (nx - 1));
        }
        while (heap.Size > 0 || pitHead < pitTail)
        {
            int c = pitHead < pitTail ? pit[pitHead++] : heap.Pop();
            int ci = c % nx;
            int cj = (c - ci) / nx;
            double zc = zf[c];
            for (int d = 0; d < 8; d++)
            {
                int i = ci + DI[d];
                int j = cj + DJ[d];
                if (i < 0 || j < 0 || i >= nx || j >= ny) continue;
                int k = j * nx + i;
                if (closed[k] != 0) continue;
                closed[k] = 1;
                if (zf[k] <= zc + eps)
                {
                    zf[k] = zc + eps;
                    pit[pitTail++] = k;
                }
                else heap.Push(k, zf[k]);
            }
        }
        return zf;
    }

    /// <summary>D8 steepest-descent receivers on a (filled) surface; -1 where no neighbour is lower.</summary>
    public static int[] D8Receivers(GridSpec g, float[] zf)
    {
        var wide = new double[zf.Length];
        for (int k = 0; k < zf.Length; k++) wide[k] = zf[k];
        return D8Receivers(g, wide);
    }

    public static int[] D8Receivers(GridSpec g, double[] zf)
    {
        int nx = g.Nx, ny = g.Ny;
        var recv = new int[nx * ny];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                double zc = zf[c];
                int best = -1;
                double bestS = 0;
                for (int d = 0; d < 8; d++)
                {
                    int ii = i + DI[d];
                    int jj = j + DJ[d];
                    if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                    int k = jj * nx + ii;
                    double s = (zc - zf[k]) / Dist[d];
                    if (s > bestS)
                    {
                        bestS = s;
                        best = k;
                    }
                }
                recv[c] = best;
            }
        }
        return recv;
    }

    /// <summary>Upslope area (m2), the processing order (upstream first) and the main-stem donor of each cell.</summary>
    public static (float[] Acc, int[] Order, int[] MainDonor) FlowAccumulation(GridSpec g, int[] recv)
    {
        int n = g.Nx * g.Ny;
        double area = g.CellSize * g.CellSize;
        var indeg = new int[n];
        for (int k = 0; k < n; k++) if (recv[k] >= 0) indeg[recv[k]]++;
        var acc = new double[n];
        Array.Fill(acc, area);
        var order = new int[n];
        var mainDonor = new int[n];
        Array.Fill(mainDonor, -1);
        var bestAcc = new double[n];
        int head = 0;
        int tail = 0;
        for (int k = 0; k < n; k++) if (indeg[k] == 0) order[tail++] = k;
        while (head < tail)
        {
            int c = order[head++];
            int r = recv[c];
            if (r < 0) continue;
            acc[r] += acc[c];
            if (acc[c] > bestAcc[r])
            {
                bestAcc[r] = acc[c];
                mainDonor[r] = c;
            }
            if (--indeg[r] == 0) order[tail++] = r;
        }
        var acc32 = new float[n];
        for (int k = 0; k < n; k++) acc32[k] = (float)acc[k];
        return (acc32, order, mainDonor);
    }

    // ── Paths: valley floor below (D8 descent) and crest above (steepest ascent) ──

    /// <summary>Steepest-ascent neighbour on the DEM (-1 at local maxima and on exactly level ground).</summary>
    static int[] AscentPointers(GridSpec g, float[] z)
    {
        int nx = g.Nx, ny = g.Ny;
        var up = new int[nx * ny];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                double zc = z[c];
                int best = -1;
                double bestS = 0;
                for (int d = 0; d < 8; d++)
                {
                    int ii = i + DI[d];
                    int jj = j + DJ[d];
                    if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                    int k = jj * nx + ii;
                    double s = (z[k] - zc) / Dist[d];
                    if (s > bestS)
                    {
                        bestS = s;
                        best = k;
                    }
                }
                up[c] = best;
            }
        }
        return up;
    }

    /// <summary>Horizontal distance (m) between neighbouring (or equal) cells a and b.</summary>
    static double StepDist(int nx, double h, int a, int b)
    {
        int di = Math.Abs((a % nx) - (b % nx));
        int dj = Math.Abs(a / nx - b / nx);
        return di + dj == 2 ? h * Sqrt2 : h * (di + dj);
    }

    /// <summary>
    /// Follow <c>next</c> from every cell to an end cell (no pointer, or too flat over the next window). Returns the end cell and the
    /// path length. <c>sign</c> is -1 for descent, +1 for ascent.
    /// </summary>
    static (int[] End, float[] Dist) PathEnds(GridSpec g, float[] z, int[] next, int sign)
    {
        int nx = g.Nx;
        double h = g.CellSize;
        int n = nx * g.Ny;
        var end = new int[n];
        Array.Fill(end, -1);
        var dist = new float[n];
        double tanFlat = FsMath.Tan(TerrainFeatureParams.PathFlatDeg * Deg);
        double windowM = Math.Max(TerrainFeatureParams.PathWindowM, h);
        var stack = new int[n];
        bool IsEnd(int c)
        {
            int k = c;
            double L = 0;
            while (L < windowM)
            {
                int nk = next[k];
                if (nk < 0) break;
                L += StepDist(nx, h, k, nk);
                k = nk;
            }
            if (L <= 0) return true;
            return sign * ((double)z[k] - z[c]) < tanFlat * L;
        }
        for (int s = 0; s < n; s++)
        {
            if (end[s] >= 0) continue;
            int top = 0;
            int c = s;
            // Walk until a resolved cell or an end cell; push the unresolved chain.
            while (end[c] < 0)
            {
                if (IsEnd(c))
                {
                    end[c] = c;
                    dist[c] = 0;
                    break;
                }
                stack[top++] = c;
                c = next[c];
            }
            while (top > 0)
            {
                int k = stack[--top];
                int nk = next[k];
                end[k] = end[nk];
                dist[k] = (float)(dist[nk] + StepDist(nx, h, k, nk));
            }
        }
        return (end, dist);
    }

    // ── slope30 and sub-cell cliff statistics ──

    /// <summary>Horn (1981) slope (deg) of a field on its grid (edge-clamped neighbours).</summary>
    static float[] HornSlope(GridSpec g, float[] z)
    {
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        var @out = new float[nx * ny];
        double At(int i, int j) => z[(j < 0 ? 0 : j >= ny ? ny - 1 : j) * nx + (i < 0 ? 0 : i >= nx ? nx - 1 : i)];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                // Distances across the stencil shrink at the edges (clamped neighbours).
                int wx = (i > 0 ? 1 : 0) + (i < nx - 1 ? 1 : 0);
                int wy = (j > 0 ? 1 : 0) + (j < ny - 1 ? 1 : 0);
                double gx = wx > 0 ? (At(i + 1, j + 1) + 2 * At(i + 1, j) + At(i + 1, j - 1) - At(i - 1, j + 1) - 2 * At(i - 1, j) - At(i - 1, j - 1)) / (4 * wx * h) : 0;
                double gy = wy > 0 ? (At(i - 1, j + 1) + 2 * At(i, j + 1) + At(i + 1, j + 1) - At(i - 1, j - 1) - 2 * At(i, j - 1) - At(i + 1, j - 1)) / (4 * wy * h) : 0;
                @out[j * nx + i] = (float)(FsMath.Atan(Math.Sqrt(gx * gx + gy * gy)) * Rad);
            }
        }
        return @out;
    }

    /// <summary>Slope (deg) of the DEM averaged to <c>scaleM</c>, sampled at the fire-grid cell centres.</summary>
    public static float[] SlopeAtScale(Terrain terrain, TerrainHiRes? hiRes = null, double scaleM = TerrainFeatureParams.SlopeScaleM)
    {
        GridSpec g = terrain.Grid;
        if (g.CellSize >= scaleM - 0.5) return (float[])terrain.SlopeDeg.Clone();
        GridSpec srcGrid = hiRes?.Grid ?? g;
        float[] srcElevation = hiRes?.Elevation ?? terrain.Elevation;
        double extX = g.Nx * g.CellSize;
        double extY = g.Ny * g.CellSize;
        int nx = Math.Max(2, FsConv.ToInt32(Math.Ceiling(extX / scaleM)));
        int ny = Math.Max(2, FsConv.ToInt32(Math.Ceiling(extY / scaleM)));
        double x0 = g.X0 - g.CellSize / 2 + scaleM / 2 - (nx * scaleM - extX) / 2;
        double y0 = g.Y0 - g.CellSize / 2 + scaleM / 2 - (ny * scaleM - extY) / 2;
        var g30 = new GridSpec { Nx = nx, Ny = ny, CellSize = scaleM, X0 = x0, Y0 = y0, Origin = g.Origin };
        int m = Math.Max(1, FsConv.ToInt32(FsConv.Round(scaleM / srcGrid.CellSize)));
        var z30 = new float[nx * ny];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                double cx = x0 + i * scaleM;
                double cy = y0 + j * scaleM;
                double s = 0;
                for (int b = 0; b < m; b++)
                    for (int a = 0; a < m; a++)
                        s += Grid.SampleBilinear(srcGrid, srcElevation, cx - scaleM / 2 + ((a + 0.5) * scaleM) / m, cy - scaleM / 2 + ((b + 0.5) * scaleM) / m);
                z30[j * nx + i] = (float)(s / (m * m));
            }
        }
        float[] s30 = HornSlope(g30, z30);
        var @out = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
                @out[j * g.Nx + i] = (float)Grid.SampleBilinear(g30, s30, g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize);
        return @out;
    }

    /// <summary>90th percentile of the fine Horn slopes in each fire cell, and the fraction steeper than <c>cliffDeg</c>.</summary>
    public static (float[] SlopeP90Deg, float[] CliffFraction) SubCellSlopeStats(GridSpec fire, TerrainHiRes hiRes, double cliffDeg = TerrainFeatureParams.Cliff.SubCellCliffDeg)
    {
        float[] hs = HornSlope(hiRes.Grid, hiRes.Elevation);
        GridSpec hg = hiRes.Grid;
        int n = fire.Nx * fire.Ny;
        var owner = new int[hg.Nx * hg.Ny];
        var count = new int[n + 1];
        for (int j = 0; j < hg.Ny; j++)
        {
            double fj = FsConv.Round((hg.Y0 + j * hg.CellSize - fire.Y0) / fire.CellSize);
            for (int i = 0; i < hg.Nx; i++)
            {
                double fi = FsConv.Round((hg.X0 + i * hg.CellSize - fire.X0) / fire.CellSize);
                int k = fi >= 0 && fj >= 0 && fi < fire.Nx && fj < fire.Ny ? FsConv.ToInt32(fj) * fire.Nx + FsConv.ToInt32(fi) : -1;
                owner[j * hg.Nx + i] = k;
                if (k >= 0) count[k + 1]++;
            }
        }
        for (int k = 0; k < n; k++) count[k + 1] += count[k];
        var vals = new float[count[n]];
        var fill = count[..n];
        for (int p = 0; p < owner.Length; p++)
        {
            int k = owner[p];
            if (k >= 0) vals[fill[k]++] = hs[p];
        }
        var slopeP90Deg = new float[n];
        var cliffFraction = new float[n];
        for (int k = 0; k < n; k++)
        {
            int a = count[k];
            int b = count[k + 1];
            if (b <= a) continue;
            int len = b - a;
            JsRules.TypedSort(vals, a, len);
            int steep = 0;
            for (int q = 0; q < len; q++) if (vals[a + q] > cliffDeg) steep++;
            double pos = 0.9 * (len - 1);
            int lo = FsConv.ToInt32(Math.Floor(pos));
            int hi = Math.Min(len - 1, lo + 1);
            slopeP90Deg[k] = (float)(vals[a + lo] + ((double)vals[a + hi] - vals[a + lo]) * (pos - lo));
            cliffFraction[k] = (float)((double)steep / len);
        }
        return (slopeP90Deg, cliffFraction);
    }

    // ── The feature set ──

    /// <summary>Rebuild the feature object (with its crest search) from plain arrays.</summary>
    public static TerrainFeaturesExt RestoreTerrainFeatures(TerrainFeaturesData data, Terrain terrain, TerrainDerived derived) => new(data, terrain, derived);

    /// <summary>Compute the static terrain features of the fire grid.</summary>
    public static TerrainFeaturesExt ComputeTerrainFeatures(Terrain terrain, TerrainDerived derived, TerrainHiRes? hiRes = null)
    {
        GridSpec g = terrain.Grid;
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        int n = nx * ny;
        float[] z = terrain.Elevation;

        // ── Flow ──
        double[] zf = PriorityFloodFill(g, z);
        int[] receiver = D8Receivers(g, zf);
        var (flowAcc, _, mainDonor) = FlowAccumulation(g, receiver);
        var drainage = new byte[n];
        for (int k = 0; k < n; k++) drainage[k] = flowAcc[k] >= TerrainFeatureParams.DrainageMinAreaM2 ? (byte)1 : (byte)0;

        // ── valleyDrop (descent to the valley floor) and crestRise/crestDist (ascent to the local crest) ──
        var down = PathEnds(g, z, receiver, -1);
        int[] ascent = AscentPointers(g, z);
        var up = PathEnds(g, z, ascent, 1);
        var valleyDrop = new float[n];
        var crestRise = new float[n];
        var crestDist = new float[n];
        for (int k = 0; k < n; k++)
        {
            double vd = (double)z[k] - z[down.End[k]];
            valleyDrop[k] = (float)(vd > 0 ? vd : 0);
            double cr = (double)z[up.End[k]] - z[k];
            crestRise[k] = (float)(cr > 0 ? cr : 0);
            crestDist[k] = up.Dist[k];
        }

        // ── Gully axis on drainage cells (up-gully azimuth along the channel) ──
        var gullyAxis = new float[n];
        Array.Fill(gullyAxis, JsRules.NaNf);
        double halfSteps = Math.Max(1, FsConv.Round(TerrainFeatureParams.AxisHalfSpanM / h));
        var axisOwn = new float[n];
        Array.Fill(axisOwn, JsRules.NaNf);
        for (int k = 0; k < n; k++)
        {
            if (drainage[k] == 0) continue;
            int dn = k;
            for (int s = 0; s < halfSteps && receiver[dn] >= 0; s++) dn = receiver[dn];
            int upk = k;
            for (int s = 0; s < halfSteps && mainDonor[upk] >= 0; s++) upk = mainDonor[upk];
            double ax;
            if (dn != upk)
            {
                int dx = (upk % nx) - (dn % nx);
                int dy = upk / nx - dn / nx;
                ax = Wrap360(FsMath.Atan2(dx, dy) * Rad);
            }
            else
            {
                // Isolated cell: up the fall line.
                ax = terrain.AspectDeg[k] >= 0 ? Wrap360((double)terrain.AspectDeg[k] + 180) : JsRules.NaN;
            }
            axisOwn[k] = (float)ax;
        }

        // ── Trench score on drainage cells ──
        var trench = new float[n];
        var tAxis = new float[n];
        double nSteps = Math.Floor(TerrainFeatureParams.Trench.HalfWidthM / TerrainFeatureParams.Trench.StepM + 1e-9);
        (double Rise, double Slope) SideRiseSlope(double x, double y, double z0, double px, double py, double maxM, double stepM)
        {
            double best = 0;
            double bestD = 0;
            double ns = Math.Floor(maxM / stepM + 1e-9);
            for (int s = 1; s <= ns; s++)
            {
                double d = s * stepM;
                double zz = ZAt(g, z, x + d * px, y + d * py);
                if (!double.IsFinite(zz)) break;
                double r = zz - z0;
                if (r > best)
                {
                    best = r;
                    bestD = d;
                }
            }
            return (best, bestD > 0 ? FsMath.Atan(best / bestD) * Rad : 0);
        }
        for (int k = 0; k < n; k++)
        {
            double ax = axisOwn[k];
            if (drainage[k] == 0 || !double.IsFinite(ax)) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            double x = g.X0 + i * h;
            double y = g.Y0 + j * h;
            double px = FsMath.Cos(ax * Deg); // unit vector perpendicular (to the right of the up-gully axis)
            double py = -FsMath.Sin(ax * Deg);
            var L = SideRiseSlope(x, y, z[k], -px, -py, nSteps * TerrainFeatureParams.Trench.StepM, TerrainFeatureParams.Trench.StepM);
            var R = SideRiseSlope(x, y, z[k], px, py, nSteps * TerrainFeatureParams.Trench.StepM, TerrainFeatureParams.Trench.StepM);
            double dMin = Math.Min(L.Slope, R.Slope);
            double hG = Math.Min(L.Rise, R.Rise);
            tAxis[k] = (float)(Clamp01((dMin - TerrainFeatureParams.Trench.SlopeLoDeg) / TerrainFeatureParams.Trench.SlopeSpanDeg)
                * Clamp01((hG - TerrainFeatureParams.Trench.RiseLoM) / TerrainFeatureParams.Trench.RiseSpanM));
        }

        // Side walls within 60 m: T = T_axis (1 - d/60); gullyAxis from the nearest drainage cell; owner for gullyBase.
        double wall = TerrainFeatureParams.Trench.WallInfluenceM;
        int rCells = FsConv.ToInt32(Math.Ceiling(wall / h));
        var nearest = new float[n];
        Array.Fill(nearest, float.PositiveInfinity);
        var owner = new int[n];
        Array.Fill(owner, -1);
        for (int k = 0; k < n; k++)
        {
            if (drainage[k] == 0 || !float.IsFinite(axisOwn[k])) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            double ta = tAxis[k];
            for (int dj = -rCells; dj <= rCells; dj++)
            {
                int jj = j + dj;
                if (jj < 0 || jj >= ny) continue;
                for (int di = -rCells; di <= rCells; di++)
                {
                    int ii = i + di;
                    if (ii < 0 || ii >= nx) continue;
                    double d = FsMath.Hypot(di, dj) * h;
                    if (d > wall) continue;
                    int c = jj * nx + ii;
                    double t = ta * (1 - d / wall);
                    if (t > trench[c])
                    {
                        trench[c] = (float)t;
                        owner[c] = k;
                    }
                    if (d < nearest[c])
                    {
                        nearest[c] = (float)d;
                        gullyAxis[c] = axisOwn[k];
                    }
                }
            }
        }
        for (int k = 0; k < n; k++)
        {
            if (drainage[k] != 0 && float.IsFinite(axisOwn[k]))
            {
                gullyAxis[k] = axisOwn[k];
                if (tAxis[k] >= trench[k])
                {
                    trench[k] = tAxis[k];
                    owner[k] = k;
                }
            }
        }

        // gullyBase: 8-connected components of drainage with T >= 0.3, lowest cell of each; walls inherit via their owner.
        double baseMinT = TerrainFeatureParams.Trench.BaseMinT;
        var gullyBase = new int[n];
        Array.Fill(gullyBase, -1);
        var queue = new int[n];
        var comp = new List<int>();
        for (int s = 0; s < n; s++)
        {
            if (drainage[s] == 0 || trench[s] < baseMinT || gullyBase[s] != -1) continue;
            int head = 0;
            int tail = 0;
            queue[tail++] = s;
            gullyBase[s] = -2;
            int low = s;
            comp.Clear();
            while (head < tail)
            {
                int c = queue[head++];
                comp.Add(c);
                if (z[c] < z[low]) low = c;
                int ci = c % nx;
                int cj = (c - ci) / nx;
                for (int d = 0; d < 8; d++)
                {
                    int ii = ci + DI[d];
                    int jj = cj + DJ[d];
                    if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                    int q = jj * nx + ii;
                    if (drainage[q] != 0 && trench[q] >= baseMinT && gullyBase[q] == -1)
                    {
                        gullyBase[q] = -2;
                        queue[tail++] = q;
                    }
                }
            }
            foreach (int c in comp) gullyBase[c] = low;
        }
        for (int k = 0; k < n; k++)
        {
            if (gullyBase[k] >= 0 || trench[k] < baseMinT) continue;
            int o = owner[k];
            if (o >= 0 && gullyBase[o] >= 0) gullyBase[k] = gullyBase[o];
        }

        // ── Masks: ridge, saddle, cliff ──
        var ridge = new byte[n];
        var saddle = new byte[n];
        var cliff = new byte[n];
        float[]? p90 = terrain.SlopeP90Deg;
        float[]? cliffFrac = terrain.CliffFraction;
        if ((p90 == null || cliffFrac == null) && hiRes != null)
        {
            var st = SubCellSlopeStats(g, hiRes);
            p90 ??= st.SlopeP90Deg;
            cliffFrac ??= st.CliffFraction;
        }
        byte[] lf = terrain.Landform;
        double cSad = TerrainFeatureParams.Saddle.MinCurvatureFactor * derived.Thresholds.CriticalCurvature;
        double detMax = -cSad * cSad;
        for (int k = 0; k < n; k++)
        {
            var L = (Landform)lf[k];
            double rp = derived.RelPos[k];
            ridge[k] = L == Landform.Ridge || L == Landform.Peak || L == Landform.Spur || rp >= TerrainFeatureParams.Ridge.MinRelPos ? (byte)1 : (byte)0;
            double det = (double)derived.Hxx[k] * derived.Hyy[k] - (double)derived.Hxy[k] * derived.Hxy[k];
            saddle[k] = L == Landform.Saddle
                || (det < detMax && terrain.SlopeDeg[k] <= TerrainFeatureParams.Saddle.MaxSlopeDeg && rp >= TerrainFeatureParams.Saddle.MinRelPos)
                ? (byte)1 : (byte)0;
            cliff[k] = L == Landform.Cliff
                || (cliffFrac != null && cliffFrac[k] >= TerrainFeatureParams.Cliff.MinFraction)
                || (p90 != null && p90[k] >= TerrainFeatureParams.Cliff.P90SlopeDeg)
                ? (byte)1 : (byte)0;
        }

        // ── Narrow valleys ──
        var narrowValley = new byte[n];
        double sStep = h / 2;
        double nS = Math.Floor(TerrainFeatureParams.NarrowValley.SearchM / sStep + 1e-9);
        double tanWall = FsMath.Tan(TerrainFeatureParams.NarrowValley.MinWallSlopeDeg * Deg);
        // Returns the floor half-width (m) on one side, or -1 when that wall is not steep enough within the search distance.
        double WallSide(double x, double y, double z0, double px, double py)
        {
            double foot = -1;
            double zFoot = z0;
            for (int s = 1; s <= nS; s++)
            {
                double d = s * sStep;
                double zz = ZAt(g, z, x + d * px, y + d * py);
                if (!double.IsFinite(zz)) return -1;
                if (foot < 0)
                {
                    if (zz - z0 >= TerrainFeatureParams.NarrowValley.FootRiseM)
                    {
                        foot = Math.Max(0, d - sStep);
                        zFoot = ZAt(g, z, x + foot * px, y + foot * py);
                    }
                    continue;
                }
                if (d - foot >= h && (zz - zFoot) / (d - foot) >= tanWall) return foot;
            }
            return -1;
        }
        for (int k = 0; k < n; k++)
        {
            double ax = axisOwn[k];
            if (drainage[k] == 0 || !double.IsFinite(ax)) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            double x = g.X0 + i * h;
            double y = g.Y0 + j * h;
            double px = FsMath.Cos(ax * Deg);
            double py = -FsMath.Sin(ax * Deg);
            double wl = WallSide(x, y, z[k], -px, -py);
            if (wl < 0) continue;
            double wr = WallSide(x, y, z[k], px, py);
            if (wr < 0 || wl + wr > TerrainFeatureParams.NarrowValley.MaxFloorWidthM) continue;
            narrowValley[k] = 1;
            // Mark the floor cells across the transect.
            for (int side = -1; side <= 1; side += 2)
            {
                double w = side < 0 ? wl : wr;
                for (double d = sStep; d <= w; d += sStep)
                {
                    double ci = FsConv.Round((x + side * d * px - g.X0) / h);
                    double cj = FsConv.Round((y + side * d * py - g.Y0) / h);
                    if (ci >= 0 && cj >= 0 && ci < nx && cj < ny) narrowValley[FsConv.ToInt32(cj) * nx + FsConv.ToInt32(ci)] = 1;
                }
            }
        }

        // ── slope30 ──
        float[] slope30 = SlopeAtScale(terrain, hiRes);

        return new TerrainFeaturesExt(
            new TerrainFeaturesData
            {
                FlowAcc = flowAcc,
                Drainage = drainage,
                Trench = trench,
                GullyAxis = gullyAxis,
                GullyBase = gullyBase,
                Saddle = saddle,
                Ridge = ridge,
                Cliff = cliff,
                NarrowValley = narrowValley,
                Slope30 = slope30,
                ValleyDrop = valleyDrop,
                CrestRise = crestRise,
                CrestDist = crestDist,
                Receiver = receiver,
                Ascent = ascent,
            },
            terrain,
            derived);
    }
}
