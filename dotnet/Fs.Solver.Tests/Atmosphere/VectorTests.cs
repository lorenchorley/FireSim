// src/atmosphere/vectors.test.ts carried over: the test vectors of the air (spec, sections 8.1 to 8.10).
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

[TestClass]
public class VectorTests
{
    /// <summary>Half a unit of the last printed digit, or 0.1 %, whichever is larger.</summary>
    static void Near(double actual, double expected, double lastDigit)
        => Assert.AreEqual(expected, actual, Math.Max(lastDigit / 2, Math.Abs(expected) * 1e-3) + 1e-12);

    /// What:  the stretch ratio of the air levels.
    /// Why:   every level would sit at another height.
    /// ELI18: The test asks how fast the boxes grow upward. It must match the known number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(24, 25.0, 1.1211, 1e-4)]
    [DataRow(20, 30.0, 1.148, 1e-3)]
    public void StretchRatio_KnownColumns_GivesTheVector(int levels, double dz1, double expected, double digit)
    {
        // Arrange
        double top = 3000;

        // Act
        double r = AtmosGrid.StretchRatio(levels, dz1, top);

        // Assert
        Near(r, expected, digit);
    }

    /// What:  the width of an air cell for a domain size and a quality tier.
    /// Why:   the air grid would be too coarse or too slow.
    /// ELI18: The test asks how wide one air box is. It must match the known number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(9000, QualityTier.Standard, 200.0, 5e-7)]
    [DataRow(9000, QualityTier.High, 150.0, 5e-7)]
    [DataRow(3000, QualityTier.Standard, 100.0, 0.0)]
    [DataRow(12000, QualityTier.Standard, 266.67, 0.05)]
    [DataRow(12000, QualityTier.High, 200.0, 5e-7)]
    public void AtmosCellSize_Domain_GivesTheClampedSize(double extent, QualityTier tier, double expected, double tolerance)
    {
        // Arrange
        double domain = extent;

        // Act
        double size = AtmosGrid.AtmosCellSize(domain, tier);

        // Assert
        Assert.AreEqual(expected, size, tolerance);
    }

    /// What:  the drag coefficient of a forest and of grass.
    /// Why:   the wind near the ground would be too strong or too weak.
    /// ELI18: The test asks how much trees slow the wind. It must match the known number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(20.0, 0.03, 1e-3)]
    [DataRow(0.0, 0.003, 1e-4)]
    public void CanopyDrag_Height_GivesTheVector(double height, double expected, double digit)
    {
        // Arrange
        double z1 = 15;

        // Act
        double cd = AtmosGrid.CanopyDrag(height, z1).Cd;

        // Assert
        Near(cd, expected, digit);
    }

    /// What:  the roughness length of ground without trees.
    /// Why:   open ground would act like forest.
    /// ELI18: The test asks how rough grass is. It must be 0.01 m.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void CanopyDrag_NoCanopy_TakesTheGrassRoughness()
    {
        // Arrange
        double height = 0;

        // Act
        double z0 = AtmosGrid.CanopyDrag(height, 15).Z0;

        // Assert
        Assert.AreEqual(0.01, z0);
    }

    /// What:  the open-ground wind ratio at 50 m.
    /// Why:   the fire would feel a wrong wind where no table exists.
    /// ELI18: The test compares the wind at 10 m and at 50 m. It must match the known ratio.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void LogLawKappa_FiftyMetres_GivesTheVector()
    {
        // Arrange
        double z = 50;

        // Act
        double kappa = Profile.LogLawKappa(z);

        // Assert
        Near(kappa, 0.7831, 1e-4);
    }

    /// What:  the net radiation of a sunlit surface.
    /// Why:   the ground would heat the air too much or too little.
    /// ELI18: The test computes the energy that the ground keeps.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void NetRadiation_SunlitSurface_GivesTheVector()
    {
        // Arrange
        double sw = 564;

        // Act
        double q = Surface.NetRadiation(sw, 0.1, 300, 0);

        // Assert
        Near(q, 388.8, 0.1);
    }

