// The cliff surface: the steep squares of the terrain that the photo shows are cut out and replaced by a fine mesh with the same rim. Each fine point
// keeps its height and moves only horizontally, along the direction out of the slope: ledges and overhangs, never another top or foot.
namespace Fs.Cliffs;

public enum Confidence : byte { Terrain = 0, Seen = 1, PartlySeen = 2, Invented = 3 }

public enum SurfaceKind : byte { Unknown = 0, Rock = 1, Plants = 2, Water = 3 }

/// <param name="Cells">Squares cut out of the terrain (index j * Nx + i of the south-west corner), rising.</param>
/// <param name="Positions">x, y, z for each vertex, local metres.</param>
/// <param name="Triangles">Three vertices each, counter-clockwise from outside.</param>
public sealed record CliffMesh(uint[] Cells, float[] Positions, Confidence[] Sure, SurfaceKind[] Kind, byte[] RimWeight, uint[] Triangles)
{
    public int VertexCount => Positions.Length / 3;
    public int TriangleCount => Triangles.Length / 3;
    public Vec3 At(uint v) => new(Positions[v * 3], Positions[v * 3 + 1], Positions[v * 3 + 2]);
}

public static class CliffSurface
{
    /// <summary>No point of a wall moves further than this (m), nor further than 35 % of the height of its face.</summary>
    public const double MaxShiftM = 15;
    public const int MaxCells = 6000;
    public static double[] Tune = [0.8, 6, 1, 0.12, 1];
    const double MaxPixelM = 2.5, MinFaceM = 12, LedgeDepthM = 1.6, LedgeReachM = 5, OverhangDepthM = 2.2, CrackDepthM = 1.2;

    /// <summary>The squares to replace: cliffs seen in the photo, with a margin, never at the border of the terrain.</summary>
    public static uint[] ChooseCells(SiteTerrain t, CliffFinder cliffs, Camera c, DepthBuffer seen, double nearM = PoseSolver.NearM)
    {
        var g = t.Grid;
        var pixels = new int[g.Nx * g.Ny];
        for (int k = 0; k < seen.Id.Length; k++)
        {
            int id = seen.Id[k];
            if (id >= 0 && cliffs.Label[id] > 0 && seen.Depth[k] / c.FocalPx <= MaxPixelM * 0.8 && seen.Depth[k] > nearM * 1.5) pixels[id]++;
        }
        var on = new bool[g.Nx * g.Ny];
        for (int k = 0; k < on.Length; k++) on[k] = pixels[k] >= 4;
        for (int turn = 0; turn < 2; turn++) on = Grow(on, g, cliffs.Label, false);
        on = Grow(on, g, cliffs.Label, true);
        DropSmallGroups(on, g, 12);
        var list = new List<uint>();
        for (int k = 0; k < on.Length; k++) if (on[k]) list.Add((uint)k);
        if (list.Count > MaxCells)
        {
            // The nearest squares are the ones worth drawing.
            double Far(uint k) { double dx = g.X((int)k % g.Nx) - c.Position.X, dy = g.Y((int)k / g.Nx) - c.Position.Y; return dx * dx + dy * dy; }
            list = [.. list.OrderBy(Far).Take(MaxCells)];
            list.Sort();
        }
        return [.. list];
    }

    static bool[] Grow(bool[] on, TerrainGrid g, int[] label, bool anyGround)
    {
        var o = (bool[])on.Clone();
        for (int j = 2; j < g.Ny - 3; j++)
            for (int i = 2; i < g.Nx - 3; i++)
            {
                int k = j * g.Nx + i;
                if (on[k] || !anyGround && label[k] == 0) continue;
                for (int dj = -1; dj <= 1 && !o[k]; dj++) for (int di = -1; di <= 1; di++) if (on[k + dj * g.Nx + di]) { o[k] = true; break; }
            }
        for (int k = 0; k < o.Length; k++) { int i = k % g.Nx, j = k / g.Nx; if (i < 2 || j < 2 || i >= g.Nx - 3 || j >= g.Ny - 3) o[k] = false; }
        return o;
    }

