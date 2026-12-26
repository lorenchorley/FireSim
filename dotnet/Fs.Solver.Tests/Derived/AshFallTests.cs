// H13: falling ash alone, with a wind and a fire made by hand.
using Fs.Solver.Core;
using Fs.Solver.Derived;

namespace Fs.Solver.Tests.Derived;

[TestClass]
public sealed class AshFallTests
{
    const int N = 200;
    const double Cell = 30;
    static readonly GridSpec Map = Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, N * Cell, Cell);

    /// <summary>Ten cells burn at 200 kW/m² in the middle of a flat map for 10 minutes; then the ash falls for <paramref name="fallS"/>.</summary>
    static AshFall Fire(double windU, double fallS, double heat = 200, double step = 10)
    {
        var ash = new AshFall(Map, new float[N * N], 11);
        var burning = new float[N * N];
        var cold = new float[N * N];
        var intensity = new float[N * N];
        var hot = new HotCells();
        for (int i = 0; i < 10; i++)
        {
            burning[(N / 2 + i) * N + N / 2] = (float)heat;
            intensity[(N / 2 + i) * N + N / 2] = 10000;
        }
        for (double t = 0; t < 600 + fallS; t += step)
        {
            ash.Step(step, new AshInput
            {
                Heat = t < 600 ? burning : cold, Hot = hot.Read(t < 600 ? burning : cold), Intensity = intensity, AirTempC = 30,
                Wind = (_, _, _, w) => { w[0] = (float)windU; w[1] = 0; w[2] = 0; },
            });
        }
        return ash;
    }

    /// <summary>Ash on the ground (kg) of the columns from <paramref name="from"/> to <paramref name="to"/>.</summary>
    static double Kg(AshFall ash, int from, int to)
    {
        double g = 0;
        for (int j = 0; j < N; j++)
            for (int i = from; i < to; i++) g += ash.Ground[j * N + i];
        return g * Cell * Cell / 1000;
    }

    /// <summary>
    /// What:  at the settling speed, the drag of Schiller and Naumann equals the weight of the flake, to 0.1 %.
    /// Why:   the speed sets where all the ash comes down; a rule that did not converge would move it without a sign.
    /// ELI18: A flake falls at a constant speed when the air pushes as much as the weight pulls.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    [DataRow(100e-6)]
    [DataRow(500e-6)]
    [DataRow(2000e-6)]
    public void SettlingSpeed_RoundFlake_BalancesTheWeight(double d)
    {
        // Arrange
        double weight = (AshParams.FlakeDensity - AshParams.AirDensity) * 9.81 * Math.PI / 6 * d * d * d;

        // Act
        double v = AshFall.SettlingSpeed(d);

        // Assert
        double re = AshParams.AirDensity * v * d / AshParams.AirViscosity;
        double drag = 3 * Math.PI * AshParams.AirViscosity * d * v * (1 + 0.15 * Math.Pow(re, 0.687));
        Assert.AreEqual(1, drag / weight, 0.001, $"{v} m/s");
    }

    /// <summary>
    /// What:  the ash sent up is 2 % of the fuel that this heat stands for.
    /// Why:   a unit fault here (hectares, kilojoules) would scale all the ash by ten or a thousand.
    /// ELI18: The heat tells how much fuel burnt. Two parts in a hundred of it become ash in the air.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Lofted_KnownHeat_IsTwoPercentOfTheFuel()
    {
        // Arrange
        double fuelKg = 10 * Cell * Cell * 200 * 600 / 18600;

        // Act
        AshFall ash = Fire(5, 0);

        // Assert
        Assert.AreEqual(0.02 * fuelKg, ash.Lofted, 1e-6 * fuelKg);
    }

    /// <summary>
    /// What:  ash on the ground, in the air and over the edge add up to the ash sent up, to one part in 10,000.
    /// Why:   a parcel lost or counted twice would show too little or too much ash and nothing else would tell.
    /// ELI18: No ash may appear or disappear. Count all of it, and the sum must be right.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    [DataRow(0.0, 0.0)]
    [DataRow(5.0, 300.0)]
    [DataRow(15.0, 3600.0)]
    public void Step_AshInTheAirAndOnTheGround_KeepsTheMass(double windU, double fallS)
    {
        // Arrange
        AshFall ash = Fire(windU, fallS);

        // Act
        double sum = Kg(ash, 0, N) + ash.Airborne() + ash.Left;

        // Assert
        Assert.AreEqual(1, sum / ash.Lofted, 1e-4);
    }

    /// <summary>
    /// What:  with a wind from the west, more than 95 % of the ash on the ground lies east of the west edge of the fire.
    /// Why:   ash on the wrong side of the fire would show a wind that is not there.
    /// ELI18: The wind blows to the east. The ash must come down in the east.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Step_WindFromTheWest_LaysTheAshInTheEast()
    {
        // Arrange
        AshFall ash = Fire(5, 3600);

        // Act
        double east = Kg(ash, N / 2, N) / Kg(ash, 0, N);

        // Assert
        Assert.IsTrue(east > 0.95, $"{east:P1} in the east");
    }

    /// <summary>
    /// What:  without heat there is no ash.
    /// Why:   a base value in the field would lay ash on a map without a fire.
    /// ELI18: No fire gives no ash.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Step_NoFire_LaysNoAsh()
    {
        // Arrange
        AshFall ash = Fire(5, 600, heat: 0);

        // Act
        bool clean = ash.Parcels == 0 && ash.Ground.All(g => g == 0);

        // Assert
        Assert.IsTrue(clean);
    }

    /// <summary>
    /// What:  after a restore, the ash falls again on the same cells with the same amounts, bit for bit.
    /// Why:   going back in time and running on would else show other ash than the first time.
    /// ELI18: Go back and run again. The ash must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Restore_ThenTheSameSteps_GivesTheSameAsh()
    {
        // Arrange
        AshFall ash = Fire(5, 0);
        AshFall.State at = ash.Checkpoint();
        float[] heat = [.. Enumerable.Repeat(1f, N * N)];
        var input = new AshInput { Heat = heat, Hot = new HotCells().Read(heat), Intensity = [.. Enumerable.Repeat(5000f, N * N)], AirTempC = 30, Wind = (_, _, _, w) => w[0] = 3 };
        for (int i = 0; i < 100; i++) ash.Step(7, input);
        float[] first = [.. ash.Ground];

        // Act
        ash.Restore(at);
        for (int i = 0; i < 100; i++) ash.Step(7, input);

        // Assert
        CollectionAssert.AreEqual(first, ash.Ground);
    }
}
