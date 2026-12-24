// Where the 10 m terrain has cliffs. A cliff is a group of steep squares: at least one part over 55 degrees (the application sharpens its drawing
// between 48 and 62 degrees, src/render/cliffSharpen.ts), grown over touching squares above 42 degrees, at least 20 m high.
namespace Fs.Cliffs;

public sealed class CliffFinder
{
    public const double CoreDeg = 55, EdgeDeg = 42, MinHeightM = 20;

    readonly SiteTerrain _terrain;
    /// <summary>Number of the cliff of each square (index j * Nx + i of its south-west corner); 0 = none.</summary>
    public int[] Label { get; }
    public int Count { get; private set; }
    readonly float[] _nx, _ny;

    public CliffFinder(SiteTerrain terrain)
    {
        _terrain = terrain;
        var g = terrain.Grid;
        Label = new int[g.Nx * g.Ny];
        var tan = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny - 1; j++)
            for (int i = 0; i < g.Nx - 1; i++)
            {
                double a = terrain.At(i, j), b = terrain.At(i + 1, j), c = terrain.At(i, j + 1), d = terrain.At(i + 1, j + 1);
                double gx = (b + d - a - c) / (2 * g.CellSize), gy = (c + d - a - b) / (2 * g.CellSize);
                tan[j * g.Nx + i] = (float)Math.Sqrt(gx * gx + gy * gy);
            }
        Group(tan);
        (_nx, _ny) = Outward();
    }

    void Group(float[] tan)
    {
        var g = _terrain.Grid;
        float core = (float)Math.Tan(CoreDeg * Math.PI / 180), edge = (float)Math.Tan(EdgeDeg * Math.PI / 180);
        var done = new bool[tan.Length];
        var queue = new List<int>();
        for (int k = 0; k < tan.Length; k++)
        {
            if (done[k] || tan[k] < core) continue;
            queue.Clear(); queue.Add(k); done[k] = true;
            int cores = 0; float lo = float.MaxValue, hi = float.MinValue;
            for (int q = 0; q < queue.Count; q++)
            {
                int c = queue[q], ci = c % g.Nx, cj = c / g.Nx;
                if (tan[c] >= core) cores++;
                foreach (int n in (ReadOnlySpan<int>)[c, c + 1, c + g.Nx, c + g.Nx + 1]) { lo = Math.Min(lo, _terrain.Heights[n]); hi = Math.Max(hi, _terrain.Heights[n]); }
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int i = ci + di, j = cj + dj;
                        if (i < 0 || j < 0 || i >= g.Nx - 1 || j >= g.Ny - 1) continue;
                        int n = j * g.Nx + i;
                        if (!done[n] && tan[n] >= edge) { done[n] = true; queue.Add(n); }
                    }
            }
            if (cores < 4 || hi - lo < MinHeightM) continue;
            Count++;
            foreach (int c in queue) Label[c] = Count;
        }
    }

    /// <summary>Direction out of the slope at each corner of the grid, smoothed over 5 x 5 corners and weighted by steepness.</summary>
    (float[], float[]) Outward()
    {
        var g = _terrain.Grid;
        var x = new float[g.Nx * g.Ny];
        var y = new float[g.Nx * g.Ny];
        for (int j = 1; j < g.Ny - 1; j++)
            for (int i = 1; i < g.Nx - 1; i++)
            {
                x[j * g.Nx + i] = -(_terrain.At(i + 1, j) - _terrain.At(i - 1, j)); y[j * g.Nx + i] = -(_terrain.At(i, j + 1) - _terrain.At(i, j - 1));
            }
        x = Lattice.Blur(x, null, g.Nx, g.Ny, 1.2); y = Lattice.Blur(y, null, g.Nx, g.Ny, 1.2);
        for (int k = 0; k < x.Length; k++)
        {
            float l = MathF.Sqrt(x[k] * x[k] + y[k] * y[k]);
            if (l > 1e-6f) { x[k] /= l; y[k] /= l; }
        }
        return (x, y);
    }

    /// <summary>The horizontal direction out of the slope at a place, of length 1; (0, 0) on flat ground.</summary>
    public (double X, double Y) OutwardAt(double px, double py)
    {
        var g = _terrain.Grid;
        double fx = Math.Clamp((px - g.X0) / g.CellSize, 0, g.Nx - 1.001), fy = Math.Clamp((py - g.Y0) / g.CellSize, 0, g.Ny - 1.001);
        int i = (int)fx, j = (int)fy, k = j * g.Nx + i;
        double tx = fx - i, ty = fy - j;
        double x = (_nx[k] * (1 - tx) + _nx[k + 1] * tx) * (1 - ty) + (_nx[k + g.Nx] * (1 - tx) + _nx[k + g.Nx + 1] * tx) * ty;
        double y = (_ny[k] * (1 - tx) + _ny[k + 1] * tx) * (1 - ty) + (_ny[k + g.Nx] * (1 - tx) + _ny[k + g.Nx + 1] * tx) * ty;
        double l = Math.Sqrt(x * x + y * y);
        return l > 1e-3 ? (x / l, y / l) : (0, 0);
    }

    /// <summary>
    /// The face that a place belongs to, cut by an upright plane along the fall line: how far it is out to the foot and back to the top, and their
    /// heights. The face ends where the ground is gentler than 30 degrees over 5 m.
    /// </summary>
    public Face FaceAt(double px, double py)
    {
        var (nx, ny) = OutwardAt(px, py);
        double z = _terrain.Height(px, py);
        if (nx == 0 && ny == 0) return new(0, 0, z, z, 0, 0);
        const double step = 2.5, limit = 90;
        double end = 2 * step * Math.Tan(30 * Math.PI / 180);
        double Walk(int side)
        {
            double at = 0;
            while (at < limit)
            {
                double a = _terrain.Height(px + side * nx * at, py + side * ny * at), b = _terrain.Height(px + side * nx * (at + 2 * step), py + side * ny * (at + 2 * step));
                if ((a - b) * side < end) break;
                at += step;
            }
            return at;
        }
        double run = Walk(1), back = Walk(-1);
        return new(run, back, _terrain.Height(px + nx * run, py + ny * run), _terrain.Height(px - nx * back, py - ny * back), nx, ny);
    }
}

