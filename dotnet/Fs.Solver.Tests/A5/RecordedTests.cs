// The recorded calls of area A5 (dotnet/ts-export/probes), replayed on the C# port: the full recordings in FIX when
// they are there, and always the first calls of each window kept in the committed goldens.
using System.IO.Compression;
using System.Text.Json;

namespace Fs.Solver.Tests.A5;

[TestClass]
public sealed class RecordedTests
{
    public TestContext TestContext { get; set; } = null!;

    static readonly Dictionary<string, string> Probes = new(StringComparer.Ordinal)
    {
        ["headRosKernel"] = "Kernel", ["intensityKernel"] = "Kernel", ["vestaMk2Eval"] = "VestaMk2", ["pineCore"] = "Pine", ["grassRos"] = "Grass",
        ["heathRos"] = "Heath", ["lengthToBreadth"] = "Shape", ["referenceFactors"] = "Factors", ["fuelRow"] = "FuelRef", ["cellParamsFromRow"] = "FuelRef",
        ["hybridHead"] = "SpreadMath", ["ellipseSpeeds"] = "SpreadMath", ["leeSeparation"] = "SpreadMath", ["vlsScore"] = "SpreadMath",
        ["junctionBoost"] = "SpreadMath", ["gullySteer"] = "SpreadMath", ["byramConvectiveNumber"] = "SpreadMath", ["offsetEllipseSpeed"] = "SpreadMath",
        ["vlsLateralRate"] = "SpreadMath", ["buildFraction"] = "SpreadMath",
    };

    /// <summary>The probes that a recording holds calls of: pineCore and breachProbability are never called (the golden covers them).</summary>
    public static IEnumerable<object[]> ProbeNames => Probes.Keys.Where(n => n is not "pineCore").Select(n => new object[] { n });

    /// <summary>What:  each recorded call of one model function gives the recorded result and output, bit for bit.
    /// Why:   a changed operation order or constant moves the fire of the C# solver away from the reference.
    /// ELI18: The old program wrote down its inputs and answers. The new program must give the same answers.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DynamicData(nameof(ProbeNames))]
    public void Recorded_CallsOfOneProbe_SameBits(string probe)
    {
        // Arrange
        List<JsonElement> records = Records("A5", $"A5/{probe}");
        var failures = new List<string>();

        // Act
        foreach (JsonElement record in records)
        {
            if (Replay.Call($"{Probes[probe]}.{char.ToUpperInvariant(probe[0])}{probe[1..]}", record) is { } diff) failures.Add(diff);
        }

        // Assert
        if (records.Count == 0 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FIX")))
            Assert.Inconclusive($"The committed goldens hold no call of {probe}; the full recordings (FIX) do.");
        TestContext.WriteLine($"{probe}: {records.Count} recorded calls, {failures.Count} different");
        Assert.IsNotEmpty(records, $"no recorded call of {probe}");
        Assert.IsEmpty(failures, string.Join("\n", failures.Take(5)));
    }

    /// <summary>The records of one probe: the committed goldens, then every full recording of FIX.</summary>
    internal static List<JsonElement> Records(string area, string id)
    {
        var found = new List<JsonElement>();
        foreach (string golden in Directory.EnumerateFiles(Path.Combine(Root(), "ts-export", "probes", "goldens"), $"{area}.json.gz", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var gz = new GZipStream(File.OpenRead(golden), CompressionMode.Decompress);
            using JsonDocument doc = JsonDocument.Parse(gz);
            if (!doc.RootElement.GetProperty("probes").TryGetProperty(id, out JsonElement probe)) continue;
            foreach (JsonProperty window in probe.GetProperty("windows").EnumerateObject())
                if (window.Value.TryGetProperty("first", out JsonElement first))
                    foreach (JsonElement r in first.EnumerateArray()) found.Add(r.Clone());
        }
        string? fix = Environment.GetEnvironmentVariable("FIX");
        if (string.IsNullOrEmpty(fix) || !Directory.Exists(fix)) return found;
        foreach (string file in Directory.EnumerateFiles(fix, $"{area}.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
            if (!doc.RootElement.GetProperty("probes").TryGetProperty(id, out JsonElement windows)) continue;
            foreach (JsonProperty window in windows.EnumerateObject())
                foreach (JsonElement r in window.Value.EnumerateArray()) found.Add(r.Clone());
        }
        return found;
    }

    /// <summary>The dotnet/ folder, found above the test binaries.</summary>
    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FireSim.slnx"))) return dir.FullName;
        throw new DirectoryNotFoundException("No FireSim.slnx above " + AppContext.BaseDirectory);
    }
}
