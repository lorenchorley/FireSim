// The vectors of src/fire/models/vestaMk2.test.ts.
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.A5;

[TestClass]
public sealed class VestaMk2Tests
{
    static Mk2Out Run(double u10, double m, double fa, double fl, double hu, double wrf, bool normalised = false)
    {
        Mk2Out o = VestaMk2.CreateMk2Out();
        VestaMk2.VestaMk2Core(u10, m, fa, fl, hu, wrf, normalised, o);
        return o;
    }

    /// <summary>What:  all terms of Vesta Mk2 at the three spec examples with a wind reduction of 3.
    /// Why:   Mk2 is the forest model of the fire: most cells use it.
    /// ELI18: For three weather inputs we know every part of the answer.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(30d, 6d, 10d, 15d, 1.5, "0.868", "487.4", "1680.9", "2611.7", "1.000", "0.466", "2114.2", 2d)]
    [DataRow(10d, 8d, 8d, 15d, 1.0, "0.657", "119.8", "420.5", "534.4", "0.981", "0.000", "414.9", 2d)]
    [DataRow(40d, 5d, 10d, 15d, 1.5, "0.943", "699.8", "2317.2", "3999.7", "1.000", "0.992", "3986.6", 3d)]
    public void VestaMk2Core_SpecExamples_SpecTerms(double u10, double m, double df, double fl, double hu, string fme, string r1, string r2, string r3, string p2, string p3, string ros, double phase)
    {
        // Arrange
        double fa = Availability.FuelAvailabilityMk2(df);

        // Act
        Mk2Out o = Run(u10, m, fa, fl, hu, 3);

        // Assert
        Vector.Check(o.Fme, fme);
        Vector.Check(o.R1, r1, 1);
        Vector.Check(o.R2, r2, 1);
        Vector.Check(o.R3, r3, 1);
        Vector.Check(o.P2, p2);
        Vector.Check(o.P3, p3);
        Vector.Check(o.Rw, ros, 1);
        Assert.AreEqual(phase, o.Phase);
    }

    /// <summary>What:  the coded and the normalised phase mixing at a wind reduction of 5.
    /// Why:   the switch between the two forms would have no effect or the wrong effect.
    /// ELI18: There are two ways to mix the phases. They give different speeds.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_Mixing_CodedAndNormalisedDiffer()
    {
        // Arrange
        double fa = Availability.FuelAvailabilityMk2(10);

        // Act
        Mk2Out coded = Run(30, 6, fa, 5, 1.0, 5);
        Mk2Out normalised = Run(30, 6, fa, 5, 1.0, 5, true);

        // Assert
        Vector.Check(coded.Rw, "1478", 1);
        Vector.Check(normalised.Rw, "1262", 1);
        Vector.Check(coded.P2, "0.822");
    }

    /// <summary>What:  the crown phase does not start when the phase-2 rate is under 300 m/h.
    /// Why:   without the gate a weak fire in strong wind jumps to about 9669 m/h.
    /// ELI18: A small fire does not reach the tree tops, even with strong wind.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_SlowPhaseTwo_CrownPhaseOff()
    {
        // Arrange
        double fa = Availability.FuelAvailabilityMk2(10);

        // Act
        Mk2Out o = Run(80, 4, fa, 1, 0.2, 5);

        // Assert
        Vector.Check(o.R2, "296.8", 1);
        Assert.AreEqual(0, o.P3);
        Vector.Check(o.Rw, "296.8", 1);
    }

    /// <summary>What:  the rate at low wind, with the no-wind rate R0 = 30 FME as a floor.
    /// Why:   a fire in calm air would stop or go too fast.
    /// ELI18: With no wind, the fire still moves slowly.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(0d, "20.7")]
    [DataRow(1d, "46.8")]
    [DataRow(3.6, "156.7")]
    [DataRow(5d, "218.6")]
    [DataRow(10d, "415.0")]
    public void VestaMk2Core_LowWind_SpecRate(double u10, string ros)
    {
        // Arrange
        double fa = Availability.FuelAvailabilityMk2(10);

        // Act
        Mk2Out o = Run(u10, 8, fa, 16.4, 1.058, 3.5);

        // Assert
        Vector.Check(o.Rw, ros);
        Assert.AreEqual(30 * o.Fme, o.R0, 1e-10);
    }