/// <param name="ToFoot">Horizontal distance out to the foot (m).</param>
/// <param name="ToTop">Horizontal distance back to the top (m).</param>
public readonly record struct Face(double ToFoot, double ToTop, double FootZ, double TopZ, double Nx, double Ny)
{
    public double Height => TopZ - FootZ;
}

/// <summary>Smoothing on a rectangle of values.</summary>
public static class Lattice
{
    /// <summary>Gaussian blur; with weights, points without data take the value of their neighbours, and far from data the value fades to 0.</summary>
    public static float[] Blur(float[] v, float[]? weight, int w, int h, double sigma, float fade = 0)
    {
        if (weight is null) return Pass(v, w, h, sigma);
        var p = new float[v.Length];
        for (int k = 0; k < v.Length; k++) p[k] = v[k] * weight[k];
        p = Pass(p, w, h, sigma);
        var q = Pass(weight, w, h, sigma);
        for (int k = 0; k < p.Length; k++) p[k] = q[k] > 1e-7f ? p[k] / (q[k] + fade) : 0;
        return p;
    }

    static float[] Pass(float[] v, int w, int h, double sigma)
    {
        int r = Math.Max(1, (int)Math.Ceiling(sigma * 3));
        var ker = new float[r + 1];
        double sum = 0;
        for (int i = 0; i <= r; i++) { ker[i] = (float)Math.Exp(-i * i / (2 * sigma * sigma)); sum += i == 0 ? ker[i] : 2 * ker[i]; }
        for (int i = 0; i <= r; i++) ker[i] = (float)(ker[i] / sum);
        var t = new float[v.Length];
        var o = new float[v.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = ker[0] * v[y * w + x];
                for (int i = 1; i <= r; i++) s += ker[i] * (v[y * w + Math.Max(0, x - i)] + v[y * w + Math.Min(w - 1, x + i)]);
                t[y * w + x] = s;
            }
        for (int y = 0; y < h; y++)
            for (int i = -r; i <= r; i++)
            {
                int q = Math.Clamp(y + i, 0, h - 1) * w;
                float c = ker[Math.Abs(i)];
                for (int x = 0; x < w; x++) o[y * w + x] += c * t[q + x];
            }
        return o;
    }
}
