// Area A9 (sampling, fall, plume rise, fuel of a cell) against the calls recorded from src/embers: every record with FIX,
// else the committed goldens.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Embers;

using Tree = OrderedDictionary<string, object?>;

[TestClass]
public sealed class RecordedCallTests
{
    private static double Num(object? v) => (double)v!;

    // Compares every recorded call of a probe in both scenarios; fails when there is no record.
    private static void Each(string probe, Action<CallRecord> check)
    {
        int calls = 0;
        foreach (string scenario in new[] { "katoomba3-fast", "katoomba3-standard" })
            foreach (var record in ProbeSet.Open(scenario).Calls(probe))
            {
                check(record);
                calls++;
            }
        Assert.IsGreaterThan(0, calls, probe);
    }

    private static FastRng Random(object? recorded)
    {
        var state = (Tree)recorded!;
        return new FastRng(0) { S = (uint)Num(state["s"]), Spare = Num(state["spare"]) };
    }

    /// <summary>
    /// What:  every recorded draw of the size, times and weight of a new ember, and the random state after it.
    /// Why:   one draw more or less moves every later ember.
    /// ELI18: C# draws new embers with the same random numbers as TypeScript. The result must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_RecordedCalls_GiveTheRecordedDrawAndState() => Each("A9/sampleClass", record =>
    {
        // Arrange
        var cls = Codec.Bind<EmberClassParams>(record.Args[0]);
        var r = Random(record.Args[1]);
        var p = EmberParams.Default;
        Exact.Same(record.Args[3], p, $"{record} params"); // the recorded run used the default parameters

        // Act
        var draw = Sampling.SampleClass(cls, r, new EmberDraw { Vt0 = 0, TauF = 0, TauB = 0, Weight = 1 }, p);

        // Assert
        var expected = (Tree)record.Result!;
        Exact.Same(expected["vt0"], draw.Vt0, $"{record} vt0");
        Exact.Same(expected["tauF"], draw.TauF, $"{record} tauF");
        Exact.Same(expected["tauB"], draw.TauB, $"{record} tauB");
        Exact.Same(expected["weight"], draw.Weight, $"{record} weight");
        var after = (Tree)record.ArgAfter(1)!;
        Assert.AreEqual((uint)Num(after["s"]), r.S, $"{record} state");
        Exact.Same(after["spare"], r.Spare, $"{record} spare");
    });

    /// <summary>
    /// What:  every recorded fall time of a burning ember.
    /// Why:   the distance beyond the edge of the map would be wrong.
    /// ELI18: The time an ember needs to fall must match TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void FallTime_RecordedCalls_GiveTheRecordedTime() => Each("A9/fallTime", record =>
    {
        // Arrange
        var a = record.Args;

        // Act
        double t = EmberPhysics.FallTime(Num(a[0]), Num(a[1]), Num(a[2]), Num(a[3]), Num(a[4]));

        // Assert
        Exact.Same(record.Result, t, record.ToString());
    });

    /// <summary>
    /// What:  every recorded integral of the fall of a burning ember.
    /// Why:   the fall time and the burnout height come from it.
    /// ELI18: How far an ember falls while it gets lighter must match TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void FallIntegral_RecordedCalls_GiveTheRecordedValue() => Each("A9/fallIntegral", record =>
    {
        // Arrange
        var a = record.Args;

        // Act
        double v = EmberPhysics.FallIntegral(Num(a[0]), Num(a[1]), Num(a[2]), Num(a[3]), Num(a[4]));

        // Assert
        Exact.Same(record.Result, v, record.ToString());
    });

    /// <summary>
    /// What:  every recorded plume rise, all four numbers.
    /// Why:   the loft height of the embers would be wrong.
    /// ELI18: The height of the smoke column must match TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void BriggsPlumeRise_RecordedCalls_GiveTheRecordedRise() => Each("A9/briggsPlumeRise", record =>
    {
        // Arrange
        var a = record.Args;

        // Act
        var rise = EmberPhysics.BriggsPlumeRise(Num(a[0]), Num(a[1]), Num(a[2]), Num(a[3]), Num(a[4]));

        // Assert
        var expected = (Tree)record.Result!;
        Exact.Same(expected["flux"], rise.Flux, $"{record} flux");
        Exact.Same(expected["windy"], rise.Windy, $"{record} windy");
        Exact.Same(expected["calm"], rise.Calm, $"{record} calm");
        Exact.Same(expected["rise"], rise.Rise, $"{record} rise");
    });

    /// <summary>
    /// What:  every recorded buoyancy flux of a fire line.
    /// Why:   the plume sources would have the wrong strength.
    /// ELI18: The push of the hot air must match TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void LineBuoyancyFlux_RecordedCalls_GiveTheRecordedFlux() => Each("A9/lineBuoyancyFlux", record =>
    {
        // Arrange
        var a = record.Args;

        // Act
        double flux = EmberPhysics.LineBuoyancyFlux(Num(a[0]), Num(a[1]), Num(a[2]), Num(a[3]));

        // Assert
        Exact.Same(record.Result, flux, record.ToString());
    });

    /// <summary>
    /// What:  every recorded fuel of an emitting cell from the catalogue, on the recorded fuel map.
    /// Why:   a cell would throw the wrong kind of ember.
    /// ELI18: What a piece of forest can throw must match TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void CatalogueCellFuel_RecordedCalls_GiveTheRecordedFuel()
    {
        // Arrange
        int calls = 0;
        foreach (string scenario in new[] { "katoomba3-fast", "katoomba3-standard" })
        {
            var frame = RecordedFrames.Frame(Path.Combine(RecordedFrames.Folder(scenario), "raw", "A10_EmberModel.emit-w0-0.bin"));
            var fuel = Codec.Bind<FuelMap>(((List<object?>)RecordedFrames.At(frame, "before", "args")!)[1]);
            foreach (var record in ProbeSet.Open(scenario).Calls("A9/catalogueCellFuel"))
            {
                // Act
                var got = FuelInfo.CatalogueCellFuel(fuel, (int)Num(record.Args[1]), new EmberCellFuel { Spotting = false, BarkClass = BarkClass.None, TauF = 0, Receptivity = 0, HOEff = 0, Family = FuelFamily.None, Flags = 0 });

                // Assert
                var expected = (Tree)record.Result!;
                Assert.AreEqual((bool)expected["spotting"]!, got.Spotting, $"{record} spotting");
                Exact.Same(expected["tauF"], got.TauF, $"{record} tauF");
                Exact.Same(expected["receptivity"], got.Receptivity, $"{record} receptivity");
                Exact.Same(expected["hOEff"], got.HOEff, $"{record} hOEff");
                Exact.Same(expected["flags"], (double)got.Flags, $"{record} flags");
                Assert.AreEqual((string)expected["barkClass"]!, got.BarkClass.ToString(), true, $"{record} barkClass");
                Assert.AreEqual((string)expected["family"]!, got.Family.ToString(), true, $"{record} family");
                calls++;
            }
        }
        Assert.IsGreaterThan(0, calls);
    }
}
