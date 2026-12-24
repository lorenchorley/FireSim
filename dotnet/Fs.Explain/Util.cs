// src/explain/util.ts: angle arithmetic, soft-AND ratios, per-tile top-K accumulators and a spatial hash of cells.
namespace Fs.Explain;

public static class Util
{
    const double Cap = Params.Engine.RatioCap;

    /// <summary>Smallest angle between two azimuths (deg, 0–180); NaN if either is NaN.</summary>
    public static double AngDist(double a, double b)
    {
        double d = Units.WrapDeg(a - b);
        return d > 180 ? 360 - d : d;
    }

    /// <summary>Soft "x ≥ T" ratio (T > 0), capped to [0, CAP]. NaN → 0.</summary>
    public static double Ge(double x, double t)
    {
        double r = x / t;
        return r > 0 ? (r < Cap ? r : Cap) : 0;
    }

    /// <summary>Soft "x ≤ T" ratio for T > 0: T/x (x ≤ 0 → CAP). NaN → 0.</summary>
    public static double Le(double x, double t)
    {
        if (double.IsNaN(x)) return 0;
        if (x <= t / Cap) return Cap;
        return t / x;
    }

    /// <summary>Soft "angle ≤ A" ratio. NaN → 0.</summary>
    public static double AngLe(double angle, double maxAngle)
    {
        if (double.IsNaN(angle)) return 0;
        return angle <= maxAngle / Cap ? Cap : maxAngle / angle;
    }

    /// <summary>Soft "angle ≥ A" ratio (A > 0).</summary>
    public static double AngGe(double angle, double minAngle) => Ge(angle, minAngle);

    /// <summary>Minimum of up to five ratios (the soft AND).</summary>
    public static double SoftAnd(double a, double b = Cap, double c = Cap, double d = Cap, double e = Cap)
    {
        double m = a < b ? a : b;
        if (c < m) m = c;
        if (d < m) m = d;
        if (e < m) m = e;
        return m;
    }

    /// <summary>Component of (u, v) along azimuth az (deg, towards).</summary>
    public static double Along(double u, double v, double azDeg)
    {
        double r = azDeg * Units.Deg;
        return u * FsMath.Sin(r) + v * FsMath.Cos(r);
    }

    /// <summary>Azimuth (towards) of a vector, or NaN for a (near) zero vector.</summary>
    public static double AzimuthOf(double u, double v)
    {
        if (u * u + v * v < 1e-12) return double.NaN;
        return Units.WrapDeg(FsMath.Atan2(u, v) * Units.Rad);
    }

    /// <summary>Median of the finite values (held as float32, as the scratch buffer of the TypeScript); NaN if none.</summary>
    public static double MedianFinite(ReadOnlySpan<float> a, float[]? scratch = null)
    {
        float[] buf = scratch != null && scratch.Length >= a.Length ? scratch : new float[a.Length];
        int n = 0;
        for (int i = 0; i < a.Length; i++)
        {
            float v = a[i];
            if (float.IsFinite(v)) buf[n++] = v;
        }
        return MedianSorted(buf, n);
    }

    public static double MedianFinite(IReadOnlyList<double> a, float[]? scratch = null)
    {
        float[] buf = scratch != null && scratch.Length >= a.Count ? scratch : new float[a.Count];
        int n = 0;
        for (int i = 0; i < a.Count; i++)
        {
            double v = a[i];
            if (double.IsFinite(v)) buf[n++] = (float)v;
        }
        return MedianSorted(buf, n);
    }

    static double MedianSorted(float[] buf, int n)
    {
        if (n == 0) return double.NaN;
        Array.Sort(buf, 0, n);
        return n % 2 != 0 ? buf[(n - 1) / 2] : 0.5 * ((double)buf[n / 2 - 1] + buf[n / 2]);
    }

    /// <summary>Nearest cell of a local point; −1 outside the grid.</summary>
    public static int CellIndexAt(GridSpec g, double x, double y)
    {
        double i = FsConv.Round((x - g.X0) / g.CellSize);
        double j = FsConv.Round((y - g.Y0) / g.CellSize);
        return i >= 0 && j >= 0 && i < g.Nx && j < g.Ny ? FsConv.ToInt32(j * g.Nx + i) : -1;
    }

