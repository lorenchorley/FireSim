// Turns the network's nearness into metres with the terrain: 1/distance = a * nearness + b, first for the whole picture, then with a and b that change
// slowly over it. Robust: parts where the photo and the terrain show different things (trees near the camera, a corner moved by a few pixels) lose weight.
namespace Fs.Cliffs;

public sealed class DepthFit
{
    /// <summary>Distance along the camera's axis for each pixel; infinity for sky.</summary>
    public required float[] Distance { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>Correlation of nearness with 1/distance of the terrain over the used pixels, before any fit.</summary>
    public required double Correlation { get; init; }
    /// <summary>Median of |photo - terrain| / terrain after the fit for the whole picture.</summary>
    public required double MedianError { get; init; }

    public const double MinCorrelation = 0.5, MaxMedianError = 0.25;

    /// <summary>Ground nearer than this (m) takes no part in the fit: trees and the edge of the lookout are not in the 10 m terrain, and they are a large part of the picture there.</summary>
    public const double NearM = 150;

    /// <param name="terrain">The terrain seen from the camera, at the size of the nearness map.</param>
    /// <param name="use">Pixels that may be used, or null for all.</param>
    public static DepthFit Make(Nearness near, DepthBuffer terrain, bool[]? use = null)
    {
        int w = near.Width, h = near.Height;
        if (terrain.Width != w || terrain.Height != h) throw new ArgumentException("The two maps must have the same size.");
        var at = new List<int>();
        for (int y = 2; y < h - 2; y++)
            for (int x = 2; x < w - 2; x++)
            {
                int k = y * w + x;
                if (terrain.Id[k] < 0 || use?[k] == false) continue;
                float z = terrain.Depth[k];
                if (z < NearM || z > 8000 || Jump(terrain.Depth, k, 2, z) || Jump(terrain.Depth, k, 2 * w, z)) continue;
                at.Add(k);
            }
        if (at.Count < 500) throw new CliffException("Too little of the photo shows known ground.");

        float[] n = near.Values, d = terrain.Depth;
        double mn = 0, mq = 0;
        foreach (int k in at) { mn += n[k]; mq += 1 / d[k]; }
        mn /= at.Count; mq /= at.Count;
        double nn = 0, nq = 0, qq = 0;
        foreach (int k in at) { double a = n[k] - mn, b = 1 / d[k] - mq; nn += a * a; nq += a * b; qq += b * b; }
        double corr = nn > 0 && qq > 0 ? nq / Math.Sqrt(nn * qq) : 0;

        // Whole picture. Errors count relative to the distance.
        double slope = nn > 0 ? nq / nn : 0, shift = mq - slope * mn;
        var error = new double[at.Count];
        double scale = 0;
        for (int turn = 0; turn < 12; turn++)
        {
            for (int i = 0; i < at.Count; i++) error[i] = Math.Abs((slope * n[at[i]] + shift) * d[at[i]] - 1);
            var sorted = (double[])error.Clone(); Array.Sort(sorted);
            scale = Math.Max(0.004, sorted[sorted.Length / 2]);
            double s1 = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int i = 0; i < at.Count; i++)
            {
                double u = error[i] / (3 * scale), ww = d[at[i]] / (1 + u * u), x = n[at[i]], y = 1 / d[at[i]];
                ww *= d[at[i]];
                s1 += ww; sx += ww * x; sy += ww * y; sxx += ww * x * x; sxy += ww * x * y;
            }
            double det = s1 * sxx - sx * sx;
            if (det <= 0) break;
            slope = (s1 * sxy - sx * sy) / det; shift = (sy - slope * sx) / s1;
        }
        double median = scale;

        // Slow change over the picture, on a coarse grid of places, held to the whole-picture values.
        int step = Math.Max(16, w / 40);
        int cw = w / step + 2, ch = h / step + 2;
        double sigma = 0.07 * w;
        var ga = new double[cw * ch];
        var gb = new double[cw * ch];
        double spread = Math.Sqrt(nn / at.Count);
        // Collected on small blocks first: the sums are the same and the work is a hundred times less.
        const int Block = 8;
        int bw = w / Block + 1, bh = h / Block + 1;
        var m = new double[bw * bh, 5];
        foreach (int k in at)
        {
            double e = (slope * n[k] + shift) * d[k] - 1, u = e / (4 * scale + 0.02), ww = 1 / ((1 + u * u) * (1 + u * u)) * d[k] * d[k], x = n[k] - mn, y = 1 / d[k] - (slope * n[k] + shift);
            int b = k / w / Block * bw + k % w / Block;
            m[b, 0] += ww; m[b, 1] += ww * x; m[b, 2] += ww * y; m[b, 3] += ww * x * x; m[b, 4] += ww * x * y;
        }
        double all = 0;
        for (int b = 0; b < bw * bh; b++) all += m[b, 0];
        double hold = all * 0.01;
        for (int cy = 0; cy < ch; cy++)
            for (int cx = 0; cx < cw; cx++)
            {
                double s1 = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
                for (int by = 0; by < bh; by++)
                    for (int bx = 0; bx < bw; bx++)
                    {
                        double dx = (bx + 0.5) * Block - cx * step, dy = (by + 0.5) * Block - cy * step, r2 = (dx * dx + dy * dy) / (2 * sigma * sigma);
                        if (r2 > 6) continue;
                        double g = Math.Exp(-r2);
                        int b = by * bw + bx;
                        s1 += g * m[b, 0]; sx += g * m[b, 1]; sy += g * m[b, 2]; sxx += g * m[b, 3]; sxy += g * m[b, 4];
                    }
                // correction y = a x + b, pulled to zero
                s1 += hold; sxx += hold * spread * spread * 4;
                double det = s1 * sxx - sx * sx;
                double a = det > 0 ? (s1 * sxy - sx * sy) / det : 0;
                a = Math.Clamp(a, -0.5 * Math.Abs(slope), Math.Abs(slope));
                ga[cy * cw + cx] = a; gb[cy * cw + cx] = (sy - a * sx) / s1;
            }

        var o = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double fx = (double)x / step, fy = (double)y / step;
                int i = (int)fx, j = (int)fy, c = j * cw + i;
                double tx = fx - i, ty = fy - j;
                double a = (ga[c] * (1 - tx) + ga[c + 1] * tx) * (1 - ty) + (ga[c + cw] * (1 - tx) + ga[c + cw + 1] * tx) * ty;
                double b = (gb[c] * (1 - tx) + gb[c + 1] * tx) * (1 - ty) + (gb[c + cw] * (1 - tx) + gb[c + cw + 1] * tx) * ty;
                double q = slope * n[y * w + x] + shift + a * (n[y * w + x] - mn) + b;
                o[y * w + x] = q > 1e-5 ? (float)(1 / q) : float.PositiveInfinity;
            }
        return new DepthFit { Distance = o, Width = w, Height = h, Correlation = corr, MedianError = median };
    }

    /// <summary>The ground jumps by more than 5 % between two pixels on both sides.</summary>
    static bool Jump(float[] d, int k, int step, float z)
    {
        float a = k - step >= 0 ? d[k - step] : z, b = k + step < d.Length ? d[k + step] : z;
        return !(Math.Abs(a - z) < 0.05f * z && Math.Abs(b - z) < 0.05f * z);
    }
}
