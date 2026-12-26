// The stress checks of src/sim/validation/fuzz.test.ts: random ground, weather and ignitions, extremes included, against the invariants of
// passMarks.json, and the tests of the checker itself. A failure is a finding to report, not something to correct in the solver.
using System.IO.Compression;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class FuzzTests
{
    static void Sweep(string id, int from, int count, QualityTier tier)
    {
        // Act
        int snapshots = 0;
        var failing = new List<string>();
        for (int seed = from; seed < from + count; seed++)
        {
            FuzzCase c = FuzzCase.Draw(seed, tier);
            var (problems, n) = c.Run();
            snapshots += n;
            if (problems.Count > 0) failing.Add($"[{c.Label}] {string.Join(" | ", problems)}");
        }
        Record(id, new { from, cases = count, snapshots, failing });

        // Assert
        Assert.IsEmpty(failing, string.Join('\n', failing));
    }

    /// <summary>
    /// What:  every snapshot of the forty seeded cases of the Fast tier and the four of the Standard tier against the invariants: no NaN, no
    ///        impossible area, no growth faster than the cap, no cell that un-burns, no speed left after the stop.
    /// Why:   an extreme but legal setup could give nonsense on the screen, and no ordinary scenario would show it.
    /// ELI18: We try many strange fires. No number may be impossible.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(1001, 40, QualityTier.Fast)]
    [DataRow(2001, 4, QualityTier.Standard)]
    public void Run_RandomFires_KeepTheInvariants(int from, int count, QualityTier tier)
    {
        // Arrange
        string id = $"F-fuzz-{tier}";
        // Act, Assert
        Sweep(id, from, count, tier);
    }

    /// <summary>
    /// What:  the same invariants in the long sweep: 500 more cases of the Fast tier and twenty of the Standard tier (FS_FUZZ_SWEEP=1).
    /// Why:   forty cases can miss a rare fault.
    /// ELI18: We try hundreds of strange fires. No number may be impossible.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(3001, 500, QualityTier.Fast)]
    [DataRow(2001, 20, QualityTier.Standard)]
    public void Run_LongSweepOfRandomFires_KeepsTheInvariants(int from, int count, QualityTier tier)
    {
        // Arrange
        if (Environment.GetEnvironmentVariable("FS_FUZZ_SWEEP") != "1") Assert.Inconclusive("Long: set FS_FUZZ_SWEEP=1.");
        // Act, Assert
        Sweep($"F-fuzz-sweep-{tier}", from, count, tier);
    }

    /// <summary>
    /// What:  the cases drawn here against those that the TypeScript wrote (FS_FUZZ, made by ts-export/fuzz/run.mjs): every field has the same hash.
    /// Why:   a seed would name another fire here than in the reports of the TypeScript, and the results could not be compared.
    /// ELI18: The two programs make the strange fires from the same numbers. The fires must be equal.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    public void Draw_SeedsOfTheTypeScript_GivesTheSameCases()
    {
        // Arrange
        if (Environment.GetEnvironmentVariable("FS_FUZZ") is not { Length: > 0 } folder) { Assert.Inconclusive("No cases: set FS_FUZZ."); return; }
        string[] files = [.. Directory.GetFiles(folder, "*.bin.gz").Order(StringComparer.Ordinal)];

        // Act
        string[] other = [.. files.Where(file =>
        {
            using var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
            var bytes = new MemoryStream();
            gz.CopyTo(bytes);
            int seed = int.Parse(Path.GetFileName(file).Split('.')[0]);
            ScenarioData drawn = FuzzCase.Draw(seed, seed is >= 2001 and < 3000 ? QualityTier.Standard : QualityTier.Fast).Setup.Scenario();
            return Hash.SnapshotHash(drawn) != Hash.SnapshotHash(((ToWorker.Init)Codec.DecodeMessage(bytes.ToArray())).Scenario);
        })];

        // Assert
        Assert.IsNotEmpty(files);
        Assert.IsEmpty(other, string.Join(' ', other.Select(Path.GetFileName)));
    }

    /// <summary>The last two snapshots of the first ten minutes of a real case without embers.</summary>
    static (FuzzStream Stream, SimSnapshot A, SimSnapshot B) Pair()
    {
        FuzzCase c = Enumerable.Range(1001, 40).Select(s => FuzzCase.Draw(s, QualityTier.Fast)).First(x => !x.Setup.Scenario().Options.Embers && x.Setup.Ignitions.Any(i => i.Time == 0));
        var snaps = new List<SimSnapshot>();
        (c.Setup with { OnSnapshot = snaps.Add }).Start().Advance(600);
        return (new FuzzStream(c.Setup.Scenario()), snaps[^2], snaps[^1]);
    }

    static int Burnt(SimSnapshot s) => Array.FindIndex(s.Fire.ArrivalTime, float.IsFinite);

    /// <summary>
    /// What:  two snapshots of an ordinary run, untouched, give no problem.
    /// Why:   a checker that always complains would be switched off, and the sweep with it.
    /// ELI18: A good fire must pass the check.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    public void Finish_SnapshotsAsTheEngineMadeThem_ReportsNothing()
    {
        // Arrange
        var (stream, a, b) = Pair();

        // Act
        stream.Push(a);
        stream.Push(b);

        // Assert
        Assert.AreEqual("", string.Join(" | ", stream.Finish()));
    }

    static readonly Dictionary<string, Action<SimSnapshot, SimSnapshot>> Damages = new()
    {
        ["NaN in arrivalTime"] = (_, b) => b.Fire.ArrivalTime[0] = float.NaN,
        ["NaN in ros"] = (_, b) => b.Fire.Ros[0] = float.NaN,
        ["non-finite stat perimeterKm"] = (_, b) => b.Stats.PerimeterKm = double.PositiveInfinity,
        ["negative burnt area"] = (_, b) => b.Stats.BurntAreaHa = -1,
        ["burnt area above the domain"] = (_, b) => b.Stats.BurntAreaHa = 1e9,
        ["burnt area decreased"] = (a, b) => b.Stats.BurntAreaHa = a.Stats.BurntAreaHa / 2,
        ["changed its arrival time"] = (a, b) => b.Fire.ArrivalTime[Burnt(a)] = float.PositiveInfinity,
        ["went back to an earlier state"] = (a, b) => b.Fire.BurnState[Burnt(a)] = (byte)BurnState.Unburnt,
        ["rate of spread above the cap: 7"] = (_, b) => b.Stats.MaxRos = 7,
        ["head rate of spread above the cap"] = (_, b) => b.Stats.HeadRos = 7,
        ["time went back"] = (a, b) => b.Time = a.Time - 60,
        ["runaway growth"] = (_, b) => b.Fire.ArrivalTime[FarCell(b)] = 1,
        ["a head rate is left after the stop"] = (a, b) =>
        {
            (a.Stats.HeadRos, a.Stats.BurningCells) = (5, 0);
            (b.Time, b.Stats.BurntAreaHa) = (a.Time + 600, a.Stats.BurntAreaHa);
        },
    };

    public static IEnumerable<object[]> DamageNames => Damages.Keys.Select(k => new object[] { k });

    /// <summary>The unburnt cell farthest from the first burnt one.</summary>
    static int FarCell(SimSnapshot s)
    {
        int nx = s.Fire.Grid.Nx, k0 = Burnt(s);
        return Enumerable.Range(0, s.Fire.ArrivalTime.Length).Where(k => !float.IsFinite(s.Fire.ArrivalTime[k])).MaxBy(k => Math.Pow(k % nx - k0 % nx, 2) + Math.Pow(k / nx - k0 / nx, 2));
    }

    /// <summary>
    /// What:  one damaged value in the second of two real snapshots is named by the checker.
    /// Why:   the sweep could pass because it looks at nothing.
    /// ELI18: We break one number on purpose. The check must see it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [DynamicData(nameof(DamageNames))]
    public void Finish_OneDamagedValue_NamesTheProblem(string problem)
    {
        // Arrange
        var (stream, a, b) = Pair();
        Damages[problem](a, b);

        // Act
        stream.Push(a);
        stream.Push(b);

        // Assert
        StringAssert.Contains(string.Join(" | ", stream.Finish()), problem);
    }

    /// <summary>
    /// What:  a speed shown with no burning cell is not a problem while the fire still grows.
    /// Why:   the first version of the TypeScript check complained in more than half of the cases, also for slow fires that moved.
    /// ELI18: The fire still moves. The speed on the screen is good. The check must stay quiet.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    public void Finish_SpeedWithNoFlameOnAGrowingFire_ReportsNothing()
    {
        // Arrange
        var (stream, a, b) = Pair();
        (a.Stats.HeadRos, a.Stats.BurningCells) = (5, 0);
        (b.Time, b.Stats.BurntAreaHa) = (a.Time + 600, a.Stats.BurntAreaHa * 1.5);

        // Act
        stream.Push(a);
        stream.Push(b);

        // Assert
        Assert.AreEqual("", string.Join(" | ", stream.Finish()));
    }
}
