// Builders that the carried fuel tests share.
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using Terrain = Fs.Solver.Core.Terrain;

internal static class FuelFixtures
{
    public static readonly double T0 = new DateTimeOffset(2026, 9, 27, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    /// <summary>Date.parse of an ISO time.</summary>
    public static double Ms(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    public static float[] Filled(int n, float value)
    {
        var a = new float[n];
        Array.Fill(a, value);
        return a;
    }

    public static byte[] Filled(int n, byte value)
    {
        var a = new byte[n];
        Array.Fill(a, value);
        return a;
    }

    public static CanopyRaster Canopy(int n, float height, float cover) => new() { Height = Filled(n, height), Cover = Filled(n, cover), Valid = Filled(n, (byte)1) };

    public static FuelMapExt Build(Terrain terrain, TerrainDerived derived, byte[] classId, HistoryRaster? history = null, CanopyRaster? canopy = null,
        double droughtFactor = 7, double kbdi = 60, int month = 1, byte[]? minorityWet = null, Action<FuelParams>? parameters = null) =>
        (FuelMapExt)FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain, Derived = derived, ClassId = classId, History = history, Canopy = canopy, T0 = T0, DroughtFactor = droughtFactor,
            Kbdi = kbdi, Month = month, MinorityWet = minorityWet, Params = parameters,
        });
}
/// <summary>src/fuel/testing/demoTerrain.ts: a demo site's fire-grid terrain from its bundled 10 m elevation model.</summary>
internal static class DemoFiles
{
    static string Folder(string site) => Path.Combine(Fs.Solver.Tests.Probes.Samples.DotnetRoot, "..", "public", "demo", site);

    public static System.Text.Json.JsonElement GeoJson(string site, string name) =>
        System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder(site), name + ".geojson"))).RootElement;

    public static IEnumerable<string> Sites => Directory.GetDirectories(Path.Combine(Folder("x"), "..")).Select(d => Path.GetFileName(d)!);

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Terrain>> Terrains = new(StringComparer.Ordinal);

    public static Terrain FireTerrain(string site, double cellSize = 30) =>
        Terrains.GetOrAdd($"{site}@{cellSize}", _ => new Lazy<Terrain>(() => Make(site, cellSize))).Value;

    static (GridSpec Grid, float[] Elevation) Dem(string site)
    {
        using var meta = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder(site), "dem5m.json")));
        var m = meta.RootElement;
        var centre = new LatLon { Lat = m.GetProperty("centre").GetProperty("lat").GetDouble(), Lon = m.GetProperty("centre").GetProperty("lon").GetDouble() };
        GridSpec grid = Grid.MakeGridSpec(centre, m.GetProperty("extent").GetDouble(), m.GetProperty("cellSize").GetDouble());
        var (pixels, channels, count) = Synthetic.Png(File.ReadAllBytes(Path.Combine(Folder(site), "dem5m.png")));
        Assert.AreEqual(grid.Nx * grid.Ny, count);
        var elevation = new float[count];
        for (int r = 0; r < grid.Ny; r++)
        {
            int j = grid.Ny - 1 - r;
            for (int i = 0; i < grid.Nx; i++)
            {
                int o = (r * grid.Nx + i) * channels;
                elevation[j * grid.Nx + i] = (float)(pixels[o] * 256 + pixels[o + 1] + pixels[o + 2] / 256.0 - 32768);
            }
        }
        return (grid, elevation);
    }

    static Terrain Make(string site, double cellSize)
    {
        var (source, fine) = Dem(site);
        int b = (int)Math.Round(cellSize / source.CellSize);
        GridSpec grid = Grid.MakeGridSpec(source.Origin, source.Nx * source.CellSize, cellSize);
        int nx = grid.Nx, ny = grid.Ny;
        float[] z = new float[nx * ny], p90 = new float[nx * ny], cliff = new float[nx * ny], vals = new float[b * b];
        float[] slope = SlopeDeg(source, fine);
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                double s = 0;
                int c = 0, steep = 0;
                for (int bj = 0; bj < b; bj++)
                    for (int bi = 0; bi < b; bi++)
                    {
                        int kk = (j * b + bj) * source.Nx + i * b + bi;
                        s += fine[kk];
                        vals[c++] = slope[kk];
                        if (slope[kk] > 60) steep++;
                    }
                int k = j * nx + i;
                z[k] = (float)(s / (b * b));
                Array.Sort(vals);
                p90[k] = vals[Math.Min(b * b - 1, (int)Math.Floor(0.9 * (b * b - 1) + 0.5))];
                cliff[k] = (float)((double)steep / (b * b));
            }
        Terrain t = Analysis.BuildTerrain(grid, z, "bundled demo (block-averaged)");
        t.SlopeP90Deg = p90;
        t.CliffFraction = cliff;
        return t;
    }

    static float[] SlopeDeg(GridSpec g, float[] z)
    {
        int nx = g.Nx, ny = g.Ny;
        var slope = new float[nx * ny];
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                int il = i > 0 ? k - 1 : k, ir = i < nx - 1 ? k + 1 : k, jd = j > 0 ? k - nx : k, ju = j < ny - 1 ? k + nx : k;
                double dx = ((double)z[ir] - z[il]) / (g.CellSize * (ir - il));
                double dy = ((double)z[ju] - z[jd]) / (g.CellSize * ((double)(ju - jd) / nx));
                slope[k] = (float)(Math.Atan(double.Hypot(dx, dy)) * Units.Rad);
            }
        return slope;
    }
}
