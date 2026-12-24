// Reads a recording made by ../record/record.ts and builds from it what the fire model needs.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.FireSpread;

using Terrain = Fs.Solver.Core.Terrain;

internal sealed class Recording(string folder) : IDisposable
{
    private readonly FileStream _blobs = File.OpenRead(Path.Combine(folder, "blobs.bin"));

    /// <summary>The folder of the recordings (<c>FS_FIRE_REC</c>), or null.</summary>
    public static string? Root => Environment.GetEnvironmentVariable("FS_FIRE_REC") is { Length: > 0 } p && Directory.Exists(p) ? p : null;

    public IEnumerable<string> Lines => File.ReadLines(Path.Combine(folder, "log.jsonl"));

    public void Dispose() => _blobs.Dispose();

    // ── Values ──

    public static double Number(JsonElement e) => e.ValueKind == JsonValueKind.Number
        ? e.GetDouble()
        : e.GetString() switch
        {
            "NaN" => double.NaN,
            "Infinity" => double.PositiveInfinity,
            "-Infinity" => double.NegativeInfinity,
            "-0" => -0.0,
            var s => throw new FormatException($"not a number: {s}"),
        };

    public static double Number(JsonElement o, string name) => o.TryGetProperty(name, out JsonElement v) ? Number(v) : double.NaN;