    /// <summary>Local x, y of cell k's centre.</summary>
    public static (double X, double Y) CellXY(GridSpec g, int k)
    {
        int j = k / g.Nx;
        return (g.X0 + (k - j * g.Nx) * g.CellSize, g.Y0 + j * g.CellSize);
    }

    /// <summary>Cell k displaced by <paramref name="dist"/> metres along azimuth az (towards), or −1 outside the grid.</summary>
    public static int StepCell(GridSpec g, int k, double azDeg, double dist)
    {
        int j = k / g.Nx;
        int i = k - j * g.Nx;
        double r = azDeg * Units.Deg;
        double ii = FsConv.Round(i + FsMath.Sin(r) * dist / g.CellSize);
        double jj = FsConv.Round(j + FsMath.Cos(r) * dist / g.CellSize);
        return ii >= 0 && jj >= 0 && ii < g.Nx && jj < g.Ny ? FsConv.ToInt32(jj * g.Nx + ii) : -1;
    }

    /// <summary>Distance (m) between two cells.</summary>
    public static double CellDist(GridSpec g, int a, int b)
    {
        int ja = a / g.Nx;
        int jb = b / g.Nx;
        return FsMath.Hypot(a - ja * g.Nx - (b - jb * g.Nx), ja - jb) * g.CellSize;
    }

    /// <summary>Azimuth (towards) from cell a to cell b; NaN if a == b.</summary>
    public static double CellAzimuth(GridSpec g, int a, int b)
    {
        int ja = a / g.Nx;
        int jb = b / g.Nx;
        return AzimuthOf(b - jb * g.Nx - (a - ja * g.Nx), jb - ja);
    }
}

/// <summary>Circular mean of azimuths accumulated as unit-vector sums; NaN when the resultant is negligible.</summary>
public sealed class CircularMean
{
    public double Sx;
    public double Sy;
    public double N;

    public void Reset()
    {
        Sx = 0;
        Sy = 0;
        N = 0;
    }

    public void Add(double azDeg, double w = 1)
    {
        if (double.IsNaN(azDeg)) return;
        double r = azDeg * Units.Deg;
        Sx += w * FsMath.Sin(r);
        Sy += w * FsMath.Cos(r);
        N += w;
    }

    public double Mean()
    {
        if (N <= 0) return double.NaN;
        double r = FsMath.Hypot(Sx, Sy) / N;
        if (r < 1e-3) return double.NaN;
        return Units.WrapDeg(FsMath.Atan2(Sx, Sy) * Units.Rad);
    }
}

/// <summary>Tile geometry for 500 m spatial keys (spec §10.1), anchored at the grid's south-west corner.</summary>
public sealed class Tiles
{
    public readonly GridSpec Grid;
    public readonly double TileM;
    public readonly int Tnx;
    public readonly int Tny;
    public readonly int Count;
    public readonly double CellsPerTile;

    public Tiles(GridSpec grid, double tileM)
    {
        Grid = grid;
        TileM = tileM;
        CellsPerTile = tileM / grid.CellSize;
        Tnx = FsConv.ToInt32(Math.Max(1, Math.Ceiling(grid.Nx / CellsPerTile)));
        Tny = FsConv.ToInt32(Math.Max(1, Math.Ceiling(grid.Ny / CellsPerTile)));
        Count = Tnx * Tny;
    }

    /// <summary>Tile index of cell k.</summary>
    public int OfCell(int k)
    {
        int nx = Grid.Nx;
        int j = k / nx;
        int i = k - j * nx;
        return FsConv.ToInt32(j / CellsPerTile) * Tnx + FsConv.ToInt32(i / CellsPerTile);
    }

    /// <summary>Tile index of a local point (clamped into the grid).</summary>
    public int OfPoint(double x, double y)
    {
        GridSpec g = Grid;
        double i = FsConv.Round((x - g.X0) / g.CellSize);
        double j = FsConv.Round((y - g.Y0) / g.CellSize);
        i = i < 0 ? 0 : i >= g.Nx ? g.Nx - 1 : i;
        j = j < 0 ? 0 : j >= g.Ny ? g.Ny - 1 : j;
        double k = j * g.Nx + i;
        return double.IsNaN(k) ? 0 : OfCell(FsConv.ToInt32(k));
    }

