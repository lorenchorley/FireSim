// Area A4 against the recorded samples of the TypeScript (dotnet/reports/3-probes.md): the tables, the recorded scalar
// calls and the raw frames. The recordings are read from FIX; without it these tests are inconclusive.
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Moisture;

using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

[TestClass]
public sealed class ReplayTests
{
    public TestContext TestContext { get; set; } = null!;

    static string Hash(double[] a)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in MemoryMarshal.AsBytes(a.AsSpan())) h = unchecked((h ^ b) * 0x01000193);
        return h.ToString("x8");
    }

    /// <summary>
    /// What:  the four look-up tables of the moisture kernel have the recorded hashes.
    /// Why:   one wrong bit in a table changes the moisture of some cells only, which is hard to see.
    /// ELI18: C# builds the same tables of numbers as TypeScript, to the last bit.
    /// </summary>
    [TestMethod]
    [DataRow("FAST_TABLES", "esat")]
    [DataRow("FAST_TABLES", "rateT")]
    [DataRow("FAST_TABLES", "edk")]
    [DataRow("EXPNEG_TABLE", "table")]
    [TestCategory("Moisture")]
    public void LookUpTable_AtStart_HasTheRecordedHash(string group, string name)
    {
        // Arrange
        using var json = JsonDocument.Parse(Samples.Bytes(Path.Combine(Samples.Goldens, "generators.json.gz")));
        JsonElement recorded = json.RootElement.GetProperty("tables").GetProperty(group).GetProperty(name);
        double[] table = name switch { "esat" => FastTables.Esat, "rateT" => FastTables.RateT, "edk" => FastTables.Edk, _ => ExpNegTable.Table };

        // Act
        string got = Hash(table);

        // Assert
        Assert.AreEqual(recorded.GetProperty("n").GetInt32(), table.Length);
        Assert.AreEqual(recorded.GetProperty("h").GetString(), got);
    }

    static double Number(JsonElement e) => e.ValueKind == JsonValueKind.Object
        ? e.GetProperty("$num").GetString() switch { "NaN" => double.NaN, "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity, _ => -0.0 }
        : e.ValueKind is JsonValueKind.True ? 1 : e.ValueKind is JsonValueKind.False ? 0 : e.GetDouble();

    // Every recorded call of a probe in every scenario: the arguments and the result.
    int ReplayCalls(string probe, Func<JsonElement, double> run, List<string> differences)
    {
        int count = 0;
        foreach (string file in Samples.Recorded("A4.json"))
        {
            using var json = JsonDocument.Parse(Samples.Bytes(file));
            if (!json.RootElement.GetProperty("probes").TryGetProperty(probe, out JsonElement windows)) continue;
            foreach (JsonProperty window in windows.EnumerateObject())
                foreach (JsonElement call in window.Value.EnumerateArray())
                {
                    count++;
                    double expected = Number(call.GetProperty("r"));
                    double got = run(call.GetProperty("a"));
                    if (!Golden.Same(expected, got)) differences.Add($"{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file))))} {window.Name} {call.GetProperty("i")}: {expected:R} against {got:R}");
                }
        }
        return count;
    }

    static void Need()
    {
        if (Samples.Fix == null) Assert.Inconclusive("FIX is not set: no recordings.");
    }

    /// <summary>
    /// What:  every recorded call of the AFDRS moisture with a family code.
    /// Why:   the moisture kernel calls it for every cell.
    /// ELI18: C# gives the same answers as the recorded TypeScript calls.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void AfdrsMoistureCode_RecordedCalls_HaveTheSameBits()
    {
        // Arrange
        Need();
        var differences = new List<string>();

        // Act
        int count = ReplayCalls("A4/afdrsMoistureCode",
            a => Afdrs.AfdrsMoistureCode((MFam)(int)Math.Truncate(Number(a[0])), Number(a[1]), Number(a[2]), (int)Math.Truncate(Number(a[3])), a[4].GetBoolean(), Number(a[5])), differences);

        // Assert
        TestContext.WriteLine($"{count} calls compared");
        Assert.IsGreaterThan(0, count);
        Assert.IsEmpty(differences, string.Join("; ", differences.Take(5)));
    }

    /// <summary>
    /// What:  every recorded call of the fuel availability of a cell.
    /// Why:   it decides how much fuel burns in every cell.
    /// ELI18: C# gives the same answers as the recorded TypeScript calls.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void CellAvailability_RecordedCalls_HaveTheSameBits()
    {
        // Arrange
        Need();
        var differences = new List<string>();

        // Act
        int count = ReplayCalls("A4/cellAvailability",
            a => Availability.CellAvailability(Wire<MoistureFamily>.Parse(a[0].GetString()!), Number(a[1]), Number(a[2]), Number(a[3]), a.GetArrayLength() > 4 ? Number(a[4]) : 0), differences);

        // Assert
        TestContext.WriteLine($"{count} calls compared");
        Assert.IsGreaterThan(0, count);
        Assert.IsEmpty(differences, string.Join("; ", differences.Take(5)));
    }

    static readonly string[] Outputs = ["field", "afdrs", "anomaly", "fuelTemp", "airT", "airRH"];

    static double D(Tree t, string key) => Golden.Number(t[key]);

    static MoistureModel.UnitSet Units(Tree u)
    {
        var set = new MoistureModel.UnitSet((int)D(u, "n"));
        ((byte[])u["fam"]!).CopyTo(set.Fam, 0);
        foreach (var (key, target) in new (string, float[])[]
                 {
                     ("z", set.Z), ("hav", set.Hav), ("cover", set.Cover), ("lai", set.Lai), ("laiRef", set.LaiRef), ("cRef", set.CRef), ("wrf", set.Wrf), ("uFac", set.UFac),
                     ("tauD", set.TauD), ("tauDRef", set.TauDRef), ("sC", set.SC), ("gully", set.Gully), ("offset", set.Offset), ("mLag", set.MLag), ("lDew", set.LDew), ("hE", set.HE),
                     ("field", set.Field), ("afdrs", set.Afdrs), ("anomaly", set.Anomaly), ("fuelTemp", set.FuelTemp), ("airT", set.AirT), ("airRH", set.AirRH),
                 })
            ((float[])u[key]!).CopyTo(target, 0);
        return set;
    }

    static MoistureModel.StepForcing Forcing(Tree f) => new()
    {
        DtS = D(f, "dtS"), Init = (bool)f["init"]!, TS = D(f, "tS"), TdS = D(f, "tdS"), ZS = D(f, "zS"), Lapse = D(f, "lapse"), DTheta = D(f, "dTheta"), HInv = D(f, "hInv"),
        SunElev = D(f, "sunElev"), CloudFrac = D(f, "cloudFrac"), Period = (int)D(f, "period"), AfdrsNight = (bool)f["afdrsNight"]!, Mc2 = D(f, "mc2"), P48 = D(f, "p48"),
        StepRain = D(f, "stepRain"), Damp = D(f, "damp"), GullyFade = D(f, "gullyFade"), AnomalyOn = (bool)f["anomalyOn"]!, DirectRef = D(f, "directRef"),
        DiffuseRef = D(f, "diffuseRef"), Direct = f.GetValueOrDefault("direct") as float[], Total = f.GetValueOrDefault("total") as float[], U10 = f.GetValueOrDefault("u10") as float[],
        U10Scalar = D(f, "u10Scalar"), AirT = f.GetValueOrDefault("airT") as float[], Burnt = f.GetValueOrDefault("burnt") as byte[],
    };

    static Tree Frame(string file) => (Tree)Codec.DecodeValue(Samples.Bytes(file))!;

    static object? At(object? node, params string[] path)
    {
        foreach (string key in path) node = ((Tree)node!)[key];
        return node;
    }

    /// <summary>
    /// What:  one kernel step from the recorded units and forcing gives the recorded arrays.
    /// Why:   it is the hot loop of the moisture model; it proves every cell of a real terrain.
    /// ELI18: C# does one calculation step on the real map and gets the same numbers as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Advance_RecordedFrames_HaveTheSameBits()
    {
        // Arrange
        Need();
        var files = Samples.Recorded("A4_MoistureModel.advance-*.bin");
        var parameters = MoistureParams.Default;
        double kRef = FuelPhysics.ReferenceRate(parameters);
        var differences = new List<string>();

        // Act
        foreach (string file in files)
        {
            Tree frame = Frame(file);
            var before = (List<object?>)At(frame, "before", "args")!;
            var after = (Tree)((List<object?>)At(frame, "after", "args")!)[0]!;
            var units = Units((Tree)before[0]!);
            MoistureModel.Advance(units, Forcing((Tree)before[1]!), parameters, kRef, new double[1002], new float[units.N]);
            float[][] got = [units.Field, units.Afdrs, units.Anomaly, units.FuelTemp, units.AirT, units.AirRH, units.MLag, units.LDew, units.HE];
            string[] names = [.. Outputs, "mLag", "lDew", "hE"];
            for (int i = 0; i < names.Length; i++)
                if (Golden.Diff(after[names[i]], got[i], Path.GetFileName(file) + " " + names[i]) is { } d) differences.Add(d);
        }

        // Assert
        TestContext.WriteLine($"{files.Count} frames compared");
        Assert.IsGreaterThan(0, files.Count);
        Assert.IsEmpty(differences, string.Join("; ", differences.Take(5)));
    }

    static void CompareState(MoistureModel m, object? state, string where, List<string> differences)
    {
        var ts = (Tree)state!;
        float[][] got = [m.Field, m.Afdrs, m.Anomaly, m.FuelTemp, m.AirT, m.AirRH, m.Availability];
        string[] names = [.. Outputs, "availability"];
        for (int i = 0; i < names.Length; i++)
            if (Golden.Diff(ts[names[i]], got[i], where + " " + names[i]) is { } d) differences.Add(d);
        MoistureCheckpoint c = m.Checkpoint();
        foreach (var (key, value) in new (string, double)[] { ("zS", c.ZS), ("tLastRain", c.TLastRain), ("kbdi", c.Kbdi), ("df", c.Df), ("lastTime", c.LastTime), ("airOffsetT", c.AirOffset.DT), ("airOffsetTd", c.AirOffset.DTd) })
            if (!Golden.Same(D(ts, key), value)) differences.Add($"{where} {key}: {D(ts, key):R} against {value:R}");
        if ((bool)ts["initialised"]! != c.Initialised) differences.Add(where + " initialised");
        if (Golden.Diff(ts["rain"], Golden.AsTree(c.Rain), where + " rain") is { } r) differences.Add(r);
    }

    /// <summary>
    /// What:  the spin-up of a recorded scenario, then its two recorded updates, against the recorded state.
    /// Why:   it is the proof of the whole moisture model on the real terrain and weather.
    /// ELI18: C# runs the start and two steps of a recorded fire day and gets the same map as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void InitialiseAndUpdate_RecordedScenarios_HaveTheSameBits()
    {
        // Arrange
        Need();
        var starts = Samples.Recorded("A4_MoistureModel.initialise-*.bin");
        var differences = new List<string>();
        int updates = 0;

        // Act
        foreach (string file in starts)
        {
            string run = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file)))!;
            var scenario = ((ToWorker.Init)Codec.DecodeMessage(Samples.Bytes(Path.Combine(run, "init.bin")))).Scenario;
            var model = new MoistureModel(scenario.Terrain, scenario.Fuel, Analysis.TerrainDerived(scenario.Terrain));
            Tree frame = Frame(file);
            var args = (List<object?>)At(frame, "before", "args")!;
            var drought = (Tree)args[2]!;
            model.Initialise(Golden.Bind<WeatherSeries>(args[0]), Golden.Number(args[1]), (D(drought, "kbdi"), D(drought, "df")), Golden.Bind<StableNightState>(args[3]));
            string name = Path.GetFileName(run);
            CompareState(model, At(frame, "after", "state"), name + " initialise", differences);
            foreach (string window in new[] { "w0", "w600" })
            {
                string update = Path.Combine(Path.GetDirectoryName(file)!, $"A4_MoistureModel.update-{window}-0.bin");
                if (!File.Exists(update)) continue;
                Tree u = Frame(update);
                var a = (List<object?>)At(u, "before", "args")!;
                model.Update(Golden.Bind<WeatherHour>(a[0]), Golden.Bind<InsolationResult>(a[1]), Golden.Number(a[2]), Golden.Bind<MoistureContext>(a[3]));
                CompareState(model, At(u, "after", "state"), $"{name} update {window}", differences);
                updates++;
            }
        }

        // Assert
        TestContext.WriteLine($"{starts.Count} spin-ups and {updates} updates compared");
        Assert.IsGreaterThan(0, starts.Count);
        Assert.IsEmpty(differences, string.Join("; ", differences.Take(8)));
    }

    static string Hash(float[] a)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in MemoryMarshal.AsBytes(a.AsSpan())) h = unchecked((h ^ b) * 0x01000193);
        return h.ToString("x8");
    }

    /// <summary>
    /// What:  the spin-up of every recorded scenario against the recorded hash of each state array.
    /// Why:   only two scenarios have full frames; the others are on other terrain and at other sizes.
    /// ELI18: C# starts each recorded fire day and its maps have the same fingerprint as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_EveryRecordedScenario_HasTheRecordedStateHashes()
    {
        // Arrange
        Need();
        var files = Samples.Recorded("A4.json");
        var differences = new List<string>();

        // Act
        foreach (string file in files)
        {
            string run = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file)))!;
            var scenario = ((ToWorker.Init)Codec.DecodeMessage(Samples.Bytes(Path.Combine(run, "init.bin")))).Scenario;
            var model = new MoistureModel(scenario.Terrain, scenario.Fuel, Analysis.TerrainDerived(scenario.Terrain));
            using var json = JsonDocument.Parse(Samples.Bytes(file));
            JsonElement call = json.RootElement.GetProperty("probes").GetProperty("A4/MoistureModel.initialise").GetProperty("init")[0];
            JsonElement drought = call.GetProperty("a")[2], n = call.GetProperty("a")[3];
            double? Maybe(string key) => n.GetProperty(key).ValueKind == JsonValueKind.Null ? null : Number(n.GetProperty(key));
            var night = new StableNightState
            {
                DTheta = Number(n.GetProperty("dTheta")), DThetaAtSunrise = Number(n.GetProperty("dThetaAtSunrise")), TSunrise = Maybe("tSunrise"),
                DThetaMax = Number(n.GetProperty("dThetaMax")), HInv = Number(n.GetProperty("hInv")), Gate = Number(n.GetProperty("gate")), TBreak = Maybe("tBreak"),
                Sn = Number(n.GetProperty("sn")),
            };
            model.Initialise(scenario.Weather, Number(call.GetProperty("a")[1]), (Number(drought.GetProperty("kbdi")), Number(drought.GetProperty("df"))), night);
            JsonElement state = call.GetProperty("s").GetProperty("a");
            float[][] got = [model.Field, model.Afdrs, model.Anomaly, model.FuelTemp, model.AirT, model.AirRH, model.Availability];
            string[] names = [.. Outputs, "availability"];
            for (int i = 0; i < names.Length; i++)
                if (state.GetProperty(names[i]).GetProperty("h").GetString() != Hash(got[i])) differences.Add($"{Path.GetFileName(run)} {names[i]}");
        }

        // Assert
        Assert.IsGreaterThan(0, files.Count);
        Assert.IsEmpty(differences, $"{files.Count} scenarios: " + string.Join("; ", differences.Take(12)));
    }
}
