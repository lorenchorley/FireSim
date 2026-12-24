// The 3-D air replayed over a recorded standard-tier run and compared, array by array, with what TypeScript had.
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.Atmosphere3D;

[TestClass]
public sealed class AirRunTests
{
    public TestContext TestContext { get; set; } = null!;

    private static AirRun Run(int threads = 1)
    {
        AirRun? run = AirRun.Open(threads);
        if (run is null) Assert.Inconclusive("No recorded standard-tier run (FIX).");
        return run;
    }

    /// <summary>
    /// What:  every step of the 900 s spin-up gives the recorded u, v, w, theta and smoke, on one and on several threads.
    /// Why:   a changed operation order, a float kept too wide or a thread race changes every run that starts after it.
    /// ELI18: We start the air as the old program did. After each step, the numbers must be the same, bit for bit.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void Step_SpinUpOfARecording_SameHashes(int threads)
    {
        // Arrange
        AirRun run = Run(threads);
        JsonElement records = run.Calls.GetProperty("A16/Atmosphere.step").GetProperty("spin");
        string? first = null;

        // Act
        int steps = run.SpinUp(k =>
        {
            string bad = run.Mismatches(records[k].GetProperty("s").GetProperty("a"));
            if (first is null && bad.Length > 0) first = $"spin-up step {k}: {bad}";
        });

        // Assert
        TestContext.WriteLine($"{steps} spin-up steps, threads {threads}");
        Assert.IsNull(first, first);
        Assert.AreEqual(records.GetArrayLength(), steps);
    }

    /// <summary>
    /// What:  the steps of the recorded run, with the fire's heat put into the air, give the recorded u, v, w, theta and smoke.
    /// Why:   the fire could push the air differently and no test without a fire would see it.
    /// ELI18: The fire heats the air. We give the same heat as before. The air must move in the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void Step_RecordedStepsWithFireHeat_SameHashes(int threads)
    {
        // Arrange
        AirRun run = Run(threads);
        run.SpinUp();
        int steps = run.Calls.GetProperty("A16/Atmosphere.addFireHeat").GetProperty("w0").GetArrayLength();
        string? first = null;

        // Act
        for (int k = 0; k < steps && first is null; k++)
        {
            run.MainStep(k);
            string bad = run.Mismatches(run.Steps[k].GetProperty("atm"));
            if (bad.Length > 0) first = $"step {k}: {bad}";
        }

        // Assert
        TestContext.WriteLine($"{steps} steps, threads {threads}");
        Assert.IsNull(first, first);
    }

    /// <summary>
    /// What:  the recorded steps after fifteen minutes of fire, from the recorded state, give the recorded u, v, w, theta and smoke.
    /// Why:   a fault that shows only with a strong plume and a later sun would not be seen in the first steps.
    /// ELI18: We put the air in the state it had later in the run. The next steps must give the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_LateRecordedSteps_SameHashes()
    {
        // Arrange
        AirRun run = Run();
        run.Resume();
        JsonElement heats = run.Calls.GetProperty("A16/Atmosphere.addFireHeat").GetProperty("w900");
        int k0 = 0;
        while (run.Steps[k0].GetProperty("t").GetDouble() < heats[0].GetProperty("t").GetDouble()) k0++;
        string? first = null;

        // Act
        for (int i = 0; i < heats.GetArrayLength() && first is null; i++)
        {
            run.MainStep(k0 + i, "w900", i);
            string bad = run.Mismatches(run.Steps[k0 + i].GetProperty("atm"));
            if (bad.Length > 0) first = $"step {k0 + i}: {bad}";
        }

        // Assert
        TestContext.WriteLine($"{heats.GetArrayLength()} late steps from step {k0}");
        Assert.IsNull(first, first);
    }

