// A drawn picture of the application's real terrain, with a known camera, and with a known shape added to its cliffs: flat layers that stand out or
// lie back, at fixed heights. The shape, the choice of the place and the drawing are this file's own code, so that they do not repeat a fault of the library.
using System.Collections.Concurrent;
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

public sealed class Scene
{
    public const int W = 1200, H = 800;
    public static readonly string[] Development = ["grose/0", "grose/1", "kanangra/0", "kanangra/1"];
    public static readonly string[] Judged = ["katoomba/0", "katoomba/1", "tomah/0", "tomah/1", "budawangs/0", "budawangs/1"];

    static readonly Lock Gate = new();
    static Scene? _last; // one scene is about 100 MB: only the last one is kept
    static readonly ConcurrentDictionary<string, Lazy<SiteTerrain>> Sites = new();
    public static Scene Get(string name) { lock (Gate) { if (_last?.Name != name) { _last = null; _last = new Scene(name); } return _last; } }
    public static SiteTerrain Site(string id) => Sites.GetOrAdd(id, n => new(() => SiteTerrain.Load(Path.Combine(Root(), "public", "demo", n)))).Value;

    public static string Root()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent) if (Directory.Exists(Path.Combine(d.FullName, "public", "demo"))) return d.FullName;
        throw new DirectoryNotFoundException("public/demo was not found above the tests.");
    }

    public string Name { get; }
    public SiteTerrain Terrain { get; }
    public Camera Camera { get; }
    public Picture Photo { get; }
    /// <summary>True distance along the camera's axis for each pixel; infinity for sky.</summary>
    public float[] Depth { get; }
    /// <summary>Square of the terrain in each pixel (of the plain square that the shape was added to); -1 for sky.</summary>
    public int[] Square { get; }
    /// <summary>The squares whose shape was changed, as fine triangles.</summary>
    public Shape Truth { get; } = new();
    public HashSet<int> Changed { get; } = [];
    readonly int _seed;
    readonly double[] _bandTop, _bandOut, _bandShade;

    Scene(string name)
    {
        Name = name;
        var part = name.Split('/');
        Terrain = Site(part[0]);
        _seed = name.Aggregate(17, (a, c) => a * 31 + c) & 0x7fffffff;
        var random = new Random(_seed);
        var top = new List<double>(); var bandOut = new List<double>(); var shade = new List<double>();
        for (double z = -50; z < 2300; z += 5 + random.NextDouble() * 14) { top.Add(z); bandOut.Add(-3 + 6 * random.NextDouble()); shade.Add(0.75 + 0.5 * random.NextDouble()); }
        (_bandTop, _bandOut, _bandShade) = ([.. top], [.. bandOut], [.. shade]);
        Camera = Choose(random, int.Parse(part[1]));
        AddShape();
        (Photo, Depth, Square) = Draw(random);
        if (Environment.GetEnvironmentVariable("FS_CLIFFS_PICTURES") is { } folder) File.WriteAllBytes(Path.Combine(folder, $"scene-{name.Replace('/', '-')}.png"), Photo.ToPng());
    }

    double Steep(double x, double y, double reach) { var (gx, gy) = Terrain.Gradient(x, y, reach); return Math.Atan(Math.Sqrt(gx * gx + gy * gy)) * 180 / Math.PI; }

    /// <summary>A lookout 350 to 900 m in front of a high steep wall, with a free view of it and the horizon in the picture.</summary>
    Camera Choose(Random random, int number)
    {
        var g = Terrain.Grid;
        var found = new List<(double Score, Camera C)>();
        for (int attempt = 0; attempt < 60000 && found.Count < 40; attempt++)
        {
            double x = g.X(random.Next(120, g.Nx - 120)), y = g.Y(random.Next(120, g.Ny - 120));
            if (Steep(x, y, 10) < 58) continue;
            var (gx, gy) = Terrain.Gradient(x, y, 15);
            double turn = (random.NextDouble() - 0.5) * 1.2, a = Math.Atan2(-gx, -gy) + turn, far = 350 + 550 * random.NextDouble();
            double ex = x + Math.Sin(a) * far, ey = y + Math.Cos(a) * far, ez = Terrain.Height(ex, ey) + 2, z = Terrain.Height(x, y);
            if (ez < z - 50 || ez > z + 160) continue;
            bool free = true;
            for (double t = 0.12; t < 0.93 && free; t += 0.02) free = ez + (z - ez) * t > Terrain.Height(ex + (x - ex) * t, ey + (y - ey) * t) + 1;
            if (!free) continue;
            double focal = 850 + 350 * random.NextDouble();
            var c = Camera.LookAt(new(ex, ey, ez), new(x, y, z + 25), focal, W, H) with { RollDeg = -1.5 + 3 * random.NextDouble() };
            int cliff = 0, sky = 0;
            for (int j = 0; j < 20; j++)
                for (int i = 0; i < 30; i++)
                {
                    var ray = c.Ray((i + 0.5) * W / 30, (j + 0.5) * H / 20);
                    double d = Terrain.Cast(c.Position, ray, PoseSolver.NearM);
                    if (double.IsInfinity(d)) { sky++; continue; }
                    if (d < 1500 && Steep(c.Position.X + ray.X * d, c.Position.Y + ray.Y * d, 8) > 50) cliff++;
                }
            if (sky is < 45 or > 330 || cliff < 45) continue;
            found.Add((cliff, c));
        }
        if (found.Count < 2) throw new InvalidOperationException($"No place for a picture was found at {Name} ({found.Count}).");
        found.Sort((a, b) => b.Score.CompareTo(a.Score));
        // The two pictures of a site must not show the same wall.
        var first = found[0].C;
        return number == 0 ? first : (found.Find(f => (f.C.Position - first.Position).Length > 500 || Math.Abs(Camera.AngleDiff(f.C.YawDeg, first.YawDeg)) > 60) is { C: not null } o ? o : found[^1]).C;
    }

    /// <summary>How far the wall is moved out at a place: by layer, a little different along the wall, and only where the ground is steep.</summary>
    double Out(double x, double y, double z)
    {
        double slope = Steep(x, y, 7), s = Math.Clamp((slope - 42) / 14, 0, 1);
        s = s * s * (3 - 2 * s);
        if (s == 0) return 0;
        double level = z + 1.5 * Math.Sin(x / 47) + 1.5 * Math.Sin(y / 53);
        int b = Array.BinarySearch(_bandTop, level);
        if (b < 0) b = Math.Max(1, ~b);
        b = Math.Clamp(b, 1, _bandTop.Length - 1);
        double blend = Math.Clamp((level - _bandTop[b - 1]) / 1.2, 0, 1);
        double o = _bandOut[Math.Max(0, b - 1)] * (1 - blend) + _bandOut[b] * blend;
        return s * (o * (1 + 0.4 * Math.Sin(x / 31 + b) * Math.Cos(y / 27)) + 1.2 * Math.Sin((x + y) / 9));
    }

    void AddShape()
    {
        var g = Terrain.Grid;
        const int n = 8;
        var c = Camera;
        for (int j = 3; j < g.Ny - 4; j++)
            for (int i = 3; i < g.Nx - 4; i++)
            {
                double x = g.X(i), y = g.Y(j), dx = x - c.Position.X, dy = y - c.Position.Y;
                if (dx * dx + dy * dy > 2000 * 2000 || dx * dx + dy * dy < 80 * 80 || Math.Abs(Camera.AngleDiff(Math.Atan2(dx, dy) * 180 / Math.PI, c.YawDeg)) > c.HorizontalFieldDeg / 2 + 6) continue;
                bool steep = false;
                for (int b = 0; b <= 2 && !steep; b++) for (int a = 0; a <= 2; a++) if (Steep(x + a * 5, y + b * 5, 7) > 42) { steep = true; break; }
                if (steep) Changed.Add(j * g.Nx + i);
            }
        Vec3 At(double x, double y)
        {
            double z = Terrain.Height(x, y);
            var (gx, gy) = Terrain.Gradient(x, y, 15);
            double l = Math.Sqrt(gx * gx + gy * gy), o = l > 0 ? Out(x, y, z) : 0;
            return o == 0 ? new(x, y, z) : new(x - gx / l * o, y - gy / l * o, z);
        }
        var p = new Vec3[(n + 1) * (n + 1)];
        foreach (int k in Changed)
        {
            double x0 = g.X(k % g.Nx), y0 = g.Y(k / g.Nx), f = g.CellSize / n;
            for (int b = 0; b <= n; b++) for (int a = 0; a <= n; a++) p[b * (n + 1) + a] = At(x0 + a * f, y0 + b * f);
            for (int b = 0; b < n; b++)
                for (int a = 0; a < n; a++)
                {
                    int q = b * (n + 1) + a;
                    Truth.Add((p[q], p[q + 1], p[q + n + 2], k)); Truth.Add((p[q], p[q + n + 2], p[q + n + 1], k));
                }
        }
    }

    static double Noise(double x, double y, int seed)
    {
        static double At(int x, int y, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535.0; }
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
        double tx = x - i, ty = y - j;
        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
        return (At(i, j, seed) * (1 - tx) + At(i + 1, j, seed) * tx) * (1 - ty) + (At(i, j + 1, seed) * (1 - tx) + At(i + 1, j + 1, seed) * tx) * ty;
    }

    (Picture, float[], int[]) Draw(Random random)
    {
        var c = Camera;
        var g = Terrain.Grid;
        var b = new DepthBuffer(W, H);
        b.AddTerrain(c, Terrain, PoseSolver.NearM, Changed.Contains);
        int first = g.Nx * g.Ny;
        for (int t = 0; t < Truth.Count; t++) { var (p0, p1, p2, _) = Truth[t]; b.Add(c, c.Sighted(p0), c.Sighted(p1), c.Sighted(p2), first + t); }
        double sun = c.YawDeg * Math.PI / 180 + Math.PI + 0.9;
        Vec3 light = new Vec3(Math.Sin(sun) * 0.7, Math.Cos(sun) * 0.7, 0.72).Unit();
        var p = new Picture(W, H);
        var square = new int[W * H];
        for (int k = 0; k < W * H; k++)
        {
            int u = k % W, v = k / W, id = b.Id[k];
            double red, green, blue;
            if (id < 0)
            {
                square[k] = -1;
                double cloud = 0.6 * Noise(u / 190.0, v / 60.0, 5) + 0.4 * Noise(u / 60.0, v / 25.0, 6);
                (red, green, blue) = (185 + 50 * cloud, 205 + 35 * cloud, 232 + 12 * cloud);
            }
            else
            {
                Vec3 normal;
                if (id < first)
                {
                    square[k] = id;
                    var (gx, gy) = Terrain.Gradient(g.X(id % g.Nx) + 5, g.Y(id / g.Nx) + 5);
                    normal = new Vec3(-gx, -gy, 1).Unit();
                }
                else { var t = Truth[id - first]; square[k] = t.Square; normal = (t.B - t.A).Cross(t.C - t.A).Unit(); }
                double d = b.Depth[k];
                Vec3 at = c.Position + c.Ray(u + 0.5, v + 0.5) * d;
                double lit = 0.35 + 0.65 * Math.Max(0, normal.Dot(light)), grain = 0.6 * Noise(at.X / 3 + at.Z / 2, at.Y / 3 - at.Z / 2, 7) + 0.4 * Noise(at.X + at.Z, at.Y - at.Z, 8);
                if (normal.Z < 0.6)
                {
                    int l = Array.BinarySearch(_bandTop, at.Z); l = Math.Clamp(l < 0 ? ~l : l, 0, _bandShade.Length - 1);
                    lit *= _bandShade[l] * (0.8 + 0.4 * grain);
                    (red, green, blue) = (205 * lit, 160 * lit, 115 * lit);
                }
                else { lit *= 0.55 + 0.9 * grain; (red, green, blue) = (88 * lit, 108 * lit, 62 * lit); }
                double haze = 1 - Math.Exp(-d / 7000);
                (red, green, blue) = (red + (178 - red) * haze, green + (196 - green) * haze, blue + (220 - blue) * haze);
            }
            double n = (random.NextDouble() - 0.5) * 8;
            p.Rgb[k * 3] = (byte)Math.Clamp(red + n, 0, 255); p.Rgb[k * 3 + 1] = (byte)Math.Clamp(green + n, 0, 255); p.Rgb[k * 3 + 2] = (byte)Math.Clamp(blue + n, 0, 255);
        }
        return (p, b.Depth, square);
    }

    /// <summary>
    /// What a depth network would say if it were good: the true distances through an unknown scale and offset, a smooth bend of 5 % and noise of 0.3 %
    /// (one standard deviation, on spots of about 3 pixels). Sky: 0.
    /// </summary>
    public Nearness DistortedTruth()
    {
        var random = new Random(_seed + 1);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        int nw = W / 3 + 2, nh = H / 3 + 2;
        var noise = new double[nw * nh];
        for (int k = 0; k < noise.Length; k++) noise[k] = 0.003 * Normal();
        var v = new float[W * H];
        for (int k = 0; k < v.Length; k++)
        {
            if (!float.IsFinite(Depth[k])) continue;
            int x = k % W, y = k / W;
            double bend = 0.05 * Math.Sin(2 * Math.PI * (x / (double)W * 0.8 + 0.1)) * Math.Cos(2 * Math.PI * (y / (double)H * 0.6 + 0.2));
            double tx = x % 3 / 3.0, ty = y % 3 / 3.0;
            int q = y / 3 * nw + x / 3;
            double e = (noise[q] * (1 - tx) + noise[q + 1] * tx) * (1 - ty) + (noise[q + nw] * (1 - tx) + noise[q + nw + 1] * tx) * ty;
            v[k] = (float)(4100 / Depth[k] * (1 + bend) * (1 + e) + 1.7);
        }
        return new(W, H, v, "distorted truth", "1", new string('0', 64));
    }

    /// <summary>A start that is wrong by 8 degrees of direction, 3 of tilt, 1 of roll (the solver starts from level), 10 % of lens and 15 m of place.</summary>
    public PoseStart WrongStart()
    {
        var random = new Random(_seed + 2);
        double a = random.NextDouble() * 2 * Math.PI, s = random.Next(2) * 2 - 1;
        return new(new(Camera.Position.X + 15 * Math.Sin(a), Camera.Position.Y + 15 * Math.Cos(a), Camera.Position.Z), Camera.YawDeg + 8 * s, Camera.PitchDeg - 3 * s, Camera.FocalPx * (1 + 0.1 * s), 15, false);
    }

    /// <summary>Four points on gentle ground, one in each quarter of the picture where there is one, with 2 pixels of error in the marking.</summary>
    public List<MarkedPoint> Marks()
    {
        var random = new Random(_seed + 3);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var o = new List<(int U, MarkedPoint P)>();
        for (int attempt = 0; attempt < 200000 && o.Count < 4; attempt++)
        {
            int u = random.Next(20, W - 20), v = random.Next(20, H - 20), k = v * W + u;
            if (Square[k] < 0 || Changed.Contains(Square[k]) || Depth[k] < 200 || Depth[k] > 5000) continue;
            if (o.Exists(q => Math.Abs(q.U - u) < W / 6)) continue;
            Vec3 at = Camera.Position + Camera.Ray(u + 0.5, v + 0.5) * Depth[k];
            if (Steep(at.X, at.Y, 5) > 35) continue;
            o.Add((u, new(u + 0.5 + 2 * Normal(), v + 0.5 + 2 * Normal(), at.X, at.Y)));
        }
        return o.ConvertAll(q => q.P);
    }

    /// <summary>
    /// Horizontal distance (RMS, m) from the true shape, for the made surface and for the plain terrain, over the same places: those that the surface calls
    /// "seen". Each wall is looked at square on, in steps of 45 degrees, with 1 m pixels. Steps of over 20 m are other walls behind, and are left out.
    /// Also: how the movement that was made goes with the true one (correlation), and how large it is (standard deviation, m).
    /// </summary>
    public (double Made, double Plain, int Pixels, double Correlation, double Spread) ShapeError(CliffMesh mesh, CliffFinder cliffs, Confidence wanted = Confidence.Seen)
    {
        double sm = 0, sp = 0, st = 0, sq = 0, mt = 0, mq = 0; int n = 0;
        var cut = new HashSet<int>(mesh.Cells.Select(q => (int)q));
        var g = Terrain.Grid;
        var dir = new int[mesh.TriangleCount];
        for (int t = 0; t < dir.Length; t++)
        {
            uint v = mesh.Triangles[t * 3];
            var p = mesh.At(v);
            var (nx, ny) = cliffs.OutwardAt(p.X, p.Y);
            dir[t] = mesh.Sure[v] == wanted && mesh.Sure[mesh.Triangles[t * 3 + 1]] == wanted && mesh.Sure[mesh.Triangles[t * 3 + 2]] == wanted ? (int)Math.Round(Camera.Angle360(Math.Atan2(nx, ny) * 180 / Math.PI) / 45) % 8 : -1;
        }
        for (int s = 0; s < 8; s++)
        {
            double a = s * Math.PI / 4;
            Vec3 forward = new(-Math.Sin(a), -Math.Cos(a), 0), right = new(-Math.Cos(a), Math.Sin(a), 0), down = new(0, 0, -1);
            double l = double.MaxValue, r = double.MinValue, lo = double.MaxValue, hi = double.MinValue;
            for (int t = 0; t < dir.Length; t++)
            {
                if (dir[t] != s) continue;
                var p = mesh.At(mesh.Triangles[t * 3]);
                l = Math.Min(l, p.Dot(right)); r = Math.Max(r, p.Dot(right)); lo = Math.Min(lo, p.Z); hi = Math.Max(hi, p.Z);
            }
            if (r - l < 20 || hi - lo < 10) continue;
            int w = (int)(r - l) + 1, h = (int)(hi - lo) + 1;
            Vec3 origin = right * l + new Vec3(0, 0, hi);
            DepthBuffer made = new(w, h), plain = new(w, h), truth = new(w, h);
            foreach (int k in cut.Union(Changed))
            {
                int i = k % g.Nx, j = k / g.Nx;
                Vec3 P(int i, int j) => new(g.X(i), g.Y(j), Terrain.At(i, j));
                Vec3 p0 = P(i, j), p1 = P(i + 1, j), p2 = P(i + 1, j + 1), p3 = P(i, j + 1);
                void Both(DepthBuffer b) { b.AddFlat(origin, right, down, forward, 1, p0, p1, p2, dir.Length + k); b.AddFlat(origin, right, down, forward, 1, p0, p2, p3, dir.Length + k); }
                Both(plain);
                if (!cut.Contains(k)) Both(made);
                if (!Changed.Contains(k)) Both(truth);
            }
            for (int t = 0; t < dir.Length; t++) made.AddFlat(origin, right, down, forward, 1, mesh.At(mesh.Triangles[t * 3]), mesh.At(mesh.Triangles[t * 3 + 1]), mesh.At(mesh.Triangles[t * 3 + 2]), t);
            for (int t = 0; t < Truth.Count; t++) { var (p0, p1, p2, _) = Truth[t]; truth.AddFlat(origin, right, down, forward, 1, p0, p1, p2, 0); }
            for (int k = 0; k < w * h; k++)
            {
                if (made.Id[k] < 0 || made.Id[k] >= dir.Length || dir[made.Id[k]] != s || plain.Id[k] < 0 || truth.Id[k] < 0) continue;
                double em = made.Depth[k] - truth.Depth[k], ep = plain.Depth[k] - truth.Depth[k];
                if (Math.Abs(em) > 20 || Math.Abs(ep) > 20) continue;
                sm += em * em; sp += ep * ep; n++;
                double moved = ep - em; st += ep * moved; sq += moved * moved; mt += ep; mq += moved;
            }
        }
        double spread = Math.Sqrt(sq / n - mq * mq / n / n);
        return (Math.Sqrt(sm / Math.Max(1, n)), Math.Sqrt(sp / Math.Max(1, n)), n, (st / n - mt / n * mq / n) / (spread * Math.Sqrt(sp / n - mt * mt / n / n)), spread);
    }
}

/// <summary>Triangles with their square, as 32-bit numbers.</summary>
public sealed class Shape
{
    readonly List<float> _p = []; readonly List<int> _square = [];
    public int Count => _square.Count;
    public void Add((Vec3 A, Vec3 B, Vec3 C, int Square) t)
    {
        foreach (var v in (ReadOnlySpan<Vec3>)[t.A, t.B, t.C]) { _p.Add((float)v.X); _p.Add((float)v.Y); _p.Add((float)v.Z); }
        _square.Add(t.Square);
    }
    public (Vec3 A, Vec3 B, Vec3 C, int Square) this[int t] { get { Vec3 V(int k) => new(_p[k], _p[k + 1], _p[k + 2]); return (V(t * 9), V(t * 9 + 3), V(t * 9 + 6), _square[t]); } }
}
