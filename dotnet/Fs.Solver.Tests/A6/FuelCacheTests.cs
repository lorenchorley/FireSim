// The recorded FuelCache calls of area A6 on the fuel map of the same run (init.bin). Needs the full recordings (FIX)
// and fuelParamsInto of the fuel area.
using System.Buffers.Binary;
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.A5;

namespace Fs.Solver.Tests.A6;

[TestClass]
public sealed class FuelCacheTests
{
    public TestContext TestContext { get; set; } = null!;

    static List<string> Runs()
    {
        string? fix = Environment.GetEnvironmentVariable("FIX");
        if (string.IsNullOrEmpty(fix) || !Directory.Exists(fix)) return [];
        return [.. Directory.EnumerateDirectories(fix).Where(d => File.Exists(Path.Combine(d, "init.bin")) && File.Exists(Path.Combine(d, "probes", "calls", "A6.json"))).Order(StringComparer.Ordinal)];
    }

    /// <summary>The fuel map of the init message of a run.</summary>
    static FuelMap Fuel(string run)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(run, "init.bin"));
        int header = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        int body = (4 + header + 7) / 8 * 8;
        using JsonDocument doc = JsonDocument.Parse(bytes.AsMemory(4, header));
        JsonElement fuel = doc.RootElement.GetProperty("scenario").GetProperty("fuel");

        T[] A<T>(string name) where T : unmanaged
        {
            JsonElement ta = fuel.GetProperty(name);
            var a = new T[ta.GetProperty("n").GetInt32()];
            Span<byte> target = System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan());
            bytes.AsSpan(body + ta.GetProperty("o").GetInt32(), target.Length).CopyTo(target);
            return a;
        }
        T[]? Optional<T>(string name) where T : unmanaged => fuel.TryGetProperty(name, out _) ? A<T>(name) : null;

        return new FuelMap
        {
            Grid = Replay.Bind<GridSpec>(fuel.GetProperty("grid")), Type = A<byte>("type"), SurfaceHazard = A<float>("surfaceHazard"),
            NearSurfaceHazard = A<float>("nearSurfaceHazard"), NearSurfaceHeight = A<float>("nearSurfaceHeight"), ElevatedHazard = A<float>("elevatedHazard"),
            ElevatedHeight = A<float>("elevatedHeight"), BarkHazard = A<float>("barkHazard"), SurfaceLoad = A<float>("surfaceLoad"),
            NearSurfaceLoad = A<float>("nearSurfaceLoad"), ElevatedLoad = A<float>("elevatedLoad"), BarkLoad = A<float>("barkLoad"),
            CanopyHeight = A<float>("canopyHeight"), CanopyCover = A<float>("canopyCover"), Curing = A<float>("curing"), TimeSinceFire = A<float>("timeSinceFire"),
            LastFireKind = A<byte>("lastFireKind"), Sources = [.. fuel.GetProperty("sources").EnumerateArray().Select(s => s.GetString()!)],
            FuelClass = Optional<byte>("fuelClass"), Wrf = Optional<float>("wrf"), CanopyLoad = Optional<float>("canopyLoad"),
            CanopyHeightEff = Optional<float>("canopyHeightEff"), Flags = Optional<ushort>("flags"), MoistureOffset = Optional<float>("moistureOffset"),
            FireCount30 = Optional<byte>("fireCount30"), FireCountTfi = Optional<byte>("fireCountTfi"), BreakWidth = Optional<float>("breakWidth"),
        };
    }

    static List<JsonElement> Records(string run, string id)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(run, "probes", "calls", "A6.json")));
        var found = new List<JsonElement>();
        if (doc.RootElement.GetProperty("probes").TryGetProperty(id, out JsonElement windows))
            foreach (JsonProperty window in windows.EnumerateObject())
                foreach (JsonElement r in window.Value.EnumerateArray()) found.Add(r.Clone());
        return found;
    }

    /// <summary>FNV-1a 32 of the bytes of an array, as src/sim/testing/hash.ts writes it.</summary>
    static string Hash<T>(T[] a) where T : unmanaged
    {
        uint h = 0x811c9dc5;
        foreach (byte b in System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())) h = unchecked((h ^ b) * 16777619);
        return h.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>What:  after each recorded refresh, every array of the cache has the recorded bytes.
    /// Why:   a wrong code or a wrong rounding would give the fire another fuel.
    /// ELI18: We fill the cache cell by cell. After each cell, it must look the same as in the old program.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Refresh_RecordedCalls_SameArrays()
    {
        // Arrange
        List<string> runs = Runs();
        if (runs.Count == 0) Assert.Inconclusive("The recordings are in FIX only.");
        var diffs = new List<string>();
        int n = 0;

        // Act
        foreach (string run in runs)
        {
            List<JsonElement> records = Records(run, "A6/FuelCache.refresh");
            if (records.Count == 0) continue;
            FuelMap fuel = Fuel(run);
            var cache = new FuelCache(fuel.Grid.Nx * fuel.Grid.Ny);
            // The recording keeps some calls only; the constructor refreshes the cells in order, so the ones between are replayed too.
            int next = 0;
            foreach (JsonElement r in records.OrderBy(r => r.GetProperty("i").GetInt32()))
            {
                int k = r.GetProperty("a")[1].GetInt32();
                Assert.AreEqual(r.GetProperty("i").GetInt32(), k, "a refresh after the constructor is not supported");
                while (next <= k) cache.Refresh(fuel, next++);
                n++;
                foreach (JsonProperty p in r.GetProperty("s").GetProperty("a").EnumerateObject())
                {
                    if (p.Value.ValueKind != JsonValueKind.Object || !p.Value.TryGetProperty("$ta", out _)) continue;
                    object array = typeof(FuelCache).GetProperty(char.ToUpperInvariant(p.Name[0]) + p.Name[1..])!.GetValue(cache)!;
                    string got = array switch { byte[] a => Hash(a), ushort[] a => Hash(a), float[] a => Hash(a), _ => "?" };
                    if (got != p.Value.GetProperty("h").GetString()) diffs.Add($"{Path.GetFileName(run)} call {r.GetProperty("i")}: {p.Name}");
                }
            }
        }

        // Assert
        TestContext.WriteLine($"refresh: {n} recorded calls, {diffs.Count} different arrays");
        Assert.IsGreaterThan(0, n);
        Assert.IsEmpty(diffs, string.Join("\n", diffs.Take(8)));
    }

    /// <summary>What:  each recorded load gives the recorded parameters of the cell.
    /// Why:   the fire kernel would read another fuel than the reference.
    /// ELI18: We ask for the fuel of one square. Both programs must give the same fuel.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Load_RecordedCalls_SameCellParameters()
    {
        // Arrange
        List<string> runs = Runs();
        if (runs.Count == 0) Assert.Inconclusive("The recordings are in FIX only.");
        var diffs = new List<string>();
        int n = 0;

        // Act
        foreach (string run in runs)
        {
            List<JsonElement> records = Records(run, "A6/FuelCache.load");
            if (records.Count == 0) continue;
            var cache = new FuelCache(Fuel(run));
            foreach (JsonElement r in records)
            {
                CellFuelParams @out = Replay.Bind<CellFuelParams>(r.GetProperty("a")[1]);
                cache.Load(r.GetProperty("a")[0].GetInt32(), @out);
                n++;
                var found = new List<string>();
                Replay.Compare(r.GetProperty("r"), @out, "load", found);
                if (found.Count > 0) diffs.Add($"{Path.GetFileName(run)} call {r.GetProperty("i")}: {string.Join("; ", found.Take(3))}");
            }
        }

        // Assert
        TestContext.WriteLine($"load: {n} recorded calls, {diffs.Count} different");
        Assert.IsGreaterThan(0, n);
        Assert.IsEmpty(diffs, string.Join("\n", diffs.Take(8)));
    }
}