    /// <summary>
    /// What:  the inversion and the strongest updraft of the diagnostics at the recorded moments.
    /// Why:   the night rules and the explanations read these values; a wrong one changes the run or what the user is told.
    /// ELI18: The air gives a short report. The report must hold the same numbers as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Diagnostics_RecordedMoments_SameInversionAndUpdraft()
    {
        // Arrange
        AirRun run = Run();
        run.SpinUp();
        JsonElement records = run.Calls.GetProperty("A16/Atmosphere.diagnostics").GetProperty("w0");
        int steps = run.Calls.GetProperty("A16/Atmosphere.addFireHeat").GetProperty("w0").GetArrayLength();
        var expected = new List<string>();
        var actual = new List<string>();

        static string Text(double dTheta, double mixedTop, bool present, double updraft) => FormattableString.Invariant($"{dTheta:R} {mixedTop:R} {present} {updraft:R}");

        void Compare(JsonElement record)
        {
            JsonElement r = record.GetProperty("r"), inv = r.GetProperty("inversion");
            expected.Add(Text(inv.GetProperty("dTheta").GetDouble(), inv.GetProperty("mixedLayerTopAGL").GetDouble(),
                inv.GetProperty("present").GetBoolean(), r.GetProperty("maxUpdraft").GetDouble()));
            AtmosDiagnostics d = run.Atm.Diagnostics();
            actual.Add(Text(d.Inversion.DTheta, d.Inversion.MixedLayerTopAGL, d.Inversion.Present, d.MaxUpdraft));
        }

        // Act
        Compare(records[0]); // before the first step
        int next = 1;
        for (int k = 0; k < steps && next < records.GetArrayLength(); k++)
        {
            run.MainStep(k);
            if (records[next].GetProperty("t").GetDouble() == run.Steps[k].GetProperty("t").GetDouble()) Compare(records[next++]);
        }

        // Assert
        TestContext.WriteLine($"{actual.Count} diagnostics compared");
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  the wind the 3-D air gives to the fire: its bits for the recorded arguments, at the start, at the first step and late in the run.
    /// Why:   the fire spreads with this wind; a wrong value moves the fire front.
    /// ELI18: The fire asks the air for the wind. The answer must be the same as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("init")]
    [DataRow("w0")]
    [DataRow("w900")]
    public void FireWindTier_RecordedCall_SameBits(string window)
    {
        // Arrange
        AirRun run = Run();
        if (window == "w0") run.SpinUp();
        else if (window == "w900")
        {
            run.Resume();
            run.Clock(run.Calls.GetProperty("A16/Atmosphere.fireWindTier").GetProperty(window)[0].GetProperty("t").GetDouble());
        }
        var frame = run.Frame($"A16_Atmosphere.fireWindTier-{window}-0.bin");
        var args = Recorded.List(frame, "before", "args");
        var after = Recorded.List(frame, "after", "args");
        var outputs = new float[6][];
        for (int i = 0; i < 6; i++) outputs[i] = (float[])((float[])args[i]!).Clone();
        var ctx = Codec.Bind<FireWindContextExt>(args[6]!);
        // The fire's reach on each cell is the base class's: it is set by the whole call, before the tier's part.
        var scratch = new float[7][];
        for (int i = 0; i < 7; i++) scratch[i] = new float[outputs[0].Length];
        run.Atm.SurfaceWindForFire(run.FireGrid, scratch[0], scratch[1], scratch[2], scratch[3], scratch[4], scratch[5], scratch[6], ctx);

        // Act
        run.Call("FireWindTier", outputs[0], outputs[1], outputs[2], outputs[3], outputs[4], outputs[5], ctx, Recorded.Num(args[7]), null, null);

        // Assert
        string[] names = ["outU", "outV", "outBgU", "outBgV", "outIndU", "outIndV"];
        var bad = Enumerable.Range(0, 6).Select(i => Recorded.Diff(after[i], outputs[i]) is { } d ? $"{names[i]}: {d}" : null).Where(s => s is not null).ToArray();
        Assert.AreEqual("", string.Join("; ", bad));
    }

    /// <summary>Runs the recorded steps of a window and calls <paramref name="before"/> and <paramref name="after"/> around each.</summary>
    private static void Replay(AirRun run, string window, Action<int> before, Action<int> after)
    {
        if (window == "w0") run.SpinUp();
        else run.Resume();
        JsonElement heats = run.Calls.GetProperty("A16/Atmosphere.addFireHeat").GetProperty(window);
        int k0 = 0;
        while (run.Steps[k0].GetProperty("t").GetDouble() < heats[0].GetProperty("t").GetDouble()) k0++;
        for (int i = 0; i < heats.GetArrayLength(); i++)
        {
            before(k0 + i);
            run.MainStep(k0 + i, window, i);
            after(k0 + i);
        }
    }

    /// <summary>
    /// What:  the wind sampled at the recorded points, at the recorded moments, has the recorded bits.
    /// Why:   the embers fly with this wind; a wrong value moves every spot fire.
    /// ELI18: We ask the wind at the same places as before. The answers must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("w0")]
    [DataRow("w900")]
    public void Sample_RecordedPoints_SameBits(string window)
    {
        // Arrange
        AirRun run = Run();
        JsonElement records = run.Calls.GetProperty("A16/Atmosphere.sample").GetProperty(window);
        var at = new float[3];
        var bad = new List<string>();
        int compared = 0;

        // Act
        Replay(run, window, _ => { }, k =>
        {
            double t = run.Steps[k].GetProperty("t").GetDouble();
            foreach (JsonElement r in records.EnumerateArray())
            {
                if (r.GetProperty("t").GetDouble() != t) continue;
                JsonElement a = r.GetProperty("a");
                run.Atm.Sample(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble(), at);
                compared++;
                if (AirRun.Hash(MemoryMarshal.AsBytes<float>(at)) != r.GetProperty("z").GetProperty("3").GetProperty("h").GetString())
                    bad.Add($"call {r.GetProperty("i")}: {at[0]}, {at[1]}, {at[2]}");
            }
        });

        // Assert
        TestContext.WriteLine($"{compared} of {records.GetArrayLength()} recorded points compared");
        Assert.AreEqual("", string.Join("; ", bad));
        Assert.IsGreaterThan(0, compared);
    }

    /// <summary>
    /// What:  before each recorded step, the step length the air allows is the recorded number.
    /// Why:   another step length gives another run, step after step.
    /// ELI18: The air says how long the next step can be. It must say the same as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("w0")]
    [DataRow("w900")]
    public void MaxStableDt_RecordedSteps_SameValues(string window)
    {
        // Arrange
        AirRun run = Run();
        JsonElement records = run.Calls.GetProperty("A16/Atmosphere.maxStableDt").GetProperty(window);
        var expected = new List<double>();
        var actual = new List<double>();

        // Act
        Replay(run, window, k =>
        {
            foreach (JsonElement r in records.EnumerateArray())
                if (r.GetProperty("t").GetDouble() == run.Steps[k].GetProperty("t").GetDouble())
                {
                    expected.Add(r.GetProperty("r").GetDouble());
                    actual.Add(run.Atm.MaxStableDt());
                }
        }, _ => { });

        // Assert: the first step after a resume has no wind maxima of a step before it.
        if (window == "w900")
        {
            expected.RemoveAt(0);
            actual.RemoveAt(0);
        }
        TestContext.WriteLine($"{actual.Count} step lengths compared");
        CollectionAssert.AreEqual(expected, actual);
    }
}
