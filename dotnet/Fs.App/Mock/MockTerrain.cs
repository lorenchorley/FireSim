// Stand-in ground for the demo engine: the 'escarpment' shape of src/data/syntheticTerrain.ts and a simplified slope,
// aspect and landform derivation. NOT the port of src/terrain (lanes D1 and P1); it goes when those are wired in.
namespace Fs.App.Mock;

internal static class MockTerrain
{
    public const string Source = "Synthetic escarpment terrain (procedural, not a real place)";

    private static double Hash2(int ix, int iy, int seed)
    {
        unchecked
        {
            var h = ix * 0x27d4eb2d ^ iy * 0x165667b1 ^ seed * (int)0x9e3779b1u;
            h = (h ^ (int)((uint)h >> 15)) * (int)0x85ebca6bu;
            h = (h ^ (int)((uint)h >> 13)) * (int)0xc2b2ae35u;
            h ^= (int)((uint)h >> 16);
            return (uint)h / 4294967296.0;
        }
    }

    private static double ValueNoise2(double x, double y, int seed)
    {
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        var u = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        var v = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        var a = Hash2(ix, iy, seed);
        var b = Hash2(ix + 1, iy, seed);
        var c = Hash2(ix, iy + 1, seed);
        var d = Hash2(ix + 1, iy + 1, seed);
        var top = a + (b - a) * u;
        var bot = c + (d - c) * u;
        return (top + (bot - top) * v) * 2 - 1;
    }

    private static double Fbm(double x, double y, double wavelength, int octaves, int seed)
    {
        double sum = 0, amp = 1, norm = 0, f = 1 / wavelength;
        for (var o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise2(x * f + o * 17.31, y * f - o * 11.17, seed + o * 101);
            norm += amp;
            amp *= 0.5;
            f *= 2;
        }

        return sum / norm;
    }

    private static double Ridged(double x, double y, double wavelength, int octaves, int seed)
    {
        double sum = 0, amp = 1, norm = 0, f = 1 / wavelength;
        for (var o = 0; o < octaves; o++)
        {
            var n = 1 - Math.Abs(ValueNoise2(x * f + o * 5.7, y * f + o * 3.1, seed + o * 57));
            sum += amp * n * n;
            norm += amp;
            amp *= 0.5;
            f *= 2;
        }

        return sum / norm;
    }

    private static double CarveGullies(double z, double along, double into, double spacing, double width, double length, int seed, double zMouth, double zHead)
    {
        const double fadeLength = 120, gradientBelow = 0.15;
        if (into <= -fadeLength) return z;
        var cell = (int)Math.Floor(along / spacing);
        var fade = into >= 0 ? 1 : Units.Smoothstep(-fadeLength, 0, into);
        var output = z;
        for (var c = cell - 1; c <= cell + 1; c++)
        {
            var centre = (c + 0.2 + 0.6 * Hash2(c, 7, seed)) * spacing;
            var len = length * (0.5 + 0.8 * Hash2(c, 13, seed));
            var w = width * (0.7 + 0.6 * Hash2(c, 19, seed));
            var axis = centre + 0.35 * w * Math.Sin(into / (0.3 * len + 1) + c);
            var across = (along - axis) / w;
            if (across > 4 || across < -4) continue;
            var t = into / len;
            var floor = t >= 0 ? zMouth + (zHead - zMouth) * Math.Pow(t, 1.3) : zMouth + gradientBelow * into;
            if (floor >= output) continue;
            output -= (output - floor) * Math.Exp(-across * across) * fade;
        }

        return output;
    }

    private static double Escarpment(double x, double y, int seed)
    {
        var edgeX = -300 + 450 * Fbm(0, y, 3000, 3, seed + 1);
        var d = x - edgeX;
        var plateau = 1000 + 12 * Fbm(x, y, 1500, 3, seed + 2) + 0.004 * d;
        var cliffDrop = 250 * Units.Smoothstep(0, -70, d);
        var below = d < -70 ? -d - 70 : 0;
        var slopeDrop = 260 * (1 - Math.Exp(-below / 700));
        var valleyMask = Units.Smoothstep(-300, -1500, d);
        var dissection = valleyMask * (70 * Ridged(x, y, 1400, 4, seed + 3) - 35) + 15 * Fbm(x, y, 600, 3, seed + 4) * (1 - valleyMask);
        var z = plateau - cliffDrop - slopeDrop + dissection;
        const double mouthD = -150;
        var zMouth = plateau - 250 - 260 * (1 - Math.Exp(-(-mouthD - 70) / 700)) - 8;
        return CarveGullies(z, y, d - mouthD, 850, 90, 900, seed + 5, zMouth, plateau);
    }