    public int Tx(int t) => t % Tnx;
    public int Ty(int t) => t / Tnx;

    /// <summary>Spatial key <c>kind:tileX:tileY</c> (spec §10.1).</summary>
    public string Key(string kind, int t) => $"{kind}:{Js.Str(Tx(t))}:{Js.Str(Ty(t))}";
}

/// <summary>Per-tile top-K accumulator: the tile's score is its K-th largest per-cell score.</summary>
public sealed class TileTopK
{
    public readonly Tiles Tiles;
    public readonly int MaxK;
    readonly float[] vals;
    readonly int[] cells;
    readonly byte[] n;
    readonly int[] touched;
    readonly byte[] mark;
    int nTouched;
    int k = 1;

    public TileTopK(Tiles tiles, int maxK = 16)
    {
        Tiles = tiles;
        MaxK = maxK;
        vals = new float[tiles.Count * maxK];
        cells = new int[tiles.Count * maxK];
        n = new byte[tiles.Count];
        touched = new int[tiles.Count];
        mark = new byte[tiles.Count];
    }

    /// <summary>Clear (only the tiles touched since the last reset) and set K for the next rule.</summary>
    public void Reset(double newK)
    {
        for (int a = 0; a < nTouched; a++)
        {
            int t = touched[a];
            n[t] = 0;
            mark[t] = 0;
        }
        nTouched = 0;
        k = FsConv.ToInt32(Math.Max(1, Math.Min(MaxK, FsConv.Round(newK))));
    }

    public void Add(int cell, double score) => Add(cell, score, Tiles.OfCell(cell));

    public void Add(int cell, double score, int tile)
    {
        if (!(score > 0)) return;
        if (mark[tile] == 0)
        {
            mark[tile] = 1;
            touched[nTouched++] = tile;
        }
        int at = tile * MaxK;
        int m = n[tile];
        if (m == k && score <= vals[at + k - 1]) return;
        // Insertion into the descending list.
        int p = m < k ? m : k - 1;
        while (p > 0 && vals[at + p - 1] < score)
        {
            vals[at + p] = vals[at + p - 1];
            cells[at + p] = cells[at + p - 1];
            p--;
        }
        vals[at + p] = (float)score;
        cells[at + p] = cell;
        if (m < k) n[tile] = FsConv.ToUint8(++m);
    }

    public int TouchedCount => nTouched;
    /// <summary>i-th touched tile, in first-touch order.</summary>
    public int TouchedTile(int i) => touched[i];
    /// <summary>Number of cells stored for tile t (≤ K).</summary>
    public int Size(int t) => n[t];
    /// <summary>The K-th largest value (0 when fewer than K cells).</summary>
    public double Score(int t) => n[t] < k ? 0 : vals[t * MaxK + k - 1];
    /// <summary>r-th best cell of tile t (r &lt; Size(t)).</summary>
    public int Cell(int t, int r) => cells[t * MaxK + r];
    public double Value(int t, int r) => vals[t * MaxK + r];
}

/// <summary>Counting-sort spatial hash of a set of cells for radius queries.</summary>
public sealed class CellHash
{
    public readonly GridSpec Grid;
    public readonly double BucketM;
    public readonly int Bnx;
    public readonly int Bny;
    readonly int[] start;
    int[] items;
    readonly int cellBucket;
    public int Count;
    /// <summary>Distance (m) of the last <see cref="Nearest"/> hit.</summary>
    public double LastDist = double.PositiveInfinity;

    public CellHash(GridSpec grid, double bucketM)
    {
        Grid = grid;
        BucketM = bucketM;
        cellBucket = FsConv.ToInt32(Math.Max(1, FsConv.Round(bucketM / grid.CellSize)));
        Bnx = Math.Max(1, (grid.Nx + cellBucket - 1) / cellBucket);
        Bny = Math.Max(1, (grid.Ny + cellBucket - 1) / cellBucket);
        start = new int[Bnx * Bny + 1];
        items = new int[64];
    }

    int BucketOf(int k)
    {
        int nx = Grid.Nx;
        int j = k / nx;
        int i = k - j * nx;
        return j / cellBucket * Bnx + i / cellBucket;
    }