    /// What:  the heat that the ground gives to the air, by day and by night.
    /// Why:   the slope winds would have the wrong strength or direction.
    /// ELI18: The test computes the heat from the ground. It must match the known numbers.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(564.0, 300.0, 0.0, 20.0, 165.2, 0.1)]
    [DataRow(564.0, 300.0, 0.0, 150.0, 264.4, 0.1)]
    [DataRow(0.0, 288.0, 0.0, 20.0, -33.04, 0.01)]
    [DataRow(0.0, 288.0, 1.0, 20.0, -10.27, 0.01)]
    public void SensibleHeatFlux_Surface_GivesTheVector(double sw, double t, double cloud, double kbdi, double expected, double digit)
    {
        // Arrange
        double albedo = 0.1;

        // Act
        double q = Surface.SensibleHeatFlux(sw, albedo, t, cloud, kbdi);

        // Assert
        Near(q, expected, digit);
    }

    /// What:  the speed of the flow up a heated slope.
    /// Why:   the fire would miss the afternoon wind up the slopes.
    /// ELI18: The test computes the wind up a warm hill.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(300.0, 300.0, 1.84)]
    [DataRow(150.0, 200.0, 1.28)]
    public void AnabaticSpeed_HeatedSlope_GivesTheVector(double qh, double rise, double expected)
    {
        // Arrange
        double rho = 1.2, t = 293;

        // Act
        double v = Surface.AnabaticSpeed(qh, rise, rho, t);

        // Assert
        Near(v, expected, 0.01);
    }

    /// What:  the speed of the flow down a cooled slope.
    /// Why:   the fire would miss the night wind down the slopes.
    /// ELI18: The test computes the wind down a cold hill.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(-30.0, 300.0, 1000.0, 0.3, 2.3)]
    [DataRow(-20.0, 150.0, 500.0, 0.2, 1.39)]
    public void KatabaticSpeed_CooledSlope_GivesTheVector(double qh, double drop, double length, double sin, double expected)
    {
        // Arrange
        double rho = 1.2, t = 293;

        // Act
        double v = Surface.KatabaticSpeed(qh, drop, length, sin, rho, t);

        // Assert
        Near(v, expected, 0.01);
    }

    /// What:  the slope flows for the wrong sign of the heat.
    /// Why:   a cold hill would push wind upward.
    /// ELI18: The test cools a slope that goes up and heats a slope that goes down. No wind must blow.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SlopeSpeeds_WrongSignOfHeat_AreZero()
    {
        // Arrange
        double rho = 1.2, t = 293;

        // Act
        var v = (Surface.AnabaticSpeed(-10, 300, rho, t), Surface.KatabaticSpeed(10, 300, 1000, 0.3, rho, t));

        // Assert
        Assert.AreEqual((0.0, 0.0), v);
    }

    /// What:  the share of the fire heat that stays in the first air layer.
    /// Why:   the plume would start too low or too high.
    /// ELI18: The test computes how much fire heat stays low.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(20.0, 0.33)]
    [DataRow(60.0, 0.632)]
    public void ExpLayerFraction_FirstLayer_GivesTheVector(double dz1, double expected)
    {
        // Arrange
        double alpha = Math.Max(50, dz1);

        // Act
        double share = Surface.ExpLayerFraction(0, dz1, alpha);

        // Assert
        Near(share, expected, 1e-3);
    }

    /// What:  the share of the fire heat below and far above the canopy.
    /// Why:   heat would be lost or counted twice.
    /// ELI18: The test checks that no heat stays under the trees and all heat is above them.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(20.0, 0.0)]
    [DataRow(1e6, 1.0)]
    public void CrownLayerFraction_Layer_DepositsOnlyAboveTheCanopy(double top, double expected)
    {
        // Arrange
        double canopy = 25;

        // Act
        double share = Surface.CrownLayerFraction(0, top, canopy);

        // Assert
        Assert.AreEqual(expected, share, 5e-13);
    }

    /// What:  the inverse of the Exner function.
    /// Why:   every potential temperature would be shifted.
    /// ELI18: The test converts a pressure. It must match the known number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(900.0, 1.03)]
    [DataRow(800.0, 1.07)]
    public void Exner_Pressure_GivesTheVector(double pressure, double expected)
    {
        // Arrange
        double p = pressure;

        // Act
        double inverse = 1 / Physics.Exner(p);

        // Assert
        Near(inverse, expected, 0.01);
    }

