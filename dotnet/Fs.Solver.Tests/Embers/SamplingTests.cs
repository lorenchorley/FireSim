// src/embers/sampling.test.ts and the generator goldens of the probes: the fast generator, the normal table and the
// class draws.
using System.Runtime.InteropServices;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Tests.Probes;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class SamplingTests
{
    private static readonly string Goldens = Path.Combine(Samples.Goldens, "generators.json.gz");

    private static List<EmberDraw> Draws(int c, int n, double seed = 3)
    {
        var r = new FastRng(seed);
        var all = new List<EmberDraw>(n);
        for (int q = 0; q < n; q++)
            all.Add(Sampling.SampleClass(EmberParams.Default.Classes[c], r, new EmberDraw { Vt0 = 0, TauF = 0, TauB = 0, Weight = 1 }));
        return all;
    }

    private static double[] Numbers(object? list) => ((List<object?>)list!).Select(v => (double)v!).ToArray();

    /// <summary>
    /// What:  the raw draws, the normal variates and the Poisson counts of FastRng against the TypeScript, for nine seeds.
    /// Why:   one different draw changes every ember that follows.
    /// ELI18: C# and TypeScript start from the same seed. Each random number must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    public void FastRng_SeedsOfTheGoldens_GivesTheTypeScriptStream()
    {
        // Arrange
        var seeds = (OrderedDictionary<string, object?>)RecordedFrames.At(RecordedFrames.Json(Goldens), "standalone", "seeds")!;

        foreach (var (seed, golden) in seeds)
        {
            double state = (double)RecordedFrames.At(golden, "initialState")!;
            var raw = new FastRng(state);
            var normal = new FastRng(state);
            var poisson = new FastRng(state);

            // Act
            double[] u32 = Enumerable.Range(0, 32).Select(_ => raw.Next() * 4294967296.0).ToArray();
            double[] normals = Enumerable.Range(0, 6).Select(_ => normal.Normal()).ToArray();
            double[] counts = new[] { 0.3, 3.7, 12, 55 }.Select(poisson.Poisson).ToArray();

            // Assert
            CollectionAssert.AreEqual(Numbers(RecordedFrames.At(golden, "u32")), u32, $"draws of seed {seed}");
            CollectionAssert.AreEqual(Numbers(RecordedFrames.At(golden, "fastNormal")), normals, $"normals of seed {seed}");
            CollectionAssert.AreEqual(Numbers(RecordedFrames.At(golden, "fastPoisson")), counts, $"counts of seed {seed}");
        }
    }

    /// <summary>
    /// What:  the 4096 entries of the normal table against the hash taken in TypeScript.
    /// Why:   the transport takes its turbulence from this table; one bit off moves embers.
    /// ELI18: The list of normal numbers must be exactly the same list as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    public void NormalTable_Built_IsBitForBitTheTypeScriptTable()
    {
        // Arrange
        object? golden = RecordedFrames.At(RecordedFrames.Json(Goldens), "tables", "NORMAL_TABLE");

        // Act
        uint hash = 0x811c9dc5;
        foreach (byte b in MemoryMarshal.AsBytes(Sampling.NormalTable.AsSpan())) hash = unchecked((hash ^ b) * 16777619u);

        // Assert
        Assert.AreEqual((string)RecordedFrames.At(golden, "h")!, hash.ToString("x8"));
    }

    /// <summary>
    /// What:  FastRng gives the same stream as the core generator and ends in the same state.
    /// Why:   the model hands the state back and forth between the two.
    /// ELI18: The fast generator and the normal generator give the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    public void FastRng_SameStateAsRng_GivesTheSameSequence()
    {
        // Arrange
        var a = new Rng(12345);
        var b = new FastRng(a.State);

        // Act
        var pairs = Enumerable.Range(0, 1000).Select(_ => (Fast: b.Next(), Core: a.Next())).ToList();

        // Assert
        foreach (var (fast, core) in pairs) Assert.AreEqual(core, fast);
        Assert.AreEqual(a.State, b.S);
    }

    /// <summary>
    /// What:  mean and variance of the normal table.
    /// Why:   a biased table gives a drift to every ember.
    /// ELI18: The normal numbers have a mean of zero and a spread of one.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    public void NormalTable_AllEntries_HaveZeroMeanAndUnitVariance()
    {
        // Arrange
        double[] table = Sampling.NormalTable;

        // Act
        double mean = table.Sum() / table.Length;
        double variance = table.Sum(z => z * z) / table.Length;

        // Assert
        Close(0, mean, 10);
        Close(1, variance, 10);
    }

    /// <summary>
    /// What:  two points of the inverse normal distribution.
    /// Why:   the table is built with it.
    /// ELI18: The test checks two well known values of the bell curve.
    /// </summary>
    [TestMethod]
    [TestCategory("Random")]
    [DataRow(0.975, 1.959964)]
    [DataRow(0.01, -2.326348)]
    public void InverseNormalCdf_KnownProbabilities_GivesTheKnownQuantile(double p, double expected)
    {
        // Arrange
        double probability = p;

        // Act
        double z = Sampling.InverseNormalCdf(probability);

        // Assert
        Close(expected, z, 5);
    }

    /// <summary>
    /// What:  fall speed, flaming time and life of the bark flakes.
    /// Why:   flakes are the main long range class.
    /// ELI18: A bark flake falls at 3 to 6 metres per second. It never flames longer than it lives.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_Flake_DrawsTheClippedLognormals()
    {
        // Arrange
        const int count = 20000;

        // Act
        var d = Draws(EmberConstants.ClsFlake, count);
        var v = d.Select(x => x.Vt0).OrderBy(x => x).ToArray();
        var flaming = d.Select(x => x.TauF).OrderBy(x => x).ToArray();

        // Assert
        Assert.IsTrue(v[0] >= 3 && v[^1] <= 6, $"{v[0]} to {v[^1]}");
        Close(4.5, v[v.Length >> 1], 1);
        Between(26, 34, flaming[flaming.Length >> 1]);
        Assert.IsTrue(d.All(x => x.TauF <= x.TauB));
    }

    /// <summary>
    /// What:  fall speed range of the bark ribbons and the longest life.
    /// Why:   ribbons make the longest spot fires.
    /// ELI18: A bark ribbon falls at a speed in a narrow range and lives at most 25 minutes.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_Ribbon_StaysInItsRanges()
    {
        // Arrange
        const int count = 20000;

        // Act
        var d = Draws(EmberConstants.ClsRibbon, count);

        // Assert
        Assert.IsTrue(d.All(x => x.Vt0 >= 5.2 && x.Vt0 <= 5.8 && x.TauB <= 1500 * 1.0001));
    }

    /// <summary>
    /// What:  the weighted mean life of the ribbons against the mean of the real distribution.
    /// Why:   wrong importance weights give a wrong share of long flights.
    /// ELI18: Some ribbons are drawn too often on purpose. Their weights must correct that.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_Ribbon_WeightedMeanLifeIsTheNatureMean()
    {
        // Arrange
        var rb = EmberParams.Default.RibbonTauB;
        double natureMean = (1 - rb.TailWeight) * 267.33 + (rb.TailWeight * (1500 - 429)) / Math.Log(1500.0 / 429);

        // Act
        var d = Draws(EmberConstants.ClsRibbon, 20000);
        double weights = d.Sum(x => x.Weight);
        double mean = d.Sum(x => x.Weight * x.TauB) / weights;

        // Assert
        Close(1, weights / d.Count, 1);
        Between(natureMean * 0.95, natureMean * 1.05, mean);
    }

    /// <summary>
    /// What:  speed, flaming time and life of leaves, twigs and heavy pieces.
    /// Why:   a mixed up class would change the short range fires.
    /// ELI18: The test checks the three kinds of small and heavy embers.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_LeafTwigAndHeavy_DrawTheirRanges()
    {
        // Arrange
        double k = EmberParams.Default.AlbiniK;

        // Act
        var leaves = Draws(EmberConstants.ClsLeaf, 2000);
        var twigs = Draws(EmberConstants.ClsTwig, 2000);
        var heavy = Draws(EmberConstants.ClsHeavy, 2000);

        // Assert
        Assert.IsTrue(leaves.All(x => x.Vt0 >= 1.5 && x.Vt0 <= 2.5 && x.TauB == 25 && x.TauF == 10));
        Assert.IsTrue(twigs.All(x => x.Vt0 >= 4 && x.Vt0 <= 7 && Math.Abs(x.TauB - k * x.Vt0) < 5e-4 && x.Weight == 1));
        Assert.IsTrue(heavy.All(x => x.Vt0 >= 8 && x.Vt0 <= 12 && x.TauB == 600));
    }

    /// <summary>
    /// What:  mean life and long tail of the flakes with importance sampling.
    /// Why:   the model draws long lives more often; a wrong weight would add long range fires that are not real.
    /// ELI18: The model looks at rare long flights more often, then counts each one for less.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SampleClass_FlakeImportanceSampling_IsUnbiasedAndFillsTheTail()
    {
        // Arrange
        double natureMean = 150 * Math.Exp(0.7 * 0.7 / 2); // 191.9 s
        const double natureTail = 0.0239; // share of LN(150, 0.7) above 600 s

        // Act
        var d = Draws(EmberConstants.ClsFlake, 100000, 11);
        double weights = d.Sum(x => x.Weight);
        double mean = d.Sum(x => x.Weight * x.TauB) / weights;
        double tail = d.Where(x => x.TauB > 600).Sum(x => x.Weight) / weights;
        double tailShare = d.Count(x => x.TauB > 600) / (double)d.Count;

        // Assert
        Close(1, weights / d.Count, 1);
        Between(natureMean * 0.97, natureMean * 1.03, mean);
        Between(natureTail * 0.85, natureTail * 1.15, tail);
        Above(4 * natureTail, tailShare);
        Assert.IsTrue(d.All(x => x.Weight <= 1 / (1 - 0.5) + 1e-9)); // bound of a defensive mixture
    }

    /// <summary>
    /// What:  the proposal mean of tau_b against the mean of the draws.
    /// Why:   the class weights start from it.
    /// ELI18: The expected life and the measured life must agree.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(EmberConstants.ClsFlake)]
    [DataRow(EmberConstants.ClsRibbon)]
    [DataRow(EmberConstants.ClsTwig)]
    public void ProposalMeanTauB_Class_MatchesTheSampleMean(int c)
    {
        // Arrange
        double expected = Sampling.ProposalMeanTauB(EmberParams.Default.Classes[c]);

        // Act
        double mean = Draws(c, 50000, 5).Average(x => x.TauB);

        // Assert
        Between(0.96, 1.04, mean / expected);
    }

    /// <summary>
    /// What:  the median life of the flakes and of the ribbons.
    /// Why:   the lowest class weight comes from it.
    /// ELI18: The test checks the middle life time of two kinds of ember.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(EmberConstants.ClsFlake, 150.0)]
    [DataRow(EmberConstants.ClsRibbon, 251.0)]
    public void MedianTauB_Class_IsTheDocumentedMedian(int c, double expected)
    {
        // Arrange
        var cls = EmberParams.Default.Classes[c];

        // Act
        double median = Sampling.MedianTauB(cls);

        // Assert
        Assert.AreEqual(expected, median);
    }
}
