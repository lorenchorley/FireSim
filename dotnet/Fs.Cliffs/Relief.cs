// What the photo adds to a wall: for each pixel, how far the rock stands out from the terrain (m, horizontally). Only detail that is finer than the 10 m
// terrain can hold is kept. Broader differences are the depth network's error or the camera's, and there the terrain is right: so the photo
// has no say in where a wall stands or how it leans.
namespace Fs.Cliffs;

public sealed class Relief
{
    /// <summary>Detail finer than the first is noise; broader than the second belongs to the terrain (standard deviations of the smoothing, m on the wall).</summary>
    public const double FinestM = 4, BroadestM = 12;
    /// <summary>Part of the measured detail that is used: the rest is mostly noise. Set on the development scenes (DESIGN.md, section 7).</summary>
    public const double Gain = 0.8;

    readonly int _w, _h;
    readonly float[] _out, _trust;

    Relief(int w, int h, float[] o, float[] trust) { _w = w; _h = h; _out = o; _trust = trust; }

    public static Relief Make(SiteTerrain t, CliffFinder cliffs, Camera c, DepthBuffer seen, DepthFit fit, PhotoReading? reading)
    {
        int w = c.Width, h = c.Height;
        var raw = new float[w * h];
        var weight = new float[w * h];
        Parallel.For(1, h - 1, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, y =>
        {
            for (int x = 1; x < w - 1; x++)
            {
                int k = y * w + x, id = seen.Id[k];
                if (id < 0 || cliffs.Label[id] == 0) continue;
                float d = seen.Depth[k], far = fit.Distance[k];
                // The edge of a wall in the photo or in the terrain: the two may show different things.
                if (Edge(seen.Depth, k, 1, d) || Edge(seen.Depth, k, w, d) || Edge(fit.Distance, k, 1, far) || Edge(fit.Distance, k, w, far)) continue;
                Vec3 ray = c.Ray(x + 0.5, y + 0.5), p = c.Position + ray * d;
                var (gx, gy) = t.Gradient(p.X, p.Y);
                var (nx, ny) = cliffs.OutwardAt(p.X, p.Y);
                Vec3 normal = new Vec3(-gx, -gy, 1).Unit();
                double facing = -ray.Dot(normal) / ray.Length, lever = nx * normal.X + ny * normal.Y;
                if (lever < 0.35 || facing < 0.05) continue;
                // A plane that moves out by m changes the distance along the ray by m * lever / (ray . normal).
                double move = (far - d) * ray.Dot(normal) / lever;
                if (Math.Abs(move) > 60) continue; // another part of the ground
                raw[k] = (float)move;
                double plants = reading?.KindAt((x + 0.5) / w, (y + 0.5) / h) switch { SurfaceKind.Water => 0.02, SurfaceKind.Plants => 0.4, _ => 1 };
                weight[k] = (float)(Math.Clamp((facing - 0.05) / 0.3, 0.05, 1) * plants);
            }
        });

        // The same smoothing in metres is a different one in pixels for each distance: a row of smoothings, and between them a straight line.
        const double first = 0.7;
        const int levels = 7;
        var smooth = new float[levels][];
        var had = new float[levels][];
        for (int i = 0; i < levels; i++) { double s = first * Math.Pow(2, i); smooth[i] = Lattice.Blur(raw, weight, w, h, s, 0.001f); had[i] = Lattice.Blur(weight, null, w, h, s); }
        double At(float[][] a, int k, double sigma)
        {
            double l = Math.Clamp(Math.Log2(sigma / first), 0, levels - 1.001);
            int i = (int)l;
            return a[i][k] + (a[i + 1][k] - a[i][k]) * (l - i);
        }
        var o = new float[w * h];
        var trust = new float[w * h];
        for (int k = 0; k < o.Length; k++)
        {
            if (weight[k] == 0) continue;
            double px = c.FocalPx / seen.Depth[k], fine = FinestM * px, broad = BroadestM * px;
            o[k] = (float)(Gain * (At(smooth, k, fine) - At(smooth, k, broad)));
            trust[k] = weight[k] * (float)Math.Clamp(At(had, k, broad) * 3, 0, 1);
        }
        return new(w, h, o, trust);
    }

    static bool Edge(float[] d, int k, int step, float z) => !(Math.Abs(d[k - step] - z) < 0.03f * z && Math.Abs(d[k + step] - z) < 0.03f * z);

    /// <summary>How far out (m), and how much it can be trusted (0 to 1), at a place in the picture.</summary>
    public (float Out, float Trust) At(double u, double v)
    {
        double fx = Math.Clamp(u - 0.5, 0, _w - 1.001), fy = Math.Clamp(v - 0.5, 0, _h - 1.001);
        int i = (int)fx, j = (int)fy, k = j * _w + i;
        double tx = fx - i, ty = fy - j, sum = 0, all = 0, trust = 0;
        foreach (var (q, m) in (ReadOnlySpan<(int, double)>)[(k, (1 - tx) * (1 - ty)), (k + 1, tx * (1 - ty)), (k + _w, (1 - tx) * ty), (k + _w + 1, tx * ty)])
        {
            if (_trust[q] == 0) continue;
            sum += m * _out[q]; all += m; trust += m * _trust[q];
        }
        return all > 0.2 ? ((float)(sum / all), (float)trust) : (0, 0);
    }
}
