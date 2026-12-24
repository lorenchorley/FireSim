// Draws triangles into a depth buffer, from a camera or square on (parallel rays). For each pixel: the distance and the triangle.
namespace Fs.Cliffs;

public sealed class DepthBuffer
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Distance along the axis; infinity where nothing is seen.</summary>
    public float[] Depth { get; }
    /// <summary>Number given to the triangle; -1 where nothing is seen.</summary>
    public int[] Id { get; }

    public DepthBuffer(int width, int height)
    {
        Width = width; Height = height; Depth = new float[width * height]; Id = new int[width * height];
        Array.Fill(Depth, float.PositiveInfinity);
        Array.Fill(Id, -1);
    }

    /// <summary>A triangle seen from a camera, cut at <paramref name="near"/>.</summary>
    public void Add(Camera c, Vec3 a, Vec3 b, Vec3 d, int id, double near = 1)
    {
        Span<Vec3> q = [View(c, a), View(c, b), View(c, d)];
        if (q[0].Z < near && q[1].Z < near && q[2].Z < near) return;
        if (q[0].Z >= near && q[1].Z >= near && q[2].Z >= near) { Fill(c, q[0], q[1], q[2], id); return; }
        Span<Vec3> o = stackalloc Vec3[4];
        int n = 0;
        for (int i = 0; i < 3; i++)
        {
            Vec3 s = q[i], e = q[(i + 1) % 3];
            if (s.Z >= near) o[n++] = s;
            if (s.Z >= near != e.Z >= near) o[n++] = s + (e - s) * ((near - s.Z) / (e.Z - s.Z));
        }
        for (int i = 2; i < n; i++) Fill(c, o[0], o[i - 1], o[i], id);
    }

    static Vec3 View(Camera c, Vec3 p) { Vec3 q = p - c.Position; return new(q.Dot(c.Right), q.Dot(c.Down), q.Dot(c.Forward)); }

    void Fill(Camera c, Vec3 a, Vec3 b, Vec3 d, int id) =>
        // 1/distance is linear on the picture
        Fill(c.Width / 2.0 + c.FocalPx * a.X / a.Z, c.Height / 2.0 + c.FocalPx * a.Y / a.Z, 1 / a.Z,
            c.Width / 2.0 + c.FocalPx * b.X / b.Z, c.Height / 2.0 + c.FocalPx * b.Y / b.Z, 1 / b.Z,
            c.Width / 2.0 + c.FocalPx * d.X / d.Z, c.Height / 2.0 + c.FocalPx * d.Y / d.Z, 1 / d.Z, id, true);

    /// <summary>A triangle seen square on: a pixel is <paramref name="scale"/> metres, <paramref name="origin"/> is the top left corner.</summary>
    public void AddFlat(Vec3 origin, Vec3 right, Vec3 down, Vec3 forward, double scale, Vec3 a, Vec3 b, Vec3 d, int id)
    {
        Vec3 p = a - origin, q = b - origin, r = d - origin;
        Fill(p.Dot(right) / scale, p.Dot(down) / scale, p.Dot(forward), q.Dot(right) / scale, q.Dot(down) / scale, q.Dot(forward), r.Dot(right) / scale, r.Dot(down) / scale, r.Dot(forward), id, false);
    }

    void Fill(double x0, double y0, double w0, double x1, double y1, double w1, double x2, double y2, double w2, int id, bool inverse)
    {
        double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
        if (area == 0 || !double.IsFinite(area)) return;
        int xa = (int)Math.Max(0, Math.Ceiling(Math.Min(x0, Math.Min(x1, x2)) - 0.5)), xb = (int)Math.Min(Width - 1, Math.Floor(Math.Max(x0, Math.Max(x1, x2)) - 0.5));
        int ya = (int)Math.Max(0, Math.Ceiling(Math.Min(y0, Math.Min(y1, y2)) - 0.5)), yb = (int)Math.Min(Height - 1, Math.Floor(Math.Max(y0, Math.Max(y1, y2)) - 0.5));
        double inv = 1 / area;
        for (int y = ya; y <= yb; y++)
        {
            double py = y + 0.5;
            for (int x = xa; x <= xb; x++)
            {
                double px = x + 0.5;
                double l1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) * inv, l2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) * inv, l0 = 1 - l1 - l2;
                if (l0 < 0 || l1 < 0 || l2 < 0) continue;
                double w = l0 * w0 + l1 * w1 + l2 * w2;
                float z = (float)(inverse ? 1 / w : w);
                int k = y * Width + x;
                if (z < Depth[k]) { Depth[k] = z; Id[k] = id; }
            }
        }
    }

    /// <summary>
    /// Every square of the terrain as two triangles, except those in <paramref name="skip"/>. The number is the square's index.
    /// Ground nearer than <paramref name="nearM"/> is left out, as for the horizon.
    /// </summary>
    public void AddTerrain(Camera c, SiteTerrain t, double nearM, Func<int, bool>? skip = null)
    {
        var g = t.Grid;
        Vec3 P(int i, int j)
        {
            return c.Sighted(new(g.X(i), g.Y(j), t.At(i, j)));
        }
        double steep = Math.Min(80, Math.Abs(c.PitchDeg) + Math.Atan(c.Height / 2.0 / c.FocalPx) * 180 / Math.PI) * Math.PI / 180;
        double limit = Math.Atan(Math.Tan(c.HorizontalFieldDeg * Math.PI / 360) / Math.Cos(steep)) * 180 / Math.PI + 8;
        for (int j = 0; j < g.Ny - 1; j++)
            for (int i = 0; i < g.Nx - 1; i++)
            {
                double dx = g.X(i) + g.CellSize / 2 - c.Position.X, dy = g.Y(j) + g.CellSize / 2 - c.Position.Y, d2 = dx * dx + dy * dy;
                if (d2 < nearM * nearM) continue;
                if (d2 > 40000 && Math.Abs(Camera.AngleDiff(Math.Atan2(dx, dy) * 180 / Math.PI, c.YawDeg)) > limit) continue;
                int k = j * g.Nx + i;
                if (skip?.Invoke(k) == true) continue;
                Vec3 a = P(i, j), b = P(i + 1, j), e = P(i + 1, j + 1), f = P(i, j + 1);
                Add(c, a, b, e, k);
                Add(c, a, e, f, k);
            }
    }
}
