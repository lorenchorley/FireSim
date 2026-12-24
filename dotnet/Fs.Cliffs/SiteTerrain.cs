// The application's 10 m terrain, read only: heights, gradients, and the horizon seen from a place.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Fs.Cliffs;

/// <summary>The grid of src/core/grid.ts: k = j * Nx + i, i to the east, j to the north, the centre of cell (0, 0) at (X0, Y0).</summary>
public sealed record TerrainGrid(int Nx, int Ny, double CellSize, double X0, double Y0, GeoPoint Origin)
{
    public static TerrainGrid Centred(GeoPoint origin, int n, double cell) => new(n, n, cell, -(n - 1) * cell / 2, -(n - 1) * cell / 2, origin);
    public double X(int i) => X0 + i * CellSize;
    public double Y(int j) => Y0 + j * CellSize;
    public double XMax => X(Nx - 1);
    public double YMax => Y(Ny - 1);
    public bool Contains(double x, double y) => x >= X0 && y >= Y0 && x <= XMax && y <= YMax;
}

public sealed class SiteTerrain
{
    readonly float[] _z;

    public string Site { get; }
    public TerrainGrid Grid { get; }
    public ReadOnlySpan<float> Heights => _z;

    /// <summary>Keeps its own copy: nothing in this library can write to the caller's terrain.</summary>
    public SiteTerrain(string site, TerrainGrid grid, ReadOnlySpan<float> heights)
    {
        if (grid.Nx < 8 || grid.Ny < 8 || heights.Length != grid.Nx * grid.Ny) throw new CliffException("The terrain's heights do not fit its grid.");
        foreach (float v in heights) if (!float.IsFinite(v)) throw new CliffException("The terrain has points without a height.");
        Site = site; Grid = grid; _z = heights.ToArray();
    }

    /// <summary>A bundled site: dem5m.png (Terrarium code, row 0 = north) and dem5m.json (src/data/demoRasters.ts).</summary>
    public static SiteTerrain Load(string siteFolder)
    {
        using var meta = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(siteFolder, "dem5m.json")));
        var m = meta.RootElement;
        var c = m.GetProperty("centre");
        var grid = TerrainGrid.Centred(new(c.GetProperty("lat").GetDouble(), c.GetProperty("lon").GetDouble()), m.GetProperty("n").GetInt32(), m.GetProperty("cellSize").GetDouble());
        var png = Picture.Decode(File.ReadAllBytes(Path.Combine(siteFolder, "dem5m.png")));
        if (png.Width != grid.Nx || png.Height != grid.Ny) throw new CliffException("dem5m.png does not have the size that dem5m.json gives.");
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++)
            {
                var (r, g, b) = png[i, grid.Ny - 1 - j];
                z[j * grid.Nx + i] = (float)(r * 256.0 + g + b / 256.0 - 32768);
            }
        return new SiteTerrain(m.GetProperty("id").GetString()!, grid, z);
    }

    public float At(int i, int j) => _z[j * Grid.Nx + i];

    /// <summary>Straight-line interpolation inside a square of the grid; clamped at the border (sampleBilinear of the application).</summary>
    public double Height(double x, double y)
    {
        double fx = Math.Clamp((x - Grid.X0) / Grid.CellSize, 0, Grid.Nx - 1), fy = Math.Clamp((y - Grid.Y0) / Grid.CellSize, 0, Grid.Ny - 1);
        int i = Math.Min((int)fx, Grid.Nx - 2), j = Math.Min((int)fy, Grid.Ny - 2), k = j * Grid.Nx + i;
        double tx = fx - i, ty = fy - j;
        return (_z[k] * (1 - tx) + _z[k + 1] * tx) * (1 - ty) + (_z[k + Grid.Nx] * (1 - tx) + _z[k + Grid.Nx + 1] * tx) * ty;
    }

    /// <summary>Slope to the east and to the north, over a distance of one cell each way.</summary>
    public (double Gx, double Gy) Gradient(double x, double y, double reach = 0)
    {
        double h = reach > 0 ? reach : Grid.CellSize * 0.5;
        return ((Height(x + h, y) - Height(x - h, y)) / (2 * h), (Height(x, y + h) - Height(x, y - h)) / (2 * h));
    }

    /// <summary>How far the ground falls below the camera's level plane at a distance: earth's curve less refraction (0.13).</summary>
    public static double CurveDrop(double distance) => distance * distance * (1 - 0.13) / (2 * 6371008.8);

    /// <summary>
    /// The highest line of sight to the ground in one compass direction. Ground nearer than <paramref name="nearM"/> is left out: the 10 m terrain
    /// rounds off the edge that a lookout stands on. <c>Open</c> says that the line left the terrain while the ground could still rise.
    /// </summary>
    public HorizonPoint Horizon(Vec3 eye, double azimuthDeg, double nearM)
    {
        double a = azimuthDeg * Math.PI / 180, dx = Math.Sin(a), dy = Math.Cos(a), best = double.NegativeInfinity, at = 0, last = 0;
        for (double d = nearM; ; d += Math.Max(Grid.CellSize * 0.5, d * 0.004))
        {
            double x = eye.X + dx * d, y = eye.Y + dy * d;
            if (!Grid.Contains(x, y)) break;
            last = d;
            double t = (Height(x, y) - CurveDrop(d) - eye.Z) / d;
            if (t > best) { best = t; at = d; }
        }
        if (at == 0) return new(azimuthDeg, 0, new(eye.X, eye.Y, eye.Z), true);
        return new(azimuthDeg, at, new(eye.X + dx * at, eye.Y + dy * at, eye.Z + best * at), at > last * 0.93);
    }

    /// <summary>
    /// Distance along a line of sight (in lengths of <paramref name="ray"/>) to the ground; infinity when it leaves the terrain. A line that is
    /// already under the ground at the near distance gives that distance.
    /// </summary>
    public double Cast(Vec3 eye, Vec3 ray, double nearM)
    {
        double flat = Math.Sqrt(ray.X * ray.X + ray.Y * ray.Y);
        if (flat < 1e-6) return double.PositiveInfinity;
        double t = nearM / flat, before = t;
        while (true)
        {
            double x = eye.X + ray.X * t, y = eye.Y + ray.Y * t;
            if (!Grid.Contains(x, y)) return double.PositiveInfinity;
            double over = eye.Z + ray.Z * t - Height(x, y) + CurveDrop(t * flat);
            if (over <= 0) break;
            before = t;
            t += Math.Max(4, over * 0.35) / flat;
        }
        for (int i = 0; i < 10 && t > before; i++)
        {
            double m = (t + before) / 2;
            if (eye.Z + ray.Z * m - Height(eye.X + ray.X * m, eye.Y + ray.Y * m) + CurveDrop(m * flat) <= 0) t = m; else before = m;
        }
        return t;
    }

    /// <summary>SHA-256 of the heights at the corners of some squares, in their order.</summary>
    public string CornerSha256(ReadOnlySpan<uint> cells)
    {
        var h = new float[cells.Length * 4];
        for (int c = 0; c < cells.Length; c++)
        {
            int k = (int)cells[c];
            h[c * 4] = _z[k]; h[c * 4 + 1] = _z[k + 1]; h[c * 4 + 2] = _z[k + Grid.Nx]; h[c * 4 + 3] = _z[k + Grid.Nx + 1];
        }
        return Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(h.AsSpan())));
    }
}

/// <summary>Distance 0: nothing seen. The point is where the line of sight touches the ground, in the camera's flat frame.</summary>
public readonly record struct HorizonPoint(double AzimuthDeg, double Distance, Vec3 Point, bool Open);