    /// What:  the C-Haines index of three soundings.
    /// Why:   the danger of a plume fire would be reported wrong.
    /// ELI18: The test computes a danger number of the high air.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(20.0, 6.0, -5.0, 11.17, 0.01)]
    [DataRow(28.0, 12.0, -10.0, 13.0, 0.1)]
    [DataRow(15.0, 5.0, 10.0, 3.67, 0.01)]
    public void CHaines_Sounding_GivesTheVector(double t850, double t700, double td850, double expected, double digit)
    {
        // Arrange
        double temperature = t850;

        // Act
        double ch = Plume.CHaines(temperature, t700, td850).Ch;

        // Assert
        Near(ch, expected, digit);
    }

    /// What:  the two parts of the C-Haines index of the hot north-west preset.
    /// Why:   the stability and dryness parts could be swapped.
    /// ELI18: The test computes both parts of the danger number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void CHaines_HotNorthWestPreset_GivesBothParts()
    {
        // Arrange
        double t850 = 29.1, t700 = 15.1, td850 = -6;

        // Act
        var r = Plume.CHaines(t850, t700, td850);

        // Assert
        Near(r.Ca, 5.0, 0.1);
        Near(r.Cb, 7.0, 0.1);
        Near(r.Ch, 12.0, 0.1);
    }

    /// What:  the Briggs plume rise of a 1 GW fire in a stable wind.
    /// Why:   the smoke would rise to the wrong height.
    /// ELI18: The test computes how high the hot air goes.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BriggsRise_OneGigawatt_GivesTheVector()
    {
        // Arrange
        double power = 1e9;

        // Act
        var b = Plume.BriggsRise(power, 5, 1e-4, 1.2, 293);

        // Assert
        Near(b.F, 8837, 1);
        Near(b.Windy, 677, 1);
        Near(b.Calm, 1533, 1);
        Near(b.Rise, 677, 1);
    }

    /// What:  the Briggs plume rise of a 10 GW fire.
    /// Why:   a large fire would rise like a small one.
    /// ELI18: The test computes the height for a larger fire.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BriggsRise_TenGigawatt_GivesTheVector()
    {
        // Arrange
        double power = 1e10;

        // Act
        double rise = Plume.BriggsRise(power, 5, 1e-4, 1.2, 293).Rise;

        // Assert
        Near(rise, 1459, 1);
    }

    /// What:  the Briggs rise in an unstable layer.
    /// Why:   a hot afternoon would give an infinite plume.
    /// ELI18: The test uses unstable air. The height must still be a number.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BriggsRise_SuperadiabaticLayer_IsFinite()
    {
        // Arrange
        double n2 = -5e-4;

        // Act
        double rise = Plume.BriggsRise(1e9, 5, n2, 1.2, 293).Rise;

        // Assert
        Assert.IsTrue(double.IsFinite(rise));
    }

    /// What:  the convective number of a fire line.
    /// Why:   the change from wind-driven to plume-driven fire would be missed.
    /// ELI18: The test compares the force of the fire and the force of the wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(20e6, 5.0, 0.5, 1.1, 300.0, 13.0, 0.1)]
    [DataRow(10e6, 5.0, 0.0, 1.15, 305.0, 4.45, 0.01)]
    [DataRow(10e6, 3.0, 0.0, 1.15, 305.0, 20.6, 0.1)]
    [DataRow(1e6, 3.0, 0.0, 1.1, 303.0, 2.17, 0.01)]
    public void ByramNc_FireLine_GivesTheVector(double intensity, double wind, double ros, double rho, double t, double expected, double digit)
    {
        // Arrange
        double i = intensity;

        // Act
        double nc = Plume.ByramNc(i, wind, ros, rho, t);

        // Assert
        Near(nc, expected, digit);
    }