    /// <summary>What:  the understorey height, the moisture function and the data range of Mk2.
    /// Why:   all three feed every forest cell.
    /// ELI18: Small helper numbers of the forest model.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void Mk2Helpers_SpecInputs_SpecValues()
    {
        // Arrange
        double[] moistures = [4, 6, 8, 10, 12, 15, 20];
        string[] printed = ["1.00", "0.87", "0.69", "0.51", "0.37", "0.23", "0.17"];

        // Act
        double[] phi = [.. moistures.Select(VestaMk2.Mk2PhiM)];

        // Assert
        for (int i = 0; i < phi.Length; i++) Vector.Check(phi[i], printed[i]);
        Assert.AreEqual(0, VestaMk2.Mk2PhiM(25));
        Vector.Check(VestaMk2.UnderstoreyHeight(3.3, 2.0), "1.058");
        Assert.AreEqual(0.05, VestaMk2.UnderstoreyHeight(0, 0));
        Assert.IsTrue(VestaMk2.Mk2InRange(30, 6, 3));
        Assert.IsFalse(VestaMk2.Mk2InRange(4, 6, 3));
        Assert.IsFalse(VestaMk2.Mk2InRange(30, 21, 3));
        Assert.IsFalse(VestaMk2.Mk2InRange(30, 6, 2.5));
    }

    /// <summary>What:  the rate rises with wind and falls with moisture.
    /// Why:   a dip in the curve would make a fire slow down when the wind rises.
    /// ELI18: More wind, faster fire. More water, slower fire.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_WindAndMoistureSweep_Monotone()
    {
        // Arrange
        var bad = new List<string>();

        // Act
        double previous = 0;
        for (double u = 0; u <= 100; u += 1)
        {
            double r = Run(u, 7, 0.95, 15, 1.2, 3.5).Rw;
            if (r < previous - 1e-9) bad.Add($"wind {u}");
            previous = r;
        }
        previous = double.PositiveInfinity;
        for (double m = 3; m <= 25; m += 0.5)
        {
            double r = Run(30, m, 0.95, 15, 1.2, 3.5).Rw;
            if (r > previous + 1e-9) bad.Add($"moisture {m}");
            previous = r;
        }

        // Assert
        Assert.IsEmpty(bad);
    }

    /// <summary>What:  the wet forest example of the spec: C1 0.430, FME 0.239 and 330 m/h.
    /// Why:   a wet gully would burn like a dry ridge.
    /// ELI18: A wet forest burns slowly.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_WetForestExample_SpecValues()
    {
        // Arrange
        double fa = Availability.FuelAvailabilityWet(10, 100, 5);

        // Act
        Mk2Out o = Run(30, 8, fa, 18, 1.5, 5);

        // Assert
        Vector.Check(Availability.WetForestC1(100, 5), "0.430");
        Vector.Check(o.Fme, "0.239");
        Vector.Check(o.Rw, "330.0", 1);
    }

    /// <summary>What:  the head rate is never under R0 = 30 FME over a sweep of wind and moisture.
    /// Why:   a fire could stop in calm air on some inputs only.
    /// ELI18: The fire always moves at least a little.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_Sweep_HeadNeverUnderNoWindRate()
    {
        // Arrange
        var bad = new List<string>();

        // Act
        for (double u = 0; u <= 80; u += 0.5)
        {
            for (double m = 3; m <= 26; m += 1.5)
            {
                Mk2Out o = Run(u, m, 0.9, 12, 1, 3.5);
                if (Math.Abs(o.R0 - 30 * o.Fme) > 1e-10 || o.Rw < o.R0) bad.Add($"{u} {m}");
            }
        }

        // Assert
        Assert.IsEmpty(bad);
    }

    /// <summary>What:  the phase-1 rate is continuous between u = 2 and u = 3 and equals the coded form outside.
    /// Why:   the speed would jump when the wind rises a little.
    /// ELI18: No sudden jump in the fire speed.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void VestaMk2Core_SlopeTermRamp_ContinuousAndEqualOutside()
    {
        // Arrange
        const double Fme = 0.7;
        static double Coded(double u) => 1000 * (u > 2 ? 0.03 + 0.05024 * Math.Pow(u - 1, 0.92628) * Math.Pow(1.2, 0.79928) : 0.03) * Fme;
        double previous = Run(6, 4, Fme, 12, 1, 3).R1;
        var jumps = new List<double>();

        // Act
        for (double u = 2.01; u <= 3; u += 0.01)
        {
            double r = Run(u * 3, 4, Fme, 12, 1, 3).R1;
            if (Math.Abs(r - previous) >= 5) jumps.Add(u);
            previous = r;
        }

        // Assert
        Assert.IsEmpty(jumps);
        foreach (double u in new[] { 0.5, 1.5, 2, 3, 3.5, 6, 20 }) Assert.AreEqual(Coded(u), Run(u * 3, 4, Fme, 12, 1, 3).R1, 1e-6, $"u {u}");
    }
}
