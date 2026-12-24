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

    /// <summary>
    /// What:  from each seed, uniforms, normals, ranges and the state are those of the TypeScript.
    /// Why:   every ember and spot fire depends on these numbers, draw by draw.
    /// ELI18: C# and JavaScript make the same random numbers from the same start number.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(11u)]
    [DataRow(12u)]
    [DataRow(13u)]
    [DataRow(14u)]
    [DataRow(15u)]
    [DataRow(0x7fffffffu)]
    [DataRow(0xffffffffu)]
    public void Next_FixedSeed_GivesTheTypeScriptSequences(uint seed)
    {
        // Arrange
        var golden = Golden(seed);
        Rng a = new(seed), b = new(seed), d = new(seed);

        // Act
        var next = Enumerable.Range(0, 32).Select(_ => a.Next()).ToList();
        var normal = Enumerable.Range(0, 8).Select(_ => b.Normal()).ToList();
        var range = Enumerable.Range(0, 4).Select(_ => d.Range(2, 5)).ToList();

        // Assert
        Exact.Same(golden["initialState"], (double)new Rng(seed).State, "initial state");
        Exact.Same(golden["next"], List(next), "next");
        Exact.Same(golden["normal"], List(normal), "normal");
        Exact.Same(golden["stateAfterNormal"], (double)b.State, "state after normal");
        Exact.Same(golden["range"], List(range), "range");
    }

    /// <summary>
    /// What:  Poisson counts and the number of draws each one takes are those of the TypeScript.
    /// Why:   one draw more or less moves every later random number.
    /// ELI18: C# counts in the same way and uses the same number of random numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DataRow(0u)]
    [DataRow(13u)]
    [DataRow(0xffffffffu)]
    public void Poisson_RecordedMeans_GivesTheTypeScriptCountsAndDraws(uint seed)
    {
        // Arrange
        var golden = (OrderedDictionary<string, object?>)Golden(seed)["poisson"]!;
        var rng = new Rng(seed);
        var values = new List<double>();
        var states = new List<uint> { rng.State };

        // Act
        foreach (object? mean in (List<object?>)golden["means"]!)
        {
            values.Add(rng.Poisson((double)mean!));
            states.Add(rng.State);
        }

        // Assert
        var draws = (List<object?>)golden["draws"]!;
        Exact.Same(golden["values"], List(values), "values");
        for (int i = 0; i < draws.Count; i++)
        {
            var replay = new Rng(1) { State = states[i] };
            for (int k = 0; k < (double)draws[i]!; k++) replay.Next();
            Assert.AreEqual(states[i + 1], replay.State, $"draws of mean {i}");
        }
    }
}