    /// What:  the convective number when the wind is slower than the fire.
    /// Why:   a division by a value near zero would give a huge number.
    /// ELI18: The test uses almost no wind. The number must stop at 100.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ByramNc_WindNotAboveSpread_IsCapped()
    {
        // Arrange
        double wind = 0.2;

        // Act
        double nc = Plume.ByramNc(10e6, wind, 0.5, 1.1, 300);

        // Assert
        Assert.AreEqual(100, nc);
    }

    /// What:  the convective number with a wind against the fire.
    /// Why:   a backing fire would give a negative number.
    /// ELI18: The test turns the wind around. The number must stay positive.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ByramNc_OpposingWind_IsPositive()
    {
        // Arrange
        double wind = -3;

        // Act
        double nc = Plume.ByramNc(1e5, wind, 0.5, 1.1, 300);

        // Assert
        Assert.IsGreaterThan(0, nc);
    }

    /// What:  the convective number at 2000 m and at sea level.
    /// Why:   mountain fires would be rated like coastal fires.
    /// ELI18: The test uses thinner air. The number must be 27.4 % higher.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ByramNc_ThinAir_GrowsWithThePressureRatio()
    {
        // Arrange
        double sea = Plume.ByramNc(5e6, 6, 0.5, Physics.AirDensity(15, 1013.25), 288.15);

        // Act
        double high = Plume.ByramNc(5e6, 6, 0.5, Physics.AirDensity(2, 794.95), 275.15);

        // Assert
        Near(high / sea - 1, 0.274, 0.002);
    }

    /// What:  the wind midway between 350 and 10 degrees.
    /// Why:   the mean direction would point south instead of north.
    /// ELI18: The test mixes two north winds. The result must be a north wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void InterpolateHour_DirectionsAcrossNorth_TakesTheVectorMean()
    {
        // Arrange
        var a = new WeatherHour { Time = 0, Temperature = 20, RelativeHumidity = 40, WindSpeed10 = 5, WindDir10 = 350 };
        var b = new WeatherHour { Time = 3600e3, Temperature = 22, RelativeHumidity = 30, WindSpeed10 = 5, WindDir10 = 10 };

        // Act
        WeatherHour m = WeatherInterp.InterpolateHour(a, b, 0.5);

        // Assert
        Near(m.WindSpeed10, 4.92, 0.01);
        Assert.IsLessThan(1e-6, Math.Min(m.WindDir10, 360 - m.WindDir10));
        Near(m.Temperature, 21, 1e-3);
    }

    /// What:  the fire power that lets a moist plume grow by itself.
    /// Why:   the warning of a pyrocumulus would be lost.
    /// ELI18: The test uses moist high air. A positive power threshold must exist.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void PyroFirepowerThreshold_MoistSounding_IsFiniteAndPositive()
    {
        // Arrange
        PressureLevelData Level(double hPa, double height, double t, double rh, double speed)
            => new() { HPa = hPa, Height = height, Temperature = t, RelativeHumidity = rh, WindSpeed = speed, WindDir = 300 };
        var w = new WeatherHour
        {
            Time = new DateTimeOffset(2025, 1, 5, 4, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), Temperature = 30, RelativeHumidity = 55,
            WindSpeed10 = 5, WindDir10 = 300,
            PressureLevels = [Level(850, 1500, 19, 70, 8), Level(700, 3100, 7, 60, 12), Level(500, 5850, -10, 50, 18)],
        };
        var s = new WeatherSeries
        {
            Kind = WeatherSourceKind.Fixture, Source = "t", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney",
            Hours = [w], SourceElevation = 300, UpperAirSource = UpperAirSource.Model,
        };
        BackgroundProfile p = Profile.BuildProfile(w, s, 300, 300);
        PlumeResult pl = Plume.PlumeColumn(p, 2e10, 5e5, 300, 1.1, 303);

        // Act
        var r = Plume.PyroFirepowerThreshold(p, pl, 300);

        // Assert
        Assert.IsTrue(double.IsFinite(pl.LclASL));
        Assert.IsNotNull(r);
        Assert.IsTrue(r.Value.ZfcAGL >= pl.LclASL - 300 - 1e-6 && r.Value.Pft > 0 && double.IsFinite(r.Value.Pft));
    }
}
