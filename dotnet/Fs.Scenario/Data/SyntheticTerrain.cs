// src/data/syntheticTerrain.ts: deterministic made-up terrain like the sandstone ranges of NSW (shapes are in metres,
// so a coarse grid samples the same surface as a fine one).
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum SyntheticTerrainKind
{
    [Wire("escarpment")] Escarpment,
    [Wire("gorge")] Gorge,
    [Wire("ridges")] Ridges,
}

public static class SyntheticTerrain
{
    private static double Hash2(double ix, double iy, double seed)
    {
        int h = FsConv.Imul(FsConv.ToInt32(ix), 0x27d4eb2d) ^ FsConv.Imul(FsConv.ToInt32(iy), 0x165667b1) ^ FsConv.Imul(FsConv.ToInt32(seed), unchecked((int)0x9e3779b1));
        h = FsConv.Imul(h ^ (h >>> 15), unchecked((int)0x85ebca6b));
        h = FsConv.Imul(h ^ (h >>> 13), unchecked((int)0xc2b2ae35));
        h ^= h >>> 16;
        return unchecked((uint)h) / 4294967296.0;
    }

    public static double ValueNoise2(double x, double y, int seed)
    {
        double ix = Math.Floor(x);
        double iy = Math.Floor(y);
        double fx = x - ix;
        double fy = y - iy;
        double u = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        double v = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        double a = Hash2(ix, iy, seed);
        double b = Hash2(ix + 1, iy, seed);
        double c = Hash2(ix, iy + 1, seed);
        double d = Hash2(ix + 1, iy + 1, seed);
        double top = a + (b - a) * u;
        double bot = c + (d - c) * u;
        return (top + (bot - top) * v) * 2 - 1;
    }