    static void DropSmallGroups(bool[] on, TerrainGrid g, int least)
    {
        var done = new bool[on.Length];
        var q = new List<int>();
        for (int k = 0; k < on.Length; k++)
        {
            if (!on[k] || done[k]) continue;
            q.Clear(); q.Add(k); done[k] = true;
            for (int a = 0; a < q.Count; a++) foreach (int n in (ReadOnlySpan<int>)[q[a] - 1, q[a] + 1, q[a] - g.Nx, q[a] + g.Nx]) if (on[n] && !done[n]) { done[n] = true; q.Add(n); }
            if (q.Count < least) foreach (int a in q) on[a] = false;
        }
    }

    /// <param name="fit">Distances from the photo, or null: then the surface has the terrain's shape and only the ledges of the reading.</param>
    /// <param name="seen">The terrain from the same camera, at the same size as <paramref name="fit"/>.</param>
    public static CliffMesh Build(SiteTerrain t, CliffFinder cliffs, uint[] cells, Camera c, DepthBuffer seen, DepthFit? fit, PhotoReading? reading, CancellationToken stop = default)
    {
        if (cells.Length == 0) throw new CliffException("The photo shows no cliff of the terrain.");
        var g = t.Grid;
        int n = cells.Length <= 2500 ? 16 : 8;
        int i0 = int.MaxValue, j0 = int.MaxValue, i1 = 0, j1 = 0;
        var cut = new HashSet<int>();
        foreach (uint k in cells) { int i = (int)k % g.Nx, j = (int)k / g.Nx; i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); cut.Add((int)k); }
        while ((long)((i1 - i0 + 1) * n + 1) * ((j1 - j0 + 1) * n + 1) > 24_000_000 && n > 4) n /= 2;
        int w = (i1 - i0 + 1) * n + 1, h = (j1 - j0 + 1) * n + 1;
        double fine = g.CellSize / n;
        double X(int a) => g.X(i0) + a * fine;
        double Y(int b) => g.Y(j0) + b * fine;

        var inside = new bool[w * h];
        foreach (uint k in cells)
        {
            int a0 = ((int)k % g.Nx - i0) * n, b0 = ((int)k / g.Nx - j0) * n;
            for (int b = 0; b <= n; b++) Array.Fill(inside, true, (b0 + b) * w + a0, n + 1);
        }
        var points = new List<int>();
        for (int q = 0; q < inside.Length; q++) if (inside[q]) points.Add(q);

        var faces = new Face[points.Count];
        var shift = new float[w * h];
        var weight = new float[w * h];
        var sure = new Confidence[w * h];
        var kind = new SurfaceKind[w * h];
        var pixel = new (float U, float V, float Depth)[points.Count];
        for (int p = 0; p < points.Count; p++)
        {
            if ((p & 0xFFFF) == 0) stop.ThrowIfCancellationRequested();
            int q = points[p];
            double x = X(q % w), y = Y(q / w), z = t.Height(x, y);
            var f = faces[p] = cliffs.FaceAt(x, y);
            sure[q] = Confidence.Invented;
            var (u, v, d) = c.Project(c.Sighted(new(x, y, z)));
            pixel[p] = ((float)u, (float)v, float.NaN);
            if (d < PoseSolver.NearM || u < 1 || v < 1 || u >= c.Width - 1 || v >= c.Height - 1) continue;
            int px = (int)u, py = (int)v, pk = py * c.Width + px;
            float s = seen.Depth[pk];
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { float e = seen.Depth[pk + dy * c.Width + dx]; if (Math.Abs(e - d) < Math.Abs(s - d)) s = e; }
            if (Math.Abs(s - d) > 3 + 0.01 * d) continue; // behind something
            pixel[p].Depth = (float)d;
            var r = c.Ray(u, v);
            var (gx, gy) = t.Gradient(x, y);
            Vec3 normal = new Vec3(-gx, -gy, 1).Unit(), outward = new(f.Nx, f.Ny, 0);
            double facing = -r.Dot(normal) / r.Length, lever = outward.Dot(normal);
            double pixelM = d / c.FocalPx;
            sure[q] = facing > 0.3 && pixelM <= 2 ? Confidence.Seen : Confidence.PartlySeen;
            if (reading is not null) kind[q] = reading.KindAt(u / c.Width, v / c.Height);
            if (kind[q] is SurfaceKind.Plants or SurfaceKind.Water) sure[q] = Confidence.PartlySeen;
            if (fit is null || f.Height < MinFaceM || lever < 0.35 || facing < 0.05) continue;
            float far = Distance(fit, u, v);
            if (!float.IsFinite(far)) continue;
            double move = (far - d) * r.Dot(normal) / lever;
            double limit = Limit(f) * 2;
            if (Math.Abs(move) > limit * 2) continue; // another part of the ground
            shift[q] = (float)Math.Clamp(move, -limit, limit);
            weight[q] = (float)(Math.Clamp((facing - 0.05) / 0.3, 0.05, 1) * (kind[q] is SurfaceKind.Water ? 0.02 : kind[q] is SurfaceKind.Plants ? 0.4 : 1));
        }

