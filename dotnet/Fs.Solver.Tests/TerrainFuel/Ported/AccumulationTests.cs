// src/fuel/accumulation.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;

[TestClass]
public sealed class AccumulationTests
{
    static readonly double T0 = new DateTimeOffset(2026, 9, 27, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    const int W = (int)FireHistoryKind.Wildfire, Pb = (int)FireHistoryKind.PrescribedBurn;
    static ResolvedFuelClass Dsf => Catalogue.ResolveClass((int)FuelType.DryForestShrubby);
    static FuelParams P => FuelParams.ResolveFuelParams();

    static CellHistory Hist(params (double YearsBefore, int Kind)[] records)
    {
        CellHistory h = Accumulation.MakeCellHistory();
        h.N = records.Length;
        for (int q = 0; q < records.Length; q++)
        {
            h.Tb[q] = T0 - records[q].YearsBefore * FuelParams.YearMs;
            h.Kind[q] = (byte)records[q].Kind;
        }
        return h;
    }

    static FuelState Accumulate(ResolvedFuelClass cls, CellHistory h, FuelParams? p = null, double severity = 0) =>
        Accumulation.Accumulate(cls, h, T0, p ?? P, severity, Accumulation.MakeFuelState());

    /// <summary>
    /// What:  surface fuel 1 to 20 years after a wildfire in Sydney montane dry forest.
    /// Why:   these are the worked figures of the specification.
    /// ELI18: After a fire the fuel grows back quickly, then more slowly.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(1.0, 2.27, 0.53)]
    [DataRow(2.0, 4.18, 0.98)]
    [DataRow(5.0, 8.30, 1.95)]
    [DataRow(10.0, 11.85, 2.78)]
    [DataRow(20.0, 14.02, 3.29)]
    public void Evolve_YearsAfterAWildfire_MatchesTheWorkedExample(double years, double load, double score)
    {
        // Arrange
        CellHistory h = Hist((years, W));

        // Act
        double surface = Accumulation.Evolve(14.5, 0.17, 0.4, 0, h, T0), olson = Accumulation.Olson(14.5, 0, 0.17, years);
        double hazard = Accumulation.Evolve(3.4, 0.17, 0.4, 0, h, T0);

        // Assert
        Close(surface, load, 2);
        Close(olson, load, 2);
        Close(hazard, score, 2);
    }

    /// <summary>
    /// What:  the fuel 6.8 years after a fire.
    /// Why:   it is the age of the 2019-20 burns in the demo sites.
    /// ELI18: Almost seven years after a fire, about two thirds of the fuel is back.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Evolve_BlackSummerAge_Carries69Percent()
    {
        // Arrange
        CellHistory h = Hist((6.8, W));

        // Act
        double x = Accumulation.Evolve(14.5, 0.17, 0.4, 0, h, T0);

        // Assert
        Close(x, 9.94, 2);
        Close(x / 14.5, 0.69, 2);
    }

    /// <summary>
    /// What:  a cell with no fire record.
    /// Why:   no record means the full fuel load.
    /// ELI18: With no old fire the fuel is at its maximum.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Evolve_NoRecord_StaysAtSteadyState()
    {
        // Arrange
        CellHistory h = Hist();

        // Act
        double x = Accumulation.Evolve(14.5, 0.17, 0.4, 0, h, T0);

        // Assert
        Assert.AreEqual(14.5, x);
    }

    /// <summary>
    /// What:  a prescribed burn on fuel at steady state, at once and two years later.
    /// Why:   a burn leaves part of the fuel.
    /// ELI18: A planned burn removes 60 percent of the fuel. The rest grows again.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Evolve_PrescribedBurn_KeepsAPartOfTheFuel()
    {
        // Arrange
        double keep = 1 - P.Patchiness;

        // Act
        double atOnce = Accumulation.Evolve(14.5, 0.17, keep, 0, Hist((0, Pb)), T0);
        double later = Accumulation.Evolve(14.5, 0.17, keep, 0, Hist((2, Pb)), T0);

        // Assert
        Close(atOnce, 5.8, 6);
        Close(later, 14.5 - 8.7 * Math.Exp(-0.34), 6);
        Close(later, 8.31, 2);
    }

    /// <summary>
    /// What:  a wildfire followed by a prescribed burn.
    /// Why:   each fire starts from what the last one left.
    /// ELI18: Two fires in a row are applied one after the other.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Evolve_TwoFires_ChainsTheResiduals()
    {
        // Arrange
        double x6 = Accumulation.Olson(14.5, 0, 0.17, 6), expected = Accumulation.Olson(14.5, 0.4 * x6, 0.17, 4);

        // Act
        double x = Accumulation.Evolve(14.5, 0.17, 0.4, 0, Hist((10, W), (4, Pb)), T0);

        // Assert
        Close(x, expected, 9);
    }

    /// <summary>
    /// What:  a fire of unknown kind and a burn drawn by the user.
    /// Why:   each kind has its own remaining share.
    /// ELI18: An unknown fire removes all. A user burn keeps what the user set.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Evolve_UnknownAndUserBurn_UseTheirOwnRetention()
    {
        // Arrange
        CellHistory unknown = Hist((0, (int)FireHistoryKind.Unknown)), user = Hist((0, History.FireKindUserBurn));

        // Act
        double a = Accumulation.Evolve(10, 0.2, 0.4, 0.5, unknown, T0), b = Accumulation.Evolve(10, 0.2, 0.4, 0.5, user, T0);

        // Assert
        Assert.AreEqual(0, a);
        Close(b, 5, 9);
    }

    /// <summary>
    /// What:  every layer just after a prescribed burn.
    /// Why:   the upper layers burn less than the ground layers.
    /// ELI18: A planned burn removes more from the ground than from the shrubs. The tree tops stay.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_PrescribedBurn_ScalesEachLayer()
    {
        // Arrange
        CellHistory h = Hist((0, Pb));

        // Act
        FuelState st = Accumulate(Dsf, h);

        // Assert
        Close(st.S, 14.5 * 0.4, 6);
        Close(st.Ns, 1.9 * 0.4, 6);
        Close(st.El, 4.9 * 0.7, 6);
        Close(st.B, 2.67 * 0.7, 6);
        Close(st.O, 3.5, 6);
        Close(st.FhsS, 3.4 * 0.4, 6);
        Close(st.FhsEl, 3.3 * 0.7, 6);
        Assert.AreEqual(2, st.BarkHazard);
        Assert.AreEqual(Pb, st.LastKind);
        Assert.AreEqual(0, st.PostFireW);
        Close(st.Tsf, 0, 9);
    }

    /// <summary>
    /// What:  the bark hazard with no fire record.
    /// Why:   long-range spotting needs it.
    /// ELI18: Old stringybark has a high bark danger.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_NoRecord_GivesBarkHazard3()
    {
        // Arrange
        CellHistory h = Hist();

        // Act
        FuelState st = Accumulate(Dsf, h);

        // Assert
        Assert.AreEqual(3, st.BarkHazard);
        Assert.IsTrue(double.IsNaN(st.Tsf));
    }

    /// <summary>
    /// What:  the shrub pulse 6.8 years after a wildfire.
    /// Why:   the thicket after a fire carries fire more than the normal curve says.
    /// ELI18: Some years after a fire there are more shrubs than usual.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_PostFireRegime_BlendsTheShrubPulse()
    {
        // Arrange
        const double t = 6.8, w = 0.5;
        static double Std(double xss, double k) => xss * (1 - Math.Exp(-k * t));

        // Act
        FuelState st = Accumulate(Dsf, Hist((t, W)));

        // Assert
        Assert.AreEqual(w, st.PostFireW);
        Close(st.S, (1 - w) * Std(14.5, 0.17) + w * Std(14.5, 0.17 * 0.67), 6);
        Close(st.Ns, (1 - w) * Std(1.9, 0.17) + w * Std(4 * 1.9, 0.45), 6);
        Close(st.El, (1 - w) * Std(4.9, 0.2) + w * Std(2.5 * 4.9, 0.45), 6);
        Close(st.B, (1 - w) * Std(2.67, 0.1) + w * Std(2.67, 0.02), 6);
        Greater(st.Ns, Std(1.9, 0.17));
        Greater(st.El, Std(4.9, 0.2));
        AtMost(st.FhsEl, 4);
    }

    /// <summary>
    /// What:  which classes can have the post-fire regime.
    /// Why:   wet forest and heath do not have it.
    /// ELI18: Only some forests grow the extra shrubs after a fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow((int)FuelType.DryForestShrubby, true)]
    [DataRow(30, true)]
    [DataRow((int)FuelType.WetForest, false)]
    [DataRow((int)FuelType.Heath, false)]
    public void PostFireEligible_Class_FollowsTheList(int classId, bool expected)
    {
        // Arrange
        ResolvedFuelClass cls = Catalogue.ResolveClass(classId);

        // Act
        bool eligible = Accumulation.PostFireEligible(cls);

        // Assert
        Assert.AreEqual(expected, eligible);
    }

    /// <summary>
    /// What:  the post-fire weight by years, fire kind, class and severity.
    /// Why:   the limits decide where the pulse applies.
    /// ELI18: The extra shrubs appear from 1 to 15 years after a wildfire. A hot fire gives more.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(0.5, W, (int)FuelType.DryForestShrubby, 0, 0.0)]
    [DataRow(16.0, W, (int)FuelType.DryForestShrubby, 0, 0.0)]
    [DataRow(5.0, Pb, (int)FuelType.DryForestShrubby, 0, 0.0)]
    [DataRow(5.0, W, (int)FuelType.Heath, 0, 0.0)]
    [DataRow(5.0, W, (int)FuelType.DryForestShrubby, 2, 1.0)]
    [DataRow(5.0, W, (int)FuelType.DryForestShrubby, 1, 0.0)]
    [DataRow(5.0, W, (int)FuelType.SnowGumWoodland, 0, 0.5)]
    public void Accumulate_AgeKindAndSeverity_SetsThePostFireWeight(double years, int kind, int classId, int severity, double weight)
    {
        // Arrange
        CellHistory h = Hist((years, kind));

        // Act
        FuelState st = Accumulate(Catalogue.ResolveClass(classId), h, severity: severity);

        // Assert
        Assert.AreEqual(weight, st.PostFireW);
    }

    /// <summary>
    /// What:  a changed patchiness of planned burns.
    /// Why:   the parameter would be silently ignored.
    /// ELI18: When a burn is less patchy, it leaves more fuel as set.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_CustomPatchiness_IsUsed()
    {
        // Arrange
        FuelParams p = FuelParams.ResolveFuelParams(x => x.Patchiness = 0.3);

        // Act
        FuelState st = Accumulate(Dsf, Hist((0, Pb)), p);

        // Assert
        Close(st.S, 14.5 * 0.7, 6);
    }

    /// <summary>
    /// What:  loads and hazards of 550 random fire histories.
    /// Why:   a load outside its range breaks the fire equations.
    /// ELI18: Fuel is never below zero and never above the maximum.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_RandomHistories_StaysWithinBounds()
    {
        // Arrange
        uint seed = 7;
        double Rnd() => (seed = unchecked(seed * 1664525u + 1013904223u)) / 4294967296.0;
        FuelParams p = FuelParams.ResolveFuelParams(x => x.PostFireWeightUnknownSeverity = 0);

        foreach (int id in new[] { 13, 17, 25, 30, 31, 32, 33, 38, 39, 41, 46 })
        {
            ResolvedFuelClass cls = Catalogue.ResolveClass(id);
            for (int trial = 0; trial < 50; trial++)
            {
                var records = new (double, int)[(int)Math.Floor(Rnd() * 6)];
                for (int q = 0; q < records.Length; q++)
                {
                    double years = Rnd() * 40;
                    records[q] = (years, Rnd() < 0.5 ? W : Pb);
                }

                // Act
                FuelState st = Accumulate(cls, Hist([.. records.OrderByDescending(r => r.Item1)]), p);

                // Assert
                foreach (var (x, full) in new[] { (st.S, cls.Surface.Load), (st.Ns, cls.NearSurface.Load), (st.El, cls.Elevated.Load), (st.B, cls.Bark.Load), (st.O, cls.Canopy.Load) })
                {
                    AtLeast(x, 0);
                    AtMost(x, full + 1e-9);
                }
                foreach (double v in new[] { st.FhsS, st.FhsNs, st.FhsEl, st.BarkHazard }) Assert.IsTrue(v >= 0 && v <= 4, $"class {id}: {v}");
            }
        }
    }

    /// <summary>
    /// What:  surface fuel every half year after a wildfire.
    /// Why:   fuel must never fall with time.
    /// ELI18: The fuel only grows as the years pass.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_TimeSinceAWildfire_NeverReducesTheFuel()
    {
        // Arrange
        double previous = -1;

        for (double t = 0; t <= 40; t += 0.5)
        {
            // Act
            FuelState st = Accumulate(Dsf, Hist((t, W)));

            // Assert
            AtLeast(st.S, previous);
            previous = st.S;
        }
    }
}