    public static float[] Elevation(GridSpec g, int seed = 1)
    {
        var output = new float[g.Nx * g.Ny];
        for (var j = 0; j < g.Ny; j++)
            for (var i = 0; i < g.Nx; i++)
                output[j * g.Nx + i] = (float)Escarpment(g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize, seed);
        return output;
    }

    /// <summary>Simplified derivation, good enough to draw and to drive the demo fire.</summary>
    public static Terrain Build(GridSpec g, float[] z)
    {
        int nx = g.Nx, ny = g.Ny, n = nx * ny;
        var slope = new float[n];
        var aspect = new float[n];
        var dzdx = new float[n];
        var dzdy = new float[n];
        var tpi = new float[n];
        var curvature = new float[n];
        var landform = new byte[n];
        var h = (float)g.CellSize;
        var r = Math.Max(1, (int)Math.Round(300 / g.CellSize));
        double min = double.PositiveInfinity, max = double.NegativeInfinity;

        // Summed-area table for the mean height within ~300 m.
        var sum = new double[(nx + 1) * (ny + 1)];
        for (var j = 0; j < ny; j++)
            for (var i = 0; i < nx; i++)
                sum[(j + 1) * (nx + 1) + i + 1] = z[j * nx + i] + sum[j * (nx + 1) + i + 1] + sum[(j + 1) * (nx + 1) + i] - sum[j * (nx + 1) + i];

        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                var k = j * nx + i;
                int il = i > 0 ? k - 1 : k, ir = i < nx - 1 ? k + 1 : k, jd = j > 0 ? k - nx : k, ju = j < ny - 1 ? k + nx : k;
                dzdx[k] = (z[ir] - z[il]) / (h * ((i < nx - 1 ? 1 : 0) + (i > 0 ? 1 : 0)));
                dzdy[k] = (z[ju] - z[jd]) / (h * ((j < ny - 1 ? 1 : 0) + (j > 0 ? 1 : 0)));
                var grad = double.Hypot(dzdx[k], dzdy[k]);
                slope[k] = (float)(Math.Atan(grad) * Units.RAD);
                aspect[k] = grad > 1e-4 ? (float)Units.WrapDeg(Math.Atan2(-dzdx[k], -dzdy[k]) * Units.RAD) : float.NaN;
                curvature[k] = -(z[il] + z[ir] + z[jd] + z[ju] - 4 * z[k]) / (h * h);
                int i0 = Math.Max(0, i - r), i1 = Math.Min(nx, i + r + 1), j0 = Math.Max(0, j - r), j1 = Math.Min(ny, j + r + 1);
                var mean = (sum[j1 * (nx + 1) + i1] - sum[j0 * (nx + 1) + i1] - sum[j1 * (nx + 1) + i0] + sum[j0 * (nx + 1) + i0]) / ((i1 - i0) * (j1 - j0));
                tpi[k] = (float)(z[k] - mean);
                var lf = slope[k] > 55 ? Landform.Cliff
                    : tpi[k] > 25 ? Landform.Ridge
                    : tpi[k] < -25 ? (slope[k] < 8 ? Landform.ValleyFloor : Landform.Gully)
                    : slope[k] < 5 ? Landform.Flat
                    : tpi[k] > 8 ? Landform.UpperSlope
                    : tpi[k] < -8 ? Landform.LowerSlope
                    : Landform.MidSlope;
                landform[k] = (byte)lf;
                min = Math.Min(min, z[k]);
                max = Math.Max(max, z[k]);
            }
        }

        return new Terrain
        {
            Grid = g, Elevation = z, SlopeDeg = slope, AspectDeg = aspect, Dzdx = dzdx, Dzdy = dzdy, Tpi = tpi,
            Curvature = curvature, Landform = landform, MinElevation = min, MaxElevation = max, Source = Source,
        };
    }
}
