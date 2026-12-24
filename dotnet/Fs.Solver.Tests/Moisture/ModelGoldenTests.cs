// MoistureModel on a small synthetic terrain against the TypeScript in Node 22 (model.bin.gz): the branches that the
// recorded scenarios do not reach. It calls lanes K (physics, weather, night) and P1 (solar, fuel catalogue).
using System.Runtime.InteropServices;
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.Moisture;

using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

[TestClass]
public sealed class ModelGoldenTests
{
    static Tree? cache;

    static Tree File => cache ??= Golden.Load("model.bin.gz");

    static readonly string[] Fields = ["field", "afdrs", "anomaly", "fuelTemp", "airT", "airRH", "availability"];

    static float[] Field(MoistureModel m, string name) => name switch
    {
        "field" => m.Field,
        "afdrs" => m.Afdrs,
        "anomaly" => m.Anomaly,
        "fuelTemp" => m.FuelTemp,
        "airT" => m.AirT,
        "airRH" => m.AirRH,
        _ => m.Availability,
    };

    // FNV-1a over the bytes, as the golden script.
    static double Hash(float[] a)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in MemoryMarshal.AsBytes(a.AsSpan())) h = unchecked((h ^ b) * 0x01000193);
        return h;
    }

    static string Differences(MoistureModel m, object? hashes, string where)
    {
        var expected = Golden.Map(hashes);
        var wrong = Fields.Where(f => Golden.Number(expected[f]) != Hash(Field(m, f))).ToList();
        return wrong.Count == 0 ? "" : $"{where}: {string.Join(", ", wrong)} differ; ";
    }

    public static IEnumerable<int> Models => Enumerable.Range(0, Golden.List(File["models"]).Count);

    static (MoistureModel Model, Tree Record) Build(int index)
    {
        var rec = Golden.Map(Golden.List(File["models"])[index]);
        var terrain = Golden.Bind<Terrain.Terrain>(File["terrain"]);
        var fuel = Golden.Bind<FuelMap>(File["fuel"]);
        var derived = Golden.Bind<TerrainDerived>(File["derived"]);
        Action<MoistureParams>? opts = rec.GetValueOrDefault("params") is Tree p
            ? o =>
            {
                if (p.TryGetValue("spinUpLut", out var lut)) o.SpinUpLut = (bool)lut!;
                if (p.TryGetValue("calibrationWarnPp", out var warn)) o.CalibrationWarnPp = Golden.Number(warn);
            }
            : null;
        MoistureCellResolver? resolve = (bool)rec["local"]! ? CellParams.LocalMoistureCellParams : null;
        var model = new MoistureModel(terrain, fuel, derived, opts, resolve);
        var drought = Golden.Map(rec["drought"]);
        model.Initialise(Golden.Bind<WeatherSeries>(rec["series"]), Golden.Number(rec["t0"]), (Golden.Number(drought["kbdi"]), Golden.Number(drought["df"])),
            Golden.Bind<StableNightState>(rec["night"]));
        return (model, rec);
    }

    static void Step(MoistureModel model, Tree step)
    {
        if (step.GetValueOrDefault("airOffset") is Tree offset) model.SetAirOffset(Golden.Number(offset["t"]), Golden.Number(offset["td"]));
        model.Update(Golden.Bind<WeatherHour>(step["w"]), Golden.Bind<InsolationResult>(step["sun"]), Golden.Number(step["dt"]), Golden.Bind<MoistureContext>(step["ctx"]));
    }

    static void CompareCheckpoint(MoistureModel model, object? expected, string where, List<string> differences)
    {
        var ts = Golden.Map(expected);
        MoistureCheckpoint cp = model.Checkpoint();
        var offset = Golden.Map(ts["airOffset"]);
        if (!Golden.Same(Golden.Number(offset["dT"]), cp.AirOffset.DT) || !Golden.Same(Golden.Number(offset["dTd"]), cp.AirOffset.DTd)) differences.Add(where + ": airOffset differs");
        var copy = new Tree(ts);
        copy.Remove("airOffset");
        var mine = Golden.Map(Golden.AsTree(cp));
        mine.Remove("airOffset");
        if (Golden.Diff(copy, mine, where) is { } d) differences.Add(d);
    }

    static void CompareBreakdowns(MoistureModel model, object? expected, string where, List<string> differences)
    {
        foreach (object? node in Golden.List(expected))
        {
            var entry = Golden.Map(node);
            int k = (int)Golden.Number(entry["k"]);
            if (Golden.Diff(entry["b"], Golden.AsTree(model.Breakdown(k)), $"{where} breakdown of cell {k}") is { } d) differences.Add(d);
        }
    }

    /// <summary>
    /// What:  the spin-up of a model: fields, warnings, breakdowns and fuel families.
    /// Why:   rain memory, dew, the short-series fall-backs and the calibration warning are in no recording.
    /// ELI18: C# starts the moisture on a small hill and gets the same numbers as TypeScript.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Models))]
    [TestCategory("Moisture")]
    public void Initialise_SyntheticTerrain_HasTheTypeScriptState(int index)
    {
        // Arrange
        var (model, rec) = Build(index);

        // Act
        var differences = new List<string> { Differences(model, rec["afterInit"], "after initialise") };
        CompareBreakdowns(model, rec["breakdowns"], "after initialise", differences);
        if (Golden.Diff(rec["warnings"], model.Warnings.Cast<object?>().ToList(), "warnings") is { } w) differences.Add(w);
        var families = Enumerable.Range(0, 5).Select(k => (object?)Wire<MoistureFamily>.Name(model.FamilyAt(k))).ToList();
        if (Golden.Diff(rec["familyAt"], families, "familyAt") is { } f) differences.Add(f);

        // Assert
        Assert.AreEqual("", string.Concat(differences), (string)rec["name"]!);
    }

    /// <summary>
    /// What:  a series of updates (zero, negative and 3 h steps, NaN wind, atmosphere temperature, burnt cells, rain, air offset).
    /// Why:   these branches of the update are in no recording.
    /// ELI18: C# moves the moisture forward in time and gets the same numbers as TypeScript after each step.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Models))]
    [TestCategory("Moisture")]
    public void Update_SyntheticSteps_HasTheTypeScriptStateAfterEachStep(int index)
    {
        // Arrange
        var (model, rec) = Build(index);
        var steps = Golden.List(rec["steps"]);

        // Act
        var differences = new List<string>();
        for (int i = 0; i < steps.Count && differences.Count == 0; i++)
        {
            var step = Golden.Map(steps[i]);
            Step(model, step);
            if (Differences(model, step["after"], $"step {i}") is { Length: > 0 } d) differences.Add(d);
            if (step.GetValueOrDefault("checkpoint") is { } cp) CompareCheckpoint(model, cp, $"checkpoint at step {i}", differences);
        }
        if (differences.Count == 0)
        {
            var final = Golden.Map(rec["final"]);
            foreach (string f in Fields)
                if (Golden.Diff(final[f], Field(model, f), "final " + f) is { } d) differences.Add(d);
            CompareBreakdowns(model, rec["finalBreakdowns"], "final", differences);
            CompareCheckpoint(model, rec["finalCheckpoint"], "final checkpoint", differences);
        }

        // Assert
        Assert.IsEmpty(differences, (string)rec["name"]! + ": " + string.Join("; ", differences));
    }

    /// <summary>
    /// What:  restore of a checkpoint, then the same updates, against the run that was not interrupted.
    /// Why:   rewind in the app restores a checkpoint; a field that is not saved gives a different fire after a rewind.
    /// ELI18: The model goes back to a saved state and runs again. The numbers are the same as the first time.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Restore_ThenSameSteps_GivesTheSameState()
    {
        // Arrange
        var (model, rec) = Build(0);
        var steps = Golden.List(rec["steps"]).Select(Golden.Map).ToList();
        Step(model, steps[0]);
        MoistureCheckpoint saved = model.Checkpoint();
        float[] field = model.Field;
        foreach (var step in steps.Skip(1)) Step(model, step);
        var reference = Fields.Select(f => (float[])Field(model, f).Clone()).ToList();

        // Act
        model.Restore(saved);
        foreach (var step in steps.Skip(1)) Step(model, step);

        // Assert
        Assert.AreSame(field, model.Field);
        for (int i = 0; i < Fields.Length; i++) Assert.IsNull(Golden.Diff(reference[i], Field(model, Fields[i]), Fields[i]));
    }

    /// <summary>
    /// What:  the dates that the daily weather history can give, read as JavaScript reads them.
    /// Why:   a day such as 30 February runs into March in JavaScript; another reading would move the rain to another day.
    /// ELI18: C# reads a date text and gets the same day as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ParseDateMs_DailyHistoryTexts_EqualDateParse()
    {
        // Arrange
        var cases = Golden.List(File["dates"]).Select(Golden.Map).ToList();

        // Act
        var wrong = cases.Where(c => !Golden.Same(Golden.Number(c["ms"]), MoistureModel.ParseDateMs((string)c["s"]!))).Select(c => (string)c["s"]!).ToList();

        // Assert
        Assert.IsEmpty(wrong, string.Join(", ", wrong));
    }

    /// <summary>
    /// What:  the number text of the calibration warning against Number.toFixed.
    /// Why:   .NET rounds a half to even; the warning text would differ from the TypeScript.
    /// ELI18: C# writes a number with a fixed count of decimals and gets the same text as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ToFixed_GeneratedNumbers_EqualNumberToFixed()
    {
        // Arrange
        var cases = Golden.List(File["fixed"]).Select(Golden.Map).ToList();

        // Act
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            string got = MoistureModel.ToFixed(Golden.Number(c["x"]), (int)Golden.Number(c["digits"]));
            if (got != (string)c["s"]!) wrong.Add(FormattableString.Invariant($"{Golden.Number(c["x"]):R}: TypeScript {c["s"]}, C# {got}"));
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong));
    }
}