    public static double Fbm(double x, double y, double wavelength, int octaves, int seed, double gain = 0.5)
    {
        double sum = 0;
        double amp = 1;
        double norm = 0;
        double f = 1 / wavelength;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise2(x * f + o * 17.31, y * f - o * 11.17, seed + o * 101);
            norm += amp;
            amp *= gain;
            f *= 2;
        }
        return sum / norm;
    }

    // Ridged noise in [0, 1]: sharp spurs and rounded troughs.
    private static double Ridged(double x, double y, double wavelength, int octaves, int seed)
    {
        double sum = 0;
        double amp = 1;
        double norm = 0;
        double f = 1 / wavelength;
        for (int o = 0; o < octaves; o++)
        {
            double n = 1 - Math.Abs(ValueNoise2(x * f + o * 5.7, y * f + o * 3.1, seed + o * 57));
            sum += amp * n * n;
            norm += amp;
            amp *= 0.5;
            f *= 2;
        }
        return sum / norm;
    }

    private const double GullyFade = 120;
    private const double GullyBelowMouthGradient = 0.15;

    // Lowers z towards gully floors spaced along "along", mouth at into = 0, cutting back to a head at into ≈ len.
    private static double CarveGullies(double z, double along, double into, double spacing, double width, double length, int seed, double zMouth, double zHead)
    {
        if (into <= -GullyFade) return z;
        double cell = Math.Floor(along / spacing);
        double fade = into >= 0 ? 1 : Units.Smoothstep(-GullyFade, 0, into);
        double output = z;
        for (double c = cell - 1; c <= cell + 1; c++)
        {
            double centre = (c + 0.2 + 0.6 * Hash2(c, 7, seed)) * spacing;
            double len = length * (0.5 + 0.8 * Hash2(c, 13, seed));
            double w = width * (0.7 + 0.6 * Hash2(c, 19, seed));
            double axis = centre + 0.35 * w * FsMath.Sin(into / (0.3 * len + 1) + c);
            double across = (along - axis) / w;
            if (across > 4 || across < -4) continue; // exp(-16) is negligible
            double t = into / len;
            double floor = t >= 0 ? zMouth + (zHead - zMouth) * FsMath.Pow(t, 1.3) : zMouth + GullyBelowMouthGradient * into;
            if (floor >= output) continue;
            output -= (output - floor) * FsMath.Exp(-across * across) * fade;
        }
        return output;
    }

    private static double Escarpment(double x, double y, int seed)
    {
        double edgeX = -300 + 450 * Fbm(0, y, 3000, 3, seed + 1);
        double d = x - edgeX; // metres east of the cliff edge (+ on the plateau)
        double plateau = 1000 + 12 * Fbm(x, y, 1500, 3, seed + 2) + 0.004 * d;
        double cliffDrop = 250 * Units.Smoothstep(0, -70, d);
        double below = d < -70 ? -d - 70 : 0;
        double slopeDrop = 260 * (1 - FsMath.Exp(-below / 700));
        double valleyMask = Units.Smoothstep(-300, -1500, d);
        double dissection = valleyMask * (70 * Ridged(x, y, 1400, 4, seed + 3) - 35) + 15 * Fbm(x, y, 600, 3, seed + 4) * (1 - valleyMask);
        double z = plateau - cliffDrop - slopeDrop + dissection;
        const double mouthD = -150;
        double zMouth = plateau - 250 - 260 * (1 - FsMath.Exp(-(-mouthD - 70) / 700)) - 8;
        return CarveGullies(z, y, d - mouthD, 850, 90, 900, seed + 5, zMouth, plateau);
    }

    private static double Gorge(double x, double y, int seed)
    {
        double axisY = 220 * FsMath.Sin((2 * Math.PI * x) / 4200 + 0.7) + 120 * Fbm(x, 0, 2500, 2, seed + 11);
        double s = Math.Abs(y - axisY); // distance from the creek line
        double plateau = 950 + 15 * Fbm(x, y, 1500, 3, seed + 12);
        double floor = 410 - 0.008 * x + 6 * Fbm(x, y, 400, 2, seed + 13);
        double depth = plateau - floor;
        double lower = 0.72 * depth;
        double cliff = depth - lower;
        double slopeEnd = 60 + lower / FsMath.Tan((35 * Math.PI) / 180);
        double cliffEnd = slopeEnd + cliff / FsMath.Tan((65 * Math.PI) / 180);
        double z;
        if (s <= 60) z = floor;
        else if (s <= slopeEnd)
        {
            double t = (s - 60) / (slopeEnd - 60);
            z = floor + lower * (0.3 * t + 0.7 * t * t);
        }
        else if (s <= cliffEnd) z = floor + lower + cliff * Units.Smoothstep(slopeEnd, cliffEnd, s);
        else z = plateau;
        double wall = Units.Smoothstep(60, 150, s) * (1 - Units.Smoothstep(cliffEnd + 60, cliffEnd + 260, s));
        z += wall * 25 * Fbm(x, s, 500, 3, seed + 14);
        int side = y > axisY ? 1 : -1;
        double sMouth = 0.5 * cliffEnd;
        double tm = (sMouth - 60) / (slopeEnd - 60);
        double zMouth = floor + lower * (0.3 * tm + 0.7 * tm * tm) - 5;
        return CarveGullies(z, x + side * 400, s - sMouth, 1300, 120, 1400, seed + (side > 0 ? 15 : 16), zMouth, plateau);
    }

    private static double Ridges(double x, double y, int seed)
    {
        const double wavelength = 1500;
        double xm = x + 150 * FsMath.Sin((2 * Math.PI * y) / 3200) + 80 * Fbm(0, y, 2000, 2, seed + 21);
        double phase = (2 * Math.PI * xm) / wavelength;
        double r = 0.5 + 0.5 * FsMath.Cos(phase); // 1 on crests, 0 in valleys
        double ridgeIndex = FsConv.Round(xm / wavelength);
        double along = (2 * Math.PI * y) / 2600 + 6.283 * Hash2(ridgeIndex, 3, seed);
        double crestAmp = 260 * (0.62 + 0.38 * FsMath.Cos(along)) + 20 * Fbm(xm, y, 900, 2, seed + 22);
        double @base = 620 + 30 * Fbm(x, y, 5000, 2, seed + 23);
        return @base + crestAmp * FsMath.Pow(r, 1.4) + 18 * Fbm(x, y, 350, 3, seed + 24) * (0.3 + r);
    }

    /// <summary>Elevation (m) on <paramref name="grid"/>, row-major, j = 0 south. The same for the same seed.</summary>
    public static float[] SyntheticElevation(GridSpec grid, SyntheticTerrainKind kind = SyntheticTerrainKind.Escarpment, int seed = 1)
    {
        int nx = grid.Nx, ny = grid.Ny;
        double cellSize = grid.CellSize, x0 = grid.X0, y0 = grid.Y0;
        var output = new float[nx * ny];
        Func<double, double, int, double> f = kind == SyntheticTerrainKind.Gorge ? Gorge : kind == SyntheticTerrainKind.Ridges ? Ridges : Escarpment;
        for (int j = 0; j < ny; j++)
        {
            double y = y0 + j * cellSize;
            int row = j * nx;
            for (int i = 0; i < nx; i++) output[row + i] = (float)f(x0 + i * cellSize, y, seed);
        }
        return output;
    }

    public static string SyntheticSource(SyntheticTerrainKind kind) => $"Synthetic {Wire<SyntheticTerrainKind>.Name(kind)} terrain (procedural, not a real place)";
}
