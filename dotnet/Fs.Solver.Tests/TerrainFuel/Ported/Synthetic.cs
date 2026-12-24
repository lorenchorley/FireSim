// src/terrain/testing/synthetic.ts and demoDem.ts: analytic test surfaces and the bundled demo elevation tiles.
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

internal static class Synthetic
{
    public static LatLon Origin => new() { Lat = -33.7, Lon = 150.3 };

    public static GridSpec TestGrid(double extentM = 6000, double cellSize = 30) => Grid.MakeGridSpec(Origin, extentM, cellSize);

    public static GridSpec Rect(int nx, int ny, double cellSize, double x0, double y0) =>
        new() { Nx = nx, Ny = ny, CellSize = cellSize, X0 = x0, Y0 = y0, Origin = Origin };

    public static float[] Surface(GridSpec g, Func<double, double, double> f)
    {
        var z = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
        {
            double y = g.Y0 + j * g.CellSize;
            for (int i = 0; i < g.Nx; i++) z[j * g.Nx + i] = (float)f(g.X0 + i * g.CellSize, y);
        }
        return z;
    }

    public static float[] Plane(GridSpec g, double gx, double gy, double z0 = 500) => Surface(g, (x, y) => z0 + gx * x + gy * y);

    public static float[] Cone(GridSpec g, double h, double r, double cx = 0, double cy = 0, double z0 = 500) =>
        Surface(g, (x, y) => z0 + h * Math.Max(0, 1 - FsMath.Hypot(x - cx, y - cy) / r));

    public static float[] NsValley(GridSpec g, double a, double fall, double z0 = 500) => Surface(g, (x, y) => z0 + a * x * x + fall * y);

    public static float[] Corrugated(GridSpec g, double a, double lambda, double gradeNorth = 0, double z0 = 600) =>
        Surface(g, (x, y) => z0 + a * FsMath.Cos((2 * Math.PI * x) / lambda) + gradeNorth * y);

    public static float[] SaddleRidge(GridSpec g, double h = 300, double xp = 1000, double sigmaY = 400, double z0 = 400) =>
        Surface(g, (x, y) =>
        {
            double u = (x * x) / (xp * xp);
            return z0 + h * FsMath.Exp((-y * y) / (2 * sigmaY * sigmaY)) * (0.6 + 0.4 * u * FsMath.Exp(1 - u));
        });

    public static float[] EwGorge(GridSpec g, double d = 400, double w = 150, double z0 = 1000) =>
        Surface(g, (_, y) => z0 - d * FsMath.Exp((-y * y) / (2 * w * w)));

    public static float[] EwRidge(GridSpec g, double h = 300, double sigma = 500, double z0 = 400) =>
        Surface(g, (_, y) => z0 + h * FsMath.Exp((-y * y) / (2 * sigma * sigma)));

    public static float[] Mesa(GridSpec g, double side, double h, double cx = 0, double cy = 0, double z0 = 300) =>
        Surface(g, (x, y) => Math.Abs(x - cx) <= side / 2 && Math.Abs(y - cy) <= side / 2 ? z0 + h : z0);

    public static float[] RandomHills(GridSpec g, uint seed = 1, int count = 40, double maxH = 250)
    {
        uint s = seed == 0 ? 1 : seed;
        double Rnd() => (s = unchecked(s * 1664525u + 1013904223u)) / 4294967296.0;
        double ext = g.Nx * g.CellSize;
        var bumps = new (double X, double Y, double H, double R)[count];
        for (int b = 0; b < count; b++)
        {
            double x = (Rnd() - 0.5) * ext, y = (Rnd() - 0.5) * ext, h = (Rnd() * 2 - 0.6) * maxH, r = 150 + Rnd() * 700;
            bumps[b] = (x, y, h, r);
        }
        return Surface(g, (x, y) =>
        {
            double z = 600;
            foreach (var b in bumps) z += b.H * FsMath.Exp(-((x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y)) / (2 * b.R * b.R));
            return z;
        });
    }

    static string DemoRoot => Path.Combine(Samples.DotnetRoot, "..", "public", "demo");

