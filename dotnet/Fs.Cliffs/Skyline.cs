// Finds the line between sky and ground in a photo: for each column, the row that best splits "sky colour above, ground colour below", with a price
// on jumps between columns (dynamic programming). Works for a day picture whose top is sky; columns without sky are left out.
namespace Fs.Cliffs;

/// <param name="Row">For each column of the photo, the skyline's row in photo pixels; NaN where there is none.</param>
public sealed record Skyline(double[] Row)
{
    public int Count => Row.Count(double.IsFinite);

    public static Skyline Find(Picture photo)
    {
        var p = photo.LimitedTo(800);
        int w = p.Width, h = p.Height;
        var blue = new float[w * h];
        for (int k = 0; k < blue.Length; k++) blue[k] = p.Rgb[k * 3 + 2] + 0.5f * (p.Rgb[k * 3 + 2] - p.Rgb[k * 3 + 1]);
        double limit = Split(blue);
        double skyMean = 0, groundMean = 0; int ns = 0, ng = 0;
        foreach (float v in blue) if (v > limit) { skyMean += v; ns++; } else { groundMean += v; ng++; }
        if (ns < w || ng < w) return new(NoRows(photo.Width));
        // Far ground is pale with haze: the limit is moved towards the sky's own colour.
        skyMean /= ns; groundMean /= ng;
        limit = groundMean + (skyMean - groundMean) * 0.66;
        double half = Math.Max(8, (skyMean - groundMean) / 3);

        int window = Math.Max(12, h / 5);
        var gain = new double[w * h];
        // Ground colour above the line costs more than sky colour below it: water, haze and pale rock are common, holes in the sky are not.
        var up = new double[h + 1];
        var down = new double[h + 1];
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++)
            {
                double v = (blue[y * w + x] - limit) / half;
                up[y + 1] = up[y] + Math.Clamp(v, -3, 1); down[y + 1] = down[y] + Math.Clamp(v, -1, 0.4);
            }
            for (int y = 0; y < h; y++)
            {
                double above = up[y], below = down[Math.Min(h, y + window)] - down[y];
                double edge = up[y] - up[Math.Max(0, y - 3)] - (down[Math.Min(h, y + 3)] - down[y]);
                gain[y * w + x] = above - 0.25 * below + 3 * edge;
            }
        }
        const int reach = 14;
        const double price = 0.35;
        var best = new double[w * h];
        var from = new int[w * h];
        for (int y = 0; y < h; y++) best[y * w] = gain[y * w];
        for (int x = 1; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                double b = double.NegativeInfinity; int f = y;
                for (int d = -reach; d <= reach; d++)
                {
                    int q = y + d;
                    if (q < 0 || q >= h) continue;
                    double v = best[q * w + x - 1] - price * Math.Abs(d);
                    if (v > b) { b = v; f = q; }
                }
                best[y * w + x] = b + gain[y * w + x]; from[y * w + x] = f;
            }
        var row = new int[w];
        int r = 0;
        for (int y = 1; y < h; y++) if (best[y * w + w - 1] > best[r * w + w - 1]) r = y;
        for (int x = w - 1; x >= 0; x--) { row[x] = r; r = from[r * w + x]; }

        // A column counts when it has sky above, ground below, and a step between them that stands out.
        var o = NoRows(photo.Width);
        double sx = (double)photo.Width / w, sy = (double)photo.Height / h;
        for (int X = 0; X < photo.Width; X++)
        {
            int x = Math.Min(w - 1, (int)((X + 0.5) / sx)), y = row[x];
            if (y < 4 || y > h - 5) continue;
            double a = 0, b = 0;
            for (int k = 0; k < 4; k++) { a += blue[(y - 1 - k) * w + x]; b += blue[(y + k) * w + x]; }
            if ((a - b) / 4 > 0.3 * half) o[X] = y * sy;
        }
        return new(o);
    }

    static double[] NoRows(int n) { var o = new double[n]; Array.Fill(o, double.NaN); return o; }

    /// <summary>Otsu's limit: splits the values into two groups that differ the most.</summary>
    static double Split(float[] v)
    {
        var hist = new int[400];
        foreach (float x in v) hist[(int)Math.Clamp(x, 0, 399)]++;
        double total = v.Length, sum = 0, sumB = 0, wB = 0, best = -1, at = 128;
        for (int i = 0; i < 400; i++) sum += (double)i * hist[i];
        for (int i = 0; i < 400; i++)
        {
            wB += hist[i];
            if (wB == 0) continue;
            double wF = total - wB;
            if (wF == 0) break;
            sumB += (double)i * hist[i];
            double d = sumB / wB - (sum - sumB) / wF, s = wB * wF * d * d;
            if (s > best) { best = s; at = i + 0.5; }
        }
        return at;
    }
}
