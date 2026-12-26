// src/atmosphere/integration.test.ts carried over: both tiers over the Katoomba elevation model with the real terrain features.
using System.Collections.Concurrent;
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

[TestClass]
public sealed class AirIntegrationTests
{
    private sealed record Result(Winds Winds, AtmosDiagnostics Diagnostics, float[] AirT, float[] AirRho);

    private static readonly ConcurrentDictionary<QualityTier, Lazy<Result>> Runs = new();

    private static Result Of(QualityTier tier) => Runs.GetOrAdd(tier, t => new Lazy<Result>(() => Run(t))).Value;

    private static Result Run(QualityTier tier)
    {
        var (terrain, hiRes) = Katoomba(6000, 30);
        TerrainFeatures features = Fire.TerrainFeaturesExt.ComputeTerrainFeatures(terrain, Analysis.TerrainDerived(terrain), hiRes);
        double t0 = UtcMs(2025, 10, 15, 3); // 14:00 local
        WeatherHour[] hours = [Hour(t0, 6, 280, 28), Hour(t0 + 3600e3, 6, 280, 28)];
        WeatherSeries series = AirTestKit.Series(hours, 715);
        FuelMap fuel = FuelDouble(terrain.Grid);
        AtmosBase a = tier == QualityTier.Fast
            ? new DiagnosticWind(terrain, hiRes, fuel, features, tier, 6000, series, new Rng(2))
            : new Atmosphere.Atmosphere(terrain, hiRes, fuel, features, tier, 6000, series, new Rng(2));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0);
        a.SetSurfaceHeating(Solar.Insolation(terrain, t0), hours[0], 80, Night(0));
        if (tier == QualityTier.Standard) RunFor(a, 600);
        Winds winds = FireWinds(a, terrain, Context(terrain));
        AtmosDiagnostics d = a.Diagnostics();
        int n = terrain.Grid.Nx * terrain.Grid.Ny;
        float[] airT = new float[n], airRho = new float[n];
        a.AirAt(terrain.Grid, airT, airRho);
        return new Result(winds, d, airT, airRho);
    }

    /// <summary>
    /// What:  the fire winds over Katoomba are finite in every cell, and the ridge wind is finite somewhere.
    /// Why:   one value that is not a number would stop or bend the fire with no message.
    /// ELI18: In a real landscape the wind for the fire is always a number.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void SurfaceWindForFire_KatoombaAfternoon_IsFinite(QualityTier tier)
    {
        // Arrange
        Result r = Of(tier);

        // Act
        Winds w = r.Winds;

        // Assert
        Assert.IsTrue(w.U.All(float.IsFinite) && w.V.All(float.IsFinite) && w.BgU.All(float.IsFinite));
        Assert.IsTrue(w.Ridge.Any(float.IsFinite));
    }

    /// <summary>
    /// What:  the diagnostics give a ridge wind above 1 m/s and a finite Froude number.
    /// Why:   the explanations would speak of a ridge wind that is not there.
    /// ELI18: The model reports the wind on the hill tops.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Diagnostics_KatoombaAfternoon_GiveTheRidgeWind(QualityTier tier)
    {
        // Arrange
        Result r = Of(tier);

        // Act
        AtmosDiagnostics d = r.Diagnostics;

        // Assert
        Assert.IsGreaterThan(1, d.URidgeMedian);
        Assert.IsTrue(double.IsFinite(d.FrH));
    }

    /// <summary>
    /// What:  there is a slope flow in the afternoon, never above 3 m/s.
    /// Why:   sunny slopes would lose their upslope wind, or get a storm.
    /// ELI18: Warm slopes make a small wind that goes up.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Diagnostics_KatoombaAfternoon_HaveASlopeFlowUpToThree(QualityTier tier)
    {
        // Arrange
        Result r = Of(tier);

        // Act
        float largest = r.Diagnostics.SlopeFlow!.Max();

        // Assert
        Assert.IsGreaterThan(0f, largest);
        Assert.IsLessThanOrEqualTo(3f, largest);
    }

    /// <summary>
    /// What:  the air temperature at the ground stays between 10 and 45 degrees.
    /// Why:   the fuel would dry or wet from a temperature that cannot be.
    /// ELI18: The air near the ground has a normal summer temperature.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void AirAt_KatoombaAfternoon_IsAPlausibleTemperature(QualityTier tier)
    {
        // Arrange
        Result r = Of(tier);

        // Act
        float[] sampled = [.. r.AirT.Where((_, k) => k % 97 == 0)];

        // Assert
        Assert.IsTrue(sampled.All(t => t > 10 && t < 45));
    }

    /// <summary>
    /// What:  fire winds, diagnostics, slope flow and air over Katoomba have the TypeScript bits.
    /// Why:   the plausible ranges above would accept a wrong port.
    /// ELI18: The new program and the old program give the same answers for the real landscape.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Fast, "integration.fast")]
    [DataRow(QualityTier.Standard, "integration.standard")]
    public void SurfaceWindForFire_KatoombaAfternoon_SameBitsAsTypeScript(QualityTier tier, string label)
    {
        // Arrange
        Dictionary<string, string> expected = CarriedGolden.Values;

        // Act
        Result r = Of(tier);
        Winds w = r.Winds;
        AtmosDiagnostics d = r.Diagnostics;

        // Assert
        Assert.AreEqual(expected[$"{label}.wind"], string.Join('.', new[] { w.U, w.V, w.BgU, w.BgV, w.IndU, w.IndV, w.Ridge }.Select(CarriedGolden.Hash)), "wind");
        Assert.AreEqual(expected[$"{label}.diagnostics"], CarriedGolden.Hash([d.URidgeMedian, d.FrH, d.NSquared]), "diagnostics");
        Assert.AreEqual(expected[$"{label}.slopeFlow"], CarriedGolden.Hash(d.SlopeFlow!), "slope flow");
        Assert.AreEqual(expected[$"{label}.air"], $"{CarriedGolden.Hash(r.AirT)}.{CarriedGolden.Hash(r.AirRho)}", "air");
    }
}