    public static bool Flag(JsonElement o, string name) => o.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    public T[] Array<T>(JsonElement reference) where T : unmanaged
    {
        var a = new T[reference.GetProperty("n").GetInt32()];
        _blobs.Position = reference.GetProperty("$b").GetInt64();
        _blobs.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan()));
        return a;
    }

    public void Fill<T>(T[] target, JsonElement reference) where T : unmanaged => Array<T>(reference).CopyTo(target, 0);

    private float[] Floats(JsonElement o, string name) => Array<float>(o.GetProperty(name));

    private byte[] Bytes(JsonElement o, string name) => Array<byte>(o.GetProperty(name));

    private float[]? OptionalFloats(JsonElement o, string name) => o.TryGetProperty(name, out JsonElement v) ? Array<float>(v) : null;

    private byte[]? OptionalBytes(JsonElement o, string name) => o.TryGetProperty(name, out JsonElement v) ? Array<byte>(v) : null;

    /// <summary>SHA-1 of the bytes, every NaN as the NaN that V8 writes (see record.ts).</summary>
    public static string Digest(Array a)
    {
        ReadOnlySpan<byte> bytes = a switch
        {
            float[] f => MemoryMarshal.AsBytes<float>(Canonical(f)),
            double[] d => MemoryMarshal.AsBytes<double>(Canonical(d)),
            byte[] b => b,
            int[] i => MemoryMarshal.AsBytes<int>(i),
            uint[] u => MemoryMarshal.AsBytes<uint>(u),
            ushort[] u => MemoryMarshal.AsBytes<ushort>(u),
            _ => throw new ArgumentException($"no digest of {a.GetType()}"),
        };
        return Convert.ToHexStringLower(SHA1.HashData(bytes))[..16];
    }

    private static float[] Canonical(float[] a)
    {
        float[] copy = [.. a];
        float nan = BitConverter.Int32BitsToSingle(0x7FC00000);
        for (int i = 0; i < copy.Length; i++) if (float.IsNaN(copy[i])) copy[i] = nan;
        return copy;
    }

    private static double[] Canonical(double[] a)
    {
        double[] copy = [.. a];
        double nan = BitConverter.Int64BitsToDouble(0x7FF8000000000000);
        for (int i = 0; i < copy.Length; i++) if (double.IsNaN(copy[i])) copy[i] = nan;
        return copy;
    }

    // ── Inputs of the model ──

    private static GridSpec GridOf(JsonElement g) => new()
    {
        Nx = g.GetProperty("nx").GetInt32(),
        Ny = g.GetProperty("ny").GetInt32(),
        CellSize = Number(g, "cellSize"),
        X0 = Number(g, "x0"),
        Y0 = Number(g, "y0"),
        Origin = new LatLon { Lat = Number(g.GetProperty("origin"), "lat"), Lon = Number(g.GetProperty("origin"), "lon") },
    };

    public Terrain TerrainOf(JsonElement t) => new()
    {
        Grid = GridOf(t.GetProperty("grid")),
        Elevation = Floats(t, "elevation"),
        SlopeDeg = Floats(t, "slopeDeg"),
        AspectDeg = Floats(t, "aspectDeg"),
        Dzdx = Floats(t, "dzdx"),
        Dzdy = Floats(t, "dzdy"),
        Tpi = Floats(t, "tpi"),
        Curvature = Floats(t, "curvature"),
        Landform = Bytes(t, "landform"),
        MinElevation = Number(t, "minElevation"),
        MaxElevation = Number(t, "maxElevation"),
        Source = t.GetProperty("source").GetString()!,
        SlopeP90Deg = OptionalFloats(t, "slopeP90Deg"),
        CliffFraction = OptionalFloats(t, "cliffFraction"),
        RockFraction = OptionalFloats(t, "rockFraction"),
    };

    public TerrainDerived DerivedOf(JsonElement d) => new()
    {
        TpiSmall = Floats(d, "tpiSmall"),
        PlanCurvature = Floats(d, "planCurvature"),
        ProfileCurvature = Floats(d, "profileCurvature"),
        Hxx = Floats(d, "hxx"),
        Hyy = Floats(d, "hyy"),
        Hxy = Floats(d, "hxy"),
        RelPos = Floats(d, "relPos"),
        LocalRelief = Floats(d, "localRelief"),
        HeightAboveValley = Floats(d, "heightAboveValley"),
        Thresholds = Analysis.DefaultLandformThresholds,
    };

    /// <summary>The features of the recording: built here, then given the recorded arrays (the app also reads finer terrain).</summary>
    public TerrainFeaturesExt FeaturesOf(JsonElement f, Terrain terrain, TerrainDerived derived)
    {
        TerrainFeaturesExt features = TerrainFeaturesExt.ComputeTerrainFeatures(terrain, derived);
        TerrainFeaturesData d = features.Data();
        Fill(d.FlowAcc, f.GetProperty("flowAcc"));
        Fill(d.Drainage, f.GetProperty("drainage"));
        Fill(d.Trench, f.GetProperty("trench"));
        Fill(d.GullyAxis, f.GetProperty("gullyAxis"));
        Fill(d.GullyBase, f.GetProperty("gullyBase"));
        Fill(d.Saddle, f.GetProperty("saddle"));
        Fill(d.Ridge, f.GetProperty("ridge"));
        Fill(d.Cliff, f.GetProperty("cliff"));
        Fill(d.NarrowValley, f.GetProperty("narrowValley"));
        Fill(d.Slope30, f.GetProperty("slope30"));
        Fill(d.ValleyDrop, f.GetProperty("valleyDrop"));
        Fill(d.CrestRise, f.GetProperty("crestRise"));
        Fill(d.CrestDist, f.GetProperty("crestDist"));
        Fill(d.Receiver, f.GetProperty("receiver"));
        Fill(d.Ascent, f.GetProperty("ascent"));
        return features;
    }

    public FuelMapExt FuelOf(JsonElement f) => new()
    {
        Grid = GridOf(f.GetProperty("grid")),
        Type = Bytes(f, "type"),
        SurfaceHazard = Floats(f, "surfaceHazard"),
        NearSurfaceHazard = Floats(f, "nearSurfaceHazard"),
        NearSurfaceHeight = Floats(f, "nearSurfaceHeight"),
        ElevatedHazard = Floats(f, "elevatedHazard"),
        ElevatedHeight = Floats(f, "elevatedHeight"),
        BarkHazard = Floats(f, "barkHazard"),
        SurfaceLoad = Floats(f, "surfaceLoad"),
        NearSurfaceLoad = Floats(f, "nearSurfaceLoad"),
        ElevatedLoad = Floats(f, "elevatedLoad"),
        BarkLoad = Floats(f, "barkLoad"),
        CanopyHeight = Floats(f, "canopyHeight"),
        CanopyCover = Floats(f, "canopyCover"),
        Curing = Floats(f, "curing"),
        TimeSinceFire = Floats(f, "timeSinceFire"),
        LastFireKind = Bytes(f, "lastFireKind"),
        Sources = f.TryGetProperty("sources", out JsonElement s) && s.ValueKind == JsonValueKind.Array ? [.. s.EnumerateArray().Select(v => v.GetString()!)] : [],
        FuelClass = OptionalBytes(f, "fuelClass"),
        Wrf = OptionalFloats(f, "wrf"),
        CanopyLoad = OptionalFloats(f, "canopyLoad"),
        CanopyHeightEff = OptionalFloats(f, "canopyHeightEff"),
        Flags = f.TryGetProperty("flags", out JsonElement fl) ? Array<ushort>(fl) : null,
        MoistureOffset = OptionalFloats(f, "moistureOffset"),
        FireCount30 = OptionalBytes(f, "fireCount30"),
        FireCountTfi = OptionalBytes(f, "fireCountTfi"),
        BreakWidth = OptionalFloats(f, "breakWidth"),
        FaBlendW = OptionalFloats(f, "faBlendW"),
        CellContext = OptionalBytes(f, "cellContext"),
    };

    /// <summary>Writes a recorded environment into <paramref name="env"/>: the model keeps the object of its last step, as in the app.</summary>
    public SpreadEnvironment EnvironmentOf(JsonElement e, SpreadEnvironment? env, int n)
    {
        env ??= new SpreadEnvironment
        {
            WindU = new float[n], WindV = new float[n], WindBgU = new float[n], WindBgV = new float[n], FireIndU = new float[n],
            FireIndV = new float[n], URidge = new float[n], Moisture = new float[n], Availability = new float[n], FuelTempC = new float[n],
            AirT = new float[n], AirRho = new float[n], DroughtFactor = 0, Kbdi = 0, Weather = null!, Time = 0, SunElevation = 0,
            LmstHour = 0, CloudFrac = 0, MountainPhenomena = false, PyrogenicOn = false, Coupling = 0,
        };
        Fill(env.WindU, e.GetProperty("windU"));
        Fill(env.WindV, e.GetProperty("windV"));
        Fill(env.WindBgU, e.GetProperty("windBgU"));
        Fill(env.WindBgV, e.GetProperty("windBgV"));
        Fill(env.FireIndU, e.GetProperty("fireIndU"));
        Fill(env.FireIndV, e.GetProperty("fireIndV"));
        Fill(env.URidge, e.GetProperty("uRidge"));
        Fill(env.Moisture, e.GetProperty("moisture"));
        Fill(env.Availability, e.GetProperty("availability"));
        Fill(env.FuelTempC, e.GetProperty("fuelTempC"));
        Fill(env.AirT, e.GetProperty("airT"));
        Fill(env.AirRho, e.GetProperty("airRho"));
        env.DroughtFactor = Number(e, "droughtFactor");
        env.Kbdi = Number(e, "kbdi");
        env.Time = Number(e, "time");
        env.MountainPhenomena = Flag(e, "mountainPhenomena");
        env.PyrogenicOn = Flag(e, "pyrogenicOn");
        env.Coupling = Number(e, "coupling");
        JsonElement w = e.GetProperty("weather");
        env.Weather = new WeatherHour
        {
            Time = Number(w, "time"),
            Temperature = Number(w, "temperature"),
            RelativeHumidity = Number(w, "relativeHumidity"),
            WindSpeed10 = Number(w, "windSpeed10"),
            WindDir10 = Number(w, "windDir10"),
        };
        return env;
    }

    public static Ignition IgnitionOf(JsonElement e)
    {
        if (!Wire<IgnitionKind>.TryParse(e.GetProperty("kind").GetString()!, out IgnitionKind kind)) throw new FormatException("ignition kind");
        if (!Wire<IgnitionOrigin>.TryParse(e.GetProperty("origin").GetString()!, out IgnitionOrigin origin)) throw new FormatException("ignition origin");
        return new Ignition
        {
            Id = e.GetProperty("id").GetString()!,
            Kind = kind,
            Points = [.. e.GetProperty("points").EnumerateArray().Select(p => (Number(p[0]), Number(p[1])))],
            Time = Number(e, "time"),
            Radius = e.TryGetProperty("radius", out JsonElement r) ? Number(r) : null,
            Origin = origin,
        };
    }
}
