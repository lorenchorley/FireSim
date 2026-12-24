// The C# builder against the TypeScript builder: for every request of requests.json, the parts of the start message and of the data plan
// must hash as goldens.json says (made by make-goldens.mjs). No file of src/: a new test of the port.
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Solver;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;

namespace Fs.Scenario.Tests.Parity;

[TestClass]
[DoNotParallelize]
public sealed class InitParityTests
{
    /// <summary>The clock of make-goldens.ts: 2026-10-01T00:00:00Z.</summary>
    private const double FixedNow = 1790812800000;

    private sealed record Built(long Bytes, string SortedSha256, Dictionary<string, string> Parts);

    private static readonly Dictionary<string, Task<Built>> Cache = [];

    public static IEnumerable<object[]> Names()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Here("requests.json")));
        return [.. doc.RootElement.EnumerateArray().Select(r => new object[] { r.GetProperty("name").GetString()! })];
    }

    private static string Here(string file) => Path.Combine(Kit.RepoRoot, "dotnet", "Fs.Scenario.Tests", "Parity", file);

    private static double[] Numbers(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetDouble())];

    private static double? Optional(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetDouble() : null;

    private static double? Start(JsonElement w)
    {
        if (!w.TryGetProperty("start", out JsonElement s)) return null;
        double[] c = Numbers(s);
        return Time.CivilToUtc(c[0], c[1], c[2], c[3]);
    }

    private static WeatherSeries Series(JsonElement s) => new()
    {
        Kind = WeatherSourceKind.Manual,
        Source = s.GetProperty("source").GetString()!,
        Location = new LatLon { Lat = s.GetProperty("location").GetProperty("lat").GetDouble(), Lon = s.GetProperty("location").GetProperty("lon").GetDouble() },
        Timezone = s.GetProperty("timezone").GetString()!,
        DroughtFactor = Optional(s, "droughtFactor"),
        Hours = [.. s.GetProperty("hours").EnumerateArray().Select(h => new WeatherHour
        {
            Time = h.GetProperty("time").GetDouble(),
            Temperature = h.GetProperty("temperature").GetDouble(),
            RelativeHumidity = h.GetProperty("relativeHumidity").GetDouble(),
            WindSpeed10 = h.GetProperty("windSpeed10").GetDouble(),
            WindDir10 = h.GetProperty("windDir10").GetDouble(),
        })],
    };

    private static ScenarioRequest Request(string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Here("requests.json")));
        JsonElement r = doc.RootElement.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        double[] c = Numbers(r.GetProperty("centre"));
        JsonElement w = r.GetProperty("weather");
        WeatherMode weather = w.GetProperty("kind").GetString() switch
        {
            "preset" => new WeatherMode.Preset { PresetId = w.GetProperty("presetId").GetString()!, Start = Start(w)!.Value },
            "replay" => new WeatherMode.Replay { ReplayId = w.GetProperty("replayId").GetString()!, Start = Start(w) },
            "manual" => new WeatherMode.Manual { Series = Series(w.GetProperty("series")), CloudCover = Optional(w, "cloudCover"), Kbdi = Optional(w, "kbdi") },
            var k => throw new InvalidDataException($"requests.json: weather kind '{k}'"),
        };
        return new ScenarioRequest
        {
            Centre = new LatLon { Lat = c[0], Lon = c[1] },
            Extent = r.GetProperty("extent").GetDouble(),
            DemoSiteId = r.TryGetProperty("demoSiteId", out JsonElement d) ? d.GetString() : null,
            Weather = weather,
            Duration = r.GetProperty("duration").GetDouble(),
            Online = false,
            Now = FixedNow,
            Options = r.TryGetProperty("tier", out JsonElement t) ? new SimOptionsPatch { Tier = Tier(t.GetString()!) } : null,
            BeltKit = !r.TryGetProperty("beltKit", out JsonElement kit) ? null : [.. kit.EnumerateArray().Select(k => new BeltKitInput
            {
                DryBulb = k.GetProperty("dryBulb").GetDouble(),
                WetBulb = k.GetProperty("wetBulb").GetDouble(),
                WindKmh = k.GetProperty("windKmh").GetDouble(),
                WindDir = k.GetProperty("windDir").GetDouble(),
                Time = k.GetProperty("time").GetDouble(),
            })],
        };
    }

    private static TierRequest Tier(string wire) => Enum.GetValues<TierRequest>().Single(t => Wire<TierRequest>.Name(t) == wire);

    // ---- the canonical text of a decoded tree (the same as make-goldens.ts)

    // A key the TypeScript left undefined.
    private sealed class Undefined;

    private static void Canonical(StringBuilder b, object? v)
    {
        switch (v)
        {
            case Undefined:
                b.Append('u');
                break;
            case null:
                b.Append('n');
                break;
            case bool flag:
                b.Append(flag ? 't' : 'f');
                break;
            case double d:
                Span<byte> bits = stackalloc byte[8];
                BinaryPrimitives.WriteInt64BigEndian(bits, double.IsNaN(d) ? 0x7ff8000000000000 : BitConverter.DoubleToInt64Bits(d));
                b.Append('d').Append(Convert.ToHexStringLower(bits)).Append(';');
                break;
            case string s:
                b.Append('s').Append(s.Length).Append(':').Append(s);
                break;
            case IDictionary<string, object?> o:
                b.Append('{');
                foreach (string k in o.Keys.Order(StringComparer.Ordinal))
                {
                    Canonical(b, k);
                    Canonical(b, o[k]);
                }
                b.Append('}');
                break;
            case Array a when a.GetType().GetElementType()!.IsPrimitive:
                var bytes = new byte[Buffer.ByteLength(a)];
                Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
                b.Append('T').Append(bytes.Length).Append(':').Append(Convert.ToHexStringLower(SHA256.HashData(bytes)));
                break;
            case System.Collections.IEnumerable list:
                b.Append('[');
                foreach (object? e in list) Canonical(b, e);
                b.Append(']');
                break;
            default:
                throw new InvalidDataException($"a decoded tree holds a {v.GetType().Name}");
        }
    }

    // The same tree with every object's keys sorted: see make-goldens.ts.
    private static object? SortKeys(object? v) => v switch
    {
        IDictionary<string, object?> o => new OrderedDictionary<string, object?>(o.Keys.Order(StringComparer.Ordinal).Select(k => KeyValuePair.Create(k, SortKeys(o[k])))),
        Array a when a.GetType().GetElementType()!.IsPrimitive => a,
        System.Collections.IList list => list.Cast<object?>().Select(SortKeys).ToList(),
        _ => v,
    };

    private static IDictionary<string, object?> Object(object? v) => (IDictionary<string, object?>)v!;

    private static async Task<Built> Build(string name)
    {
        Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);
        Data.Cache.SetDefaultCache(Data.Cache.CreateMemoryKV());
        Func<double> clock = Fs.Scenario.Build.Clock, stopclock = Fs.Scenario.Build.Stopclock;
        Fs.Scenario.Build.Clock = () => FixedNow;
        Fs.Scenario.Build.Stopclock = () => 0;
        ScenarioData scenario;
        try
        {
            scenario = await Fs.Scenario.Build.BuildScenario(Request(name));
        }
        finally
        {
            Fs.Scenario.Build.Clock = clock;
            Fs.Scenario.Build.Stopclock = stopclock;
        }
        ScenarioData sent = scenario.Copy();
        sent.Context = null;
        byte[] frame = Codec.EncodeValue(new OrderedDictionary<string, object?> { ["type"] = "init", ["scenario"] = sent });

        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        var dump = new StringBuilder();
        void Hash(string part, object? v)
        {
            var text = new StringBuilder();
            Canonical(text, v);
            string s = text.ToString();
            parts[part] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];
            dump.Append(part).Append('\t').Append(s).Append('\n');
        }
        object? Decoded(object? v) => Codec.DecodeValue(Codec.EncodeValue(v));
        foreach (var (k, v) in Object(Object(Codec.DecodeValue(frame))["scenario"]))
        {
            if (k == "datasets") foreach (object? d in (System.Collections.IEnumerable)v!) Hash($"datasets/{Object(d)["id"]}", d);
            else if (v is IDictionary<string, object?> o) foreach (var (k2, v2) in o) Hash($"{k}/{k2}", v2);
            else Hash(k, v);
        }
        if (scenario.Datasets != null) Hash("datasetOrder", scenario.Datasets.Select(d => (object?)d.Id).ToList());
        Hash("context", scenario.Context == null ? new Undefined() : Decoded(scenario.Context));
        BundleManifest? manifest = await BundleManifestExt.LoadBundleManifest(default);
        DatasetRecord[] plan = Estimate.PlanScenarioData(Request(name), new PlanFacts { Manifest = manifest, Packs = [], CachedKeys = new HashSet<string>(), StoredWeather = false });
        foreach (DatasetRecord d in plan) Hash($"plan/{d.Id}", Decoded(d));

        // For looking at a difference: FS_PARITY_OUT=folder writes the same text as make-goldens.mjs does.
        if (Environment.GetEnvironmentVariable("FS_PARITY_OUT") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"{name}.parts.txt"), dump.ToString());
            File.WriteAllBytes(Path.Combine(folder, $"{name}.init.bin"), frame);
        }
        byte[] sorted = Codec.EncodeValue(SortKeys(Codec.DecodeValue(frame)));
        return new Built(frame.LongLength, Convert.ToHexStringLower(SHA256.HashData(sorted)), parts);
    }

    private static Task<Built> Of(string name)
    {
        lock (Cache) return Cache.TryGetValue(name, out Task<Built>? t) ? t : Cache[name] = Build(name);
    }

    private static JsonElement Golden(string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Here("goldens.json")));
        return doc.RootElement.GetProperty(name).Clone();
    }

    /// What:  every part of the scenario and of the data plan of a request, against the TypeScript's.
    /// Why:   the C# builder could give the solver other numbers than the app gave it, with no error.
    /// ELI18: The two programs build the same place. Each piece of the result must be the same.
    [TestMethod]
    [DynamicData(nameof(Names))]
    [TestCategory("Parity")]
    public async Task BuildScenario_ARequestOfTheGoldens_HasTheTypeScriptParts(string name)
    {
        // Arrange
        var expected = Golden(name).GetProperty("parts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);

        // Act
        Built built = await Of(name);

        // Assert
        List<string> different = [.. expected.Keys.Union(built.Parts.Keys)
            .Where(k => expected.GetValueOrDefault(k) != built.Parts.GetValueOrDefault(k))
            .Select(k => !built.Parts.ContainsKey(k) ? $"{k} (missing)" : !expected.ContainsKey(k) ? $"{k} (extra)" : k)
            .Order(StringComparer.Ordinal)];
        Assert.AreEqual("", string.Join(", ", different), $"{different.Count} parts of {expected.Count} differ");
    }

    /// What:  the length of the encoded start message, against the TypeScript's.
    /// Why:   the C# message could carry a field more or less, or another number format, with no other sign.
    /// ELI18: The message that starts the simulation has the same size in the two programs.
    [TestMethod]
    [DynamicData(nameof(Names))]
    [TestCategory("Parity")]
    public async Task EncodeMessage_InitOfARequestOfTheGoldens_HasTheTypeScriptLength(string name)
    {
        // Arrange
        long expected = Golden(name).GetProperty("bytes").GetInt64();

        // Act
        Built built = await Of(name);

        // Assert
        Assert.AreEqual(expected, built.Bytes);
    }

    /// What:  the bytes of the start message with every object's keys sorted, against the TypeScript's sorted the same way.
    /// Why:   a value could travel with another type tag or number format, which the parts do not see.
    /// ELI18: Put the fields of the two messages in the same order. Then the two messages are the same, byte for byte.
    [TestMethod]
    [DynamicData(nameof(Names))]
    [TestCategory("Parity")]
    public async Task EncodeMessage_InitWithSortedKeys_IsTheTypeScriptFrame(string name)
    {
        // Arrange
        string expected = Golden(name).GetProperty("sortedSha256").GetString()!;

        // Act
        Built built = await Of(name);

        // Assert
        Assert.AreEqual(expected, built.SortedSha256);
    }
}
