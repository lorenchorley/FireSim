// src/atmosphere/perf.test.ts carried over, with its budgets (twice the budget of the specification).
using System.Diagnostics;
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

[TestClass]
[DoNotParallelize]
public sealed class AirPerformanceTests
{
    public TestContext TestContext { get; set; } = null!;

    private static double TimeMs(Action act, int times)
    {
        var watch = Stopwatch.StartNew();
        for (int q = 0; q < times; q++) act();
        return watch.Elapsed.TotalMilliseconds / times;
    }

    private static (Atmosphere.Atmosphere Air, WeatherHour[] Hours, Core.Terrain Terrain, double InitMs) Build(double extent, QualityTier tier)
    {
        var (terrain, hiRes) = Katoomba(extent, 30);
        WeatherHour[] hours = [Hour(UtcMs(2025, 10, 15, 2), 10, 300), Hour(UtcMs(2025, 10, 15, 3), 10, 300)];
        WeatherSeries series = AirTestKit.Series(hours, 715);
        var watch = Stopwatch.StartNew();
        var a = new Atmosphere.Atmosphere(terrain, hiRes, FuelDouble(terrain.Grid), Features(terrain), tier, extent, series, new Rng(3));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        double init = watch.Elapsed.TotalMilliseconds;
        a.SetSurfaceHeating(Solar.Insolation(terrain, hours[0].Time), hours[0], 60, Night(0));
        return (a, hours, terrain, init);
    }

    /// <summary>
    /// What:  time to build the 3-D air over Katoomba with its first pair of wind fields.
    /// Why:   the start of a run would become slow without a failing test.
    /// ELI18: The air model must be ready in less than three seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(6000.0, QualityTier.Standard)]
    [DataRow(9000.0, QualityTier.Standard)]
    [DataRow(9000.0, QualityTier.High)]
    public void Construct_Katoomba_TakesLessThanThreeSeconds(double extent, QualityTier tier)
    {
        // Arrange
        double budgetMs = 3000;

        // Act
        double init = Build(extent, tier).InitMs;

        // Assert
        TestContext.WriteLine($"{extent / 1000} km {tier}: build {init:F0} ms");
        Assert.IsLessThan(budgetMs, init);
    }

    /// <summary>
    /// What:  time of one step of the standard tier over Katoomba.
    /// Why:   a phone could no longer keep up with the simulation.
    /// ELI18: One step of the air must take less than 38 thousandths of a second.
    /// </summary>
    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(6000.0)]
    [DataRow(9000.0)]
    public void Step_KatoombaStandardTier_TakesLessThanTwiceTheBudget(double extent)
    {
        // Arrange
        var a = Build(extent, QualityTier.Standard).Air;
        for (int q = 0; q < 20; q++) a.Step(10); // warm-up (JIT) and spin-up

        // Act
        double ms = TimeMs(() => a.Step(10), 40);

        // Assert
        TestContext.WriteLine($"{extent / 1000} km standard {a.Grid.Nx}x{a.Grid.Ny}x{a.Grid.Nz}: step {ms:F1} ms");
        Assert.IsLessThan(2 * 19, ms);
    }

    /// <summary>
    /// What:  time of one new wind field of the fast tier, started from the last one.
    /// Why:   each hour of weather would stop the run for a long moment.
    /// ELI18: A new hour of wind must be ready in less than 0.3 seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("Performance")]
    public void SetAmbient_KatoombaFastTierNewHour_TakesLessThan300Milliseconds()
    {
        // Arrange
        var (terrain, hiRes) = Katoomba(9000, 30);
        WeatherHour[] hours = [.. Enumerable.Range(0, 3).Select(q => Hour(UtcMs(2025, 10, 15, 2 + q), 10, 300 + 5 * q))];
        var a = new DiagnosticWind(terrain, hiRes, FuelDouble(terrain.Grid), Features(terrain), QualityTier.Fast, 9000, AirTestKit.Series(hours, 715), new Rng(3));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);

        // Act
        double ms = TimeMs(() => a.SetAmbient(hours[1], hours[2]), 1);

        // Assert
        TestContext.WriteLine($"9 km fast: new stamp {ms:F0} ms");
        Assert.IsLessThan(2 * 150, ms);
    }
}