        // What the photo adds, without its error in place and lean: on each fall line, less the straight line through the values near foot and top.
        double sigma = Math.Max(1.0, Tune[0] / fine);
        var smooth = Lattice.Blur(shift, weight, w, h, sigma, 0.02f);
        var broad = Lattice.Blur(shift, weight, w, h, Tune[1] / fine, 0.05f);
        var had = Lattice.Blur(weight, null, w, h, sigma);
        var move1 = new float[w * h];
        double Sample(float[] a, double x, double y)
        {
            double fx = Math.Clamp((x - X(0)) / fine, 0, w - 1.001), fy = Math.Clamp((y - Y(0)) / fine, 0, h - 1.001);
            int i = (int)fx, j = (int)fy, k = j * w + i;
            double tx = fx - i, ty = fy - j;
            return (a[k] * (1 - tx) + a[k + 1] * tx) * (1 - ty) + (a[k + w] * (1 - tx) + a[k + w + 1] * tx) * ty;
        }
        for (int p = 0; p < points.Count; p++)
        {
            if ((p & 0xFFFF) == 0) stop.ThrowIfCancellationRequested();
            var f = faces[p];
            if (f.Height < MinFaceM) continue;
            int q = points[p];
            double x = X(q % w), y = Y(q / w), run = f.ToFoot + f.ToTop, part = Part(t, f, x, y);
            double value = 0;
            if (had[q] > 0.02)
            {
                double s1 = 0, st = 0, sv = 0, stt = 0, stv = 0;
                for (int k = 0; k <= 20; k++)
                {
                    double at = f.ToFoot - run * k / 20, xx = x + f.Nx * at, yy = y + f.Ny * at, tt = Part(t, f, xx, yy), ww = tt < 0.2 || tt > 0.8 ? 1 : Tune[3];
                    double v = Sample(broad, xx, yy);
                    if (v == 0) continue;
                    s1 += ww; st += ww * tt; sv += ww * v; stt += ww * tt * tt; stv += ww * tt * v;
                }
                double det = s1 * stt - st * st;
                if (Tune[4] == 0) value = smooth[q]; else if (Tune[4] == 2 && s1 > 0) value = smooth[q] - sv / s1; else if (s1 > 0) value = det > 0.02 * s1 * s1 ? smooth[q] - ((stt * sv - st * stv) + (s1 * stv - st * sv) * part) / det : smooth[q] - sv / s1;
            }
            move1[q] = (float)(value * Tune[2]);
            shift[q] = 0;
        }
        // Hidden parts: filled from their neighbours, fading out.
        var known = new float[w * h];
        for (int p = 0; p < points.Count; p++) if (had[points[p]] > 0.02 && faces[p].Height >= MinFaceM) known[points[p]] = Math.Min(1, had[points[p]] * 2);
        var fill = Lattice.Blur(move1, known, w, h, 8 / fine, 0.05f);

        // Ledges, overhangs and cracks that the reading names: the place is seen, the depth is an assumption.
        var extra = new float[w * h];
        if (reading is not null) AddReading(points, faces, pixel, reading, c, extra, sure);