    /// <summary>Rebuild from <c>cells[0..n)</c>.</summary>
    public void Build(int[] cells, int n)
    {
        Array.Clear(start);
        if (items.Length < n) items = new int[Math.Max(n, items.Length * 2)];
        for (int a = 0; a < n; a++) start[BucketOf(cells[a]) + 1]++;
        for (int b = 1; b < start.Length; b++) start[b] += start[b - 1];
        // Fill using a running cursor stored temporarily in start (shifted back afterwards).
        for (int a = 0; a < n; a++)
        {
            int b = BucketOf(cells[a]);
            items[start[b]++] = cells[a];
        }
        for (int b = start.Length - 1; b > 0; b--) start[b] = start[b - 1];
        start[0] = 0;
        Count = n;
    }

    /// <summary>Nearest hashed cell to (x, y) within rMax (m), or −1. Sets <see cref="LastDist"/>.</summary>
    public int Nearest(double x, double y, double rMax)
    {
        GridSpec g = Grid;
        double cs = g.CellSize;
        double cb = cellBucket;
        double fi = (x - g.X0) / cs;
        double fj = (y - g.Y0) / cs;
        double rc = rMax / cs;
        double bi0 = Math.Min(Bnx - 1, Math.Max(0, Math.Floor(fi / cb)));
        double bj0 = Math.Min(Bny - 1, Math.Max(0, Math.Floor(fj / cb)));
        double b0 = Math.Max(0, Math.Floor((fi - rc) / cb));
        double b1 = Math.Min(Bnx - 1, Math.Floor((fi + rc) / cb));
        double c0 = Math.Max(0, Math.Floor((fj - rc) / cb));
        double c1 = Math.Min(Bny - 1, Math.Floor((fj + rc) / cb));
        double maxRing = Math.Max(Math.Max(Math.Max(bi0 - b0, b1 - bi0), Math.Max(bj0 - c0, c1 - bj0)), 0);
        int best = -1;
        double bd2 = rc * rc;
        int nx = g.Nx;
        for (int ring = 0; ring <= maxRing; ring++)
        {
            // Every cell of ring r is more than (r − 1)·cb cells away, so stop once that exceeds the best distance.
            if (best >= 0 && ring > 1)
            {
                double gap = (ring - 1) * cb;
                if (gap * gap > bd2) break;
            }
            for (double bj = bj0 - ring; bj <= bj0 + ring; bj++)
            {
                if (bj < c0 || bj > c1) continue;
                bool edgeRow = bj == bj0 - ring || bj == bj0 + ring;
                for (double bi = bi0 - ring; bi <= bi0 + ring; bi += edgeRow || ring == 0 ? 1 : 2 * ring)
                {
                    if (bi < b0 || bi > b1) continue;
                    int b = FsConv.ToInt32(bj * Bnx + bi);
                    for (int a = start[b], e = start[b + 1]; a < e; a++)
                    {
                        int k = items[a];
                        int j = k / nx;
                        double di = k - j * nx - fi;
                        double dj = j - fj;
                        double d2 = di * di + dj * dj;
                        if (d2 <= bd2)
                        {
                            bd2 = d2;
                            best = k;
                        }
                    }
                }
            }
        }
        LastDist = best >= 0 ? Math.Sqrt(bd2) * cs : double.PositiveInfinity;
        return best;
    }

    /// <summary>Bucket range covering a disc: fills <paramref name="out"/> = [b0, b1, c0, c1].</summary>
    public void BucketRange(double x, double y, double r, int[] @out)
    {
        GridSpec g = Grid;
        double cs = g.CellSize;
        double fi = (x - g.X0) / cs;
        double fj = (y - g.Y0) / cs;
        double rc = r / cs;
        @out[0] = FsConv.ToInt32(Math.Max(0, Math.Floor((fi - rc) / cellBucket)));
        @out[1] = FsConv.ToInt32(Math.Min(Bnx - 1, Math.Floor((fi + rc) / cellBucket)));
        @out[2] = FsConv.ToInt32(Math.Max(0, Math.Floor((fj - rc) / cellBucket)));
        @out[3] = FsConv.ToInt32(Math.Min(Bny - 1, Math.Floor((fj + rc) / cellBucket)));
    }

    public int BucketStart(int b) => start[b];
    public int BucketEnd(int b) => start[b + 1];
    public int Item(int a) => items[a];
}