    /// <summary>The bundled Terrarium tiles of a demo site, sampled bilinearly on a local grid.</summary>
    public static (GridSpec Grid, float[] Elevation) DemoDem(string id, LatLon centre, double extentM, double cellSize)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(DemoRoot, id, "manifest.json")));
        int z = manifest.RootElement.GetProperty("zoom").GetInt32();
        var tiles = new Dictionary<(int, int), float[]>();
        foreach (var tile in manifest.RootElement.GetProperty("tiles").EnumerateArray())
        {
            int tx = tile[0].GetInt32(), ty = tile[1].GetInt32();
            var (pixels, channels, count) = Png(File.ReadAllBytes(Path.Combine(DemoRoot, id, "terrarium", $"{z}", $"{tx}", $"{ty}.png")));
            var e = new float[count];
            for (int p = 0; p < e.Length; p++) e[p] = (float)(pixels[p * channels] * 256 + pixels[p * channels + 1] + pixels[p * channels + 2] / 256.0 - 32768);
            tiles[(tx, ty)] = e;
        }
        double At(double gx, double gy)
        {
            int tx = (int)Math.Floor(gx / 256), ty = (int)Math.Floor(gy / 256);
            return tiles.TryGetValue((tx, ty), out var t) ? t[(int)((gy - ty * 256) * 256 + (gx - tx * 256))] : double.NaN;
        }
        GridSpec grid = Grid.MakeGridSpec(centre, extentM, cellSize);
        var projection = new LocalProjection(centre);
        var z0 = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++)
            {
                LatLon ll = projection.ToLatLon(grid.X0 + i * cellSize, grid.Y0 + j * cellSize);
                var (fx, fy) = Geo.LonLatToTileFrac(ll.Lat, ll.Lon, z);
                double px = fx * 256 - 0.5, py = fy * 256 - 0.5, x0 = Math.Floor(px), y0 = Math.Floor(py), tx = px - x0, ty = py - y0;
                z0[j * grid.Nx + i] = (float)((At(x0, y0) * (1 - tx) + At(x0 + 1, y0) * tx) * (1 - ty) + (At(x0, y0 + 1) * (1 - tx) + At(x0 + 1, y0 + 1) * tx) * ty);
            }
        return (grid, z0);
    }

    /// <summary>The samples of an 8-bit RGB or RGBA PNG without interlace.</summary>
    internal static (byte[] Pixels, int Channels, int Count) Png(byte[] file)
    {
        int width = 0, height = 0, channels = 0, at = 8;
        using var data = new MemoryStream();
        while (at < file.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            string kind = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            var body = file.AsSpan(at + 8, length);
            if (kind == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(body);
                height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                if (body[8] != 8 || body[12] != 0 || (body[9] != 2 && body[9] != 6)) throw new InvalidDataException("PNG form not read by this test helper");
                channels = body[9] == 2 ? 3 : 4;
            }
            else if (kind == "IDAT") data.Write(body);
            at += 12 + length;
        }
        data.Position = 0;
        using var inflate = new ZLibStream(data, CompressionMode.Decompress);
        int stride = width * channels;
        var pixels = new byte[stride * height];
        var line = new byte[stride + 1];
        for (int y = 0; y < height; y++)
        {
            inflate.ReadExactly(line);
            for (int x = 0; x < stride; x++)
            {
                int left = x >= channels ? pixels[y * stride + x - channels] : 0;
                int up = y > 0 ? pixels[(y - 1) * stride + x] : 0;
                int corner = y > 0 && x >= channels ? pixels[(y - 1) * stride + x - channels] : 0;
                int guess = left + up - corner;
                int paeth = Math.Abs(guess - left) <= Math.Abs(guess - up) && Math.Abs(guess - left) <= Math.Abs(guess - corner) ? left
                    : Math.Abs(guess - up) <= Math.Abs(guess - corner) ? up : corner;
                int predicted = line[0] switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => paeth };
                pixels[y * stride + x] = (byte)(line[x + 1] + predicted);
            }
        }
        return (pixels, channels, width * height);
    }
}