        var distance = RimDistance(cut, g, i0, j0, w, h, n);
        for (int p = 0; p < points.Count; p++)
        {
            int q = points[p];
            var f = faces[p];
            if (f.Height < MinFaceM) { sure[q] = Confidence.Terrain; continue; }
            double x = X(q % w), y = Y(q / w), part = Part(t, f, x, y);
            double a = Math.Min(1, known[q]), value = move1[q] * a + fill[q] * (1 - a) + extra[q];
            value *= Smooth(part / 0.08) * Smooth((1 - part) / 0.08) * Smooth(distance[q] * fine / g.CellSize);
            double limit = Limit(f), bend = Bend(cliffs, x, y);
            if (value * bend < 0) limit = Math.Min(limit, 0.6 / Math.Abs(bend)); // the wall curves inwards here: points must not cross
            shift[q] = (float)(limit * Math.Tanh(value / limit));
            if (Math.Abs(shift[q]) < 0.02 && sure[q] != Confidence.Invented) sure[q] = Confidence.Terrain;
        }
        return Weave(t, cells, cut, i0, j0, w, h, n, fine, inside, shift, sure, kind, distance, q => cliffs.OutwardAt(X(q % w), Y(q / w)));
    }

    static double Limit(Face f) => Math.Min(MaxShiftM, 0.35 * f.Height);
    static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Height within the face: 0 at the foot, 1 at the top.</summary>
    static double Part(SiteTerrain t, Face f, double x, double y) => Math.Clamp((t.Height(x, y) - f.FootZ) / Math.Max(1, f.Height), 0, 1);

    /// <summary>How fast the direction out of the slope spreads (1/m): above 0 on a nose, below 0 in a gully.</summary>
    static double Bend(CliffFinder c, double x, double y)
    {
        const double r = 5;
        return (c.OutwardAt(x + r, y).X - c.OutwardAt(x - r, y).X + c.OutwardAt(x, y + r).Y - c.OutwardAt(x, y - r).Y) / (2 * r);
    }

    static float Distance(DepthFit f, double u, double v)
    {
        double fx = Math.Clamp(u - 0.5, 0, f.Width - 1.001), fy = Math.Clamp(v - 0.5, 0, f.Height - 1.001);
        int i = (int)fx, j = (int)fy, k = j * f.Width + i;
        float tx = (float)(fx - i), ty = (float)(fy - j);
        float a = f.Distance[k], b = f.Distance[k + 1], c = f.Distance[k + f.Width], d = f.Distance[k + f.Width + 1];
        return Math.Max(Math.Max(a, b), Math.Max(c, d)) > 1.1f * Math.Min(Math.Min(a, b), Math.Min(c, d)) ? float.NaN : (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
    }

    static void AddReading(List<int> points, Face[] faces, (float U, float V, float Depth)[] pixel, PhotoReading r, Camera c, float[] extra, Confidence[] sure)
    {
        void Along(IReadOnlyList<ReadLine> lines, double depth, bool under)
        {
            foreach (var line in lines)
                for (int p = 0; p < points.Count; p++)
                {
                    if (float.IsNaN(pixel[p].Depth) || faces[p].Height < MinFaceM) continue;
                    if (line.RowAt(pixel[p].U / c.Width) is not { } row) continue;
                    double up = (row * c.Height - pixel[p].V) * pixel[p].Depth / c.FocalPx; // metres above the line
                    if (Math.Abs(up) > 3 * LedgeReachM) continue;
                    double s = 0.5 * depth * line.Confidence * Math.Exp(-Math.Abs(up) / LedgeReachM) * Math.Tanh(up / 0.7);
                    extra[points[p]] += (float)(under ? s : -s);
                    if (Math.Abs(s) > 0.15 && sure[points[p]] == Confidence.Seen) sure[points[p]] = Confidence.PartlySeen;
                }
        }
        Along(r.Ledges, LedgeDepthM, false);   // the wall below a ledge stands further out
        Along(r.Overhangs, OverhangDepthM, true); // the wall above stands further out
        foreach (var line in r.Cracks)
            for (int p = 0; p < points.Count; p++)
            {
                if (float.IsNaN(pixel[p].Depth) || faces[p].Height < MinFaceM) continue;
                if (line.ColumnAt(pixel[p].V / c.Height) is not { } column) continue;
                double off = (column * c.Width - pixel[p].U) * pixel[p].Depth / c.FocalPx;
                double s = CrackDepthM * line.Confidence * Math.Exp(-off * off);
                if (s < 0.05) continue;
                extra[points[p]] -= (float)s;
                if (sure[points[p]] == Confidence.Seen) sure[points[p]] = Confidence.PartlySeen;
            }
    }

    /// <summary>Distance to the rim in fine steps, up to one square.</summary>
    static float[] RimDistance(HashSet<int> cut, TerrainGrid g, int i0, int j0, int w, int h, int n)
    {
        var o = new float[w * h];
        foreach (int k in cut)
        {
            int i = k % g.Nx, j = k / g.Nx;
            for (int b = 0; b <= n; b++)
                for (int a = 0; a <= n; a++)
                {
                    double d = n;
                    for (int dj = -1; dj <= 1; dj++)
                        for (int di = -1; di <= 1; di++)
                        {
                            if (cut.Contains(k + dj * g.Nx + di)) continue;
                            double dx = di < 0 ? a : di > 0 ? n - a : 0, dy = dj < 0 ? b : dj > 0 ? n - b : 0;
                            d = Math.Min(d, Math.Sqrt(dx * dx + dy * dy));
                        }
                    int q = ((j - j0) * n + b) * w + (i - i0) * n + a;
                    o[q] = (float)d;
                }
        }
        return o;
    }

    static CliffMesh Weave(SiteTerrain t, uint[] cells, HashSet<int> cut, int i0, int j0, int w, int h, int n, double fine, bool[] inside, float[] shift, Confidence[] sure, SurfaceKind[] kind, float[] rim, Func<int, (double X, double Y)> outward)
    {
        var g = t.Grid;
        var number = new int[w * h];
        Array.Fill(number, -1);
        var pos = new List<float>(); var so = new List<Confidence>(); var ko = new List<SurfaceKind>(); var ro = new List<byte>(); var tri = new List<uint>();
        bool Cut(int i, int j) => cut.Contains(j * g.Nx + i);

        // A fine point on an edge of the rim is replaced by the nearer corner of that edge: the neighbour of the rim is one straight edge of the terrain.
        int Snap(int a, int b)
        {
            int ra = a % n, rb = b % n, i = i0 + a / n, j = j0 + b / n;
            if (ra != 0 && rb == 0 && !(Cut(i, j) && Cut(i, j - 1))) return b * w + (ra * 2 < n ? a - ra : a - ra + n);
            if (rb != 0 && ra == 0 && !(Cut(i, j) && Cut(i - 1, j))) return (rb * 2 < n ? b - rb : b - rb + n) * w + a;
            return b * w + a;
        }
        uint Vertex(int q)
        {
            if (number[q] >= 0) return (uint)number[q];
            int a = q % w, b = q / w;
            double x = g.X(i0) + a * fine, y = g.Y(j0) + b * fine;
            bool corner = a % n == 0 && b % n == 0, onRim = rim[q] == 0;
            float z = corner ? t.At(i0 + a / n, j0 + b / n) : (float)t.Height(x, y);
            if (!onRim && shift[q] != 0) { var (nx, ny) = outward(q); x += nx * shift[q]; y += ny * shift[q]; }
            number[q] = so.Count;
            pos.Add((float)x); pos.Add((float)y); pos.Add(z);
            so.Add(onRim ? Confidence.Terrain : sure[q]); ko.Add(kind[q]); ro.Add((byte)Math.Round(255 * (1 - Smooth(rim[q] / (double)n))));
            return (uint)number[q];
        }
        void Add(int a, int b, int c)
        {
            if (a == b || b == c || a == c) return;
            uint x = Vertex(a), y = Vertex(b), z = Vertex(c);
            tri.Add(x); tri.Add(y); tri.Add(z);
        }
        foreach (uint k in cells)
        {
            int a0 = ((int)k % g.Nx - i0) * n, b0 = ((int)k / g.Nx - j0) * n;
            for (int b = b0; b < b0 + n; b++)
                for (int a = a0; a < a0 + n; a++)
                {
                    int p = Snap(a, b), q = Snap(a + 1, b), r = Snap(a + 1, b + 1), s = Snap(a, b + 1);
                    Add(p, q, r); Add(p, r, s);
                }
        }
        return new(cells, [.. pos], [.. so], [.. ko], [.. ro], [.. tri]);
    }
}
