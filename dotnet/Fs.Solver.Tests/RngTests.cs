// src/core/rng.ts against the sequences that TypeScript drew from fixed seeds (goldens/generators.json.gz).
using System.Globalization;
using Fs.Solver.Core;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class RngTests
{
    private static OrderedDictionary<string, object?> Golden(uint seed)
    {
        var standalone = (OrderedDictionary<string, object?>)ProbeSet.Generators()["standalone"]!;
        var seeds = (OrderedDictionary<string, object?>)standalone["seeds"]!;
        return (OrderedDictionary<string, object?>)seeds[seed.ToString(CultureInfo.InvariantCulture)]!;
    }

    private static object? List<T>(IEnumerable<T> values) => values.Select(v => (object?)v).ToList();

    public static IEnumerable<object[]> Seeds =>
        new uint[] { 0, 1, 11, 12, 13, 14, 15, 0x7fffffff, 0xffffffff }.Select(seed => new object[] { seed });

    public static IEnumerable<object[]> PoissonSeeds => new uint[] { 0, 13, 0xffffffff }.Select(seed => new object[] { seed });

    /// <summary>
    /// What:  a generator of each seed starts in the state of the TypeScript.
    /// Why:   every later draw would differ.
    /// ELI18: C# and JavaScript start in the same way from the same number.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(Seeds))]
    public void State_FixedSeed_IsTheTypeScriptState(uint seed)
    {
        // Arrange
        var golden = Golden(seed);

        // Act
        var rng = new Rng(seed);

        // Assert
        Exact.Same(golden["initialState"], (double)rng.State, "initial state");
    }

    /// <summary>
    /// What:  from each seed, the uniforms are those of the TypeScript.
    /// Why:   every ember and spot fire depends on these numbers, draw by draw.
    /// ELI18: C# and JavaScript make the same random numbers from the same start number.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(Seeds))]
    public void Next_FixedSeed_GivesTheTypeScriptUniforms(uint seed)
    {
        // Arrange
        var golden = Golden(seed);
        var rng = new Rng(seed);

        // Act
        var next = Enumerable.Range(0, 32).Select(_ => rng.Next()).ToList();

        // Assert
        Exact.Same(golden["next"], List(next), "next");
    }

    /// <summary>
    /// What:  from each seed, the normal draws are those of the TypeScript.
    /// Why:   the scatter of the embers uses them.
    /// ELI18: C# and JavaScript make the same bell-curve numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(Seeds))]
    public void Normal_FixedSeed_GivesTheTypeScriptValues(uint seed)
    {
        // Arrange
        var golden = Golden(seed);
        var rng = new Rng(seed);

        // Act
        var normal = Enumerable.Range(0, 8).Select(_ => rng.Normal()).ToList();

        // Assert
        Exact.Same(golden["normal"], List(normal), "normal");
    }

    /// <summary>
    /// What:  the normal draws leave the generator in the state of the TypeScript.
    /// Why:   another number of uniforms per normal would move every later draw.
    /// ELI18: C# uses the same number of random numbers for a bell-curve number.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(Seeds))]
    public void Normal_FixedSeed_LeavesTheTypeScriptState(uint seed)
    {
        // Arrange
        var golden = Golden(seed);
        var rng = new Rng(seed);

        // Act
        for (int i = 0; i < 8; i++) rng.Normal();

        // Assert
        Exact.Same(golden["stateAfterNormal"], (double)rng.State, "state after normal");
    }

    /// <summary>
    /// What:  from each seed, the draws of a range are those of the TypeScript.
    /// Why:   ember sizes and landing positions use them.
    /// ELI18: C# and JavaScript make the same numbers between two limits.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(Seeds))]
    public void Range_FixedSeed_GivesTheTypeScriptValues(uint seed)
    {
        // Arrange
        var golden = Golden(seed);
        var rng = new Rng(seed);

        // Act
        var range = Enumerable.Range(0, 4).Select(_ => rng.Range(2, 5)).ToList();

        // Assert
        Exact.Same(golden["range"], List(range), "range");
    }

    private static OrderedDictionary<string, object?> PoissonGolden(uint seed) => (OrderedDictionary<string, object?>)Golden(seed)["poisson"]!;

    /// <summary>The counts for the recorded means, and the state before and after each one.</summary>
    private static (List<double> Counts, List<uint> States) Draw(uint seed)
    {
        var rng = new Rng(seed);
        var counts = new List<double>();
        var states = new List<uint> { rng.State };
        foreach (object? mean in (List<object?>)PoissonGolden(seed)["means"]!)
        {
            counts.Add(rng.Poisson((double)mean!));
            states.Add(rng.State);
        }
        return (counts, states);
    }

    /// <summary>
    /// What:  the Poisson counts are those of the TypeScript.
    /// Why:   the number of embers of a burst comes from them.
    /// ELI18: C# counts random events in the same way as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(PoissonSeeds))]
    public void Poisson_RecordedMeans_GivesTheTypeScriptCounts(uint seed)
    {
        // Arrange
        var golden = PoissonGolden(seed);

        // Act
        var (counts, _) = Draw(seed);

        // Assert
        Exact.Same(golden["values"], List(counts), "values");
    }

    /// <summary>
    /// What:  each Poisson count takes as many uniforms as in the TypeScript.
    /// Why:   one draw more or less moves every later random number.
    /// ELI18: C# uses the same number of random numbers for each count.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DynamicData(nameof(PoissonSeeds))]
    public void Poisson_RecordedMeans_TakesTheTypeScriptNumberOfDraws(uint seed)
    {
        // Arrange
        var draws = (List<object?>)PoissonGolden(seed)["draws"]!;

        // Act
        var (_, states) = Draw(seed);

        // Assert
        var expected = draws.Select((n, i) =>
        {
            var replay = new Rng(1) { State = states[i] };
            for (int k = 0; k < (double)n!; k++) replay.Next();
            return replay.State;
        }).ToList();
        CollectionAssert.AreEqual(expected, states.Skip(1).ToList());
    }
}
