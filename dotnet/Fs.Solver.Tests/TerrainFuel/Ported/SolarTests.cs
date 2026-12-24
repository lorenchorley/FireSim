// src/terrain/solar.test.ts carried over.
using System.Globalization;
using Fs.Solver.Core;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class SolarTests
{
    const double SydneyLat = -33.8688, SydneyLon = 151.2093, Min = 60000;
    static double Deg => Units.Deg;
    static double Time(string iso) => DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
    static double WinterNoon => Time("2025-06-21T02:00:00Z");
    static double Angle(double a, double b) => Math.Abs(Units.AngleDiffDeg(a, b));
    static Terrain Build(GridSpec g, float[] z) => Analysis.BuildTerrain(g, z, "synthetic");
    static int At(GridSpec g, double x, double y) => Grid.CellAt(g, x, y);
    static SolarPosition Sydney(double t) => Solar.SolarPosition(t, SydneyLat, SydneyLon);
    static SunTimes SydneyTimes(string iso) => Solar.SunTimes(Time(iso), SydneyLat, SydneyLon);

    /// <summary>An independent reference: the Astronomical Almanac low-precision solar coordinates.</summary>
    static (double Elevation, double Azimuth) Almanac(double timeMs, double lat, double lon)
    {
        double n = timeMs / 86400000 + 2440587.5 - 2451545.0;
        double l = (280.46 + 0.9856474 * n) % 360, g = ((357.528 + 0.9856003 * n) % 360) * Deg;
        double lam = (l + 1.915 * Math.Sin(g) + 0.02 * Math.Sin(2 * g)) * Deg, eps = (23.439 - 0.0000004 * n) * Deg;
        double ra = Math.Atan2(Math.Cos(eps) * Math.Sin(lam), Math.Cos(lam)), decl = Math.Asin(Math.Sin(eps) * Math.Sin(lam));
        double gmst = (280.46061837 + 360.98564736629 * n) % 360, ha = (gmst + lon) * Deg - ra, phi = lat * Deg;
        double cz = Math.Sin(phi) * Math.Sin(decl) + Math.Cos(phi) * Math.Cos(decl) * Math.Cos(ha);
        double az = Math.Atan2(-Math.Sin(ha) * Math.Cos(decl), Math.Sin(decl) * Math.Cos(phi) - Math.Cos(decl) * Math.Cos(ha) * Math.Sin(phi)) * Units.Rad;
        return (90 - Math.Acos(cz) * Units.Rad, (az + 360) % 360);
    }

    /// <summary>
    /// What:  the sun in Sydney at the summer solstice, at noon and at solar noon.
    /// Why:   a wrong sun gives wrong fuel temperature and moisture.
    /// ELI18: In December the sun in Sydney is very high in the north.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_SydneySummerSolstice_IsHighInTheNorth()
    {
        // Arrange
        double t = Time("2025-12-21T01:00:00Z");

        // Act
        SolarPosition p = Sydney(t);
        SunTimes st = Solar.SunTimes(t, SydneyLat, SydneyLon);
        SolarPosition noon = Sydney(st.SolarNoon);

        // Assert
        Greater(p.Elevation, 74);
        Less(p.Elevation, 80);
        Greater(p.Azimuth, 0);
        Less(p.Azimuth, 90);
        Close(p.Declination, -23.44, 1);
        Close(noon.Elevation, 90 - (33.8688 - 23.437) + 0.003, 1);
        Less(Angle(noon.Azimuth, 0), 0.5);
        Close(st.NoonElevation, noon.Elevation, 6);
    }

    /// <summary>
    /// What:  the noon sun in Sydney at the winter solstice.
    /// Why:   the winter case checks the sign of the declination.
    /// ELI18: In June the noon sun in Sydney is low in the north.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_SydneyWinterSolstice_IsLowInTheNorth()
    {
        // Arrange
        SunTimes st = SydneyTimes("2025-06-21T02:00:00Z");

        // Act
        SolarPosition p = Sydney(st.SolarNoon);

        // Assert
        Greater(p.Elevation, 32.4);
        Less(p.Elevation, 33.1);
        Less(Angle(p.Azimuth, 0), 0.5);
        Close(p.Declination, 23.44, 1);
    }

    /// <summary>
    /// What:  the sun direction in the morning, the afternoon and at night.
    /// Why:   a mirrored azimuth heats the wrong slopes.
    /// ELI18: The sun is east in the morning, west in the afternoon and down at night.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_MorningAfternoonNight_PointsEastWestAndBelow()
    {
        // Arrange
        double morning = Time("2025-03-20T21:00:00Z"), afternoon = Time("2025-03-20T06:00:00Z"), dark = Time("2025-03-20T14:00:00Z");

        // Act
        SolarPosition am = Sydney(morning), pm = Sydney(afternoon), night = Sydney(dark);

        // Assert
        Greater(am.Azimuth, 60);
        Less(am.Azimuth, 120);
        Greater(pm.Azimuth, 240);
        Less(pm.Azimuth, 300);
        Less(night.Elevation, -30);
    }

    /// <summary>
    /// What:  the equation of time at its extremes and the declination at the equinox.
    /// Why:   these numbers set the time of solar noon.
    /// ELI18: The clock and the sun differ by the known amounts.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_KnownDates_GivesTheExtremes()
    {
        // Arrange
        double november = Time("2025-11-03T00:00:00Z"), february = Time("2025-02-11T12:00:00Z"), equinox = Time("2025-03-20T09:01:00Z");

        // Act
        double high = Solar.SolarPosition(november, 0, 0).EquationOfTime;
        double low = Solar.SolarPosition(february, 0, 0).EquationOfTime;
        double declination = Solar.SolarPosition(equinox, 0, 0).Declination;

        // Assert
        Close(high, 16.45, 0);
        Close(low, -14.2, 0);
        Less(Math.Abs(declination), 0.02);
    }

    /// <summary>
    /// What:  300 sun positions against the Astronomical Almanac formulas.
    /// Why:   it is a second source for the whole computation.
    /// ELI18: Two different methods give the same sun position.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_RandomTimes_AgreesWithTheAlmanac()
    {
        // Arrange
        uint s = 12345;
        double Rnd() => (s = unchecked(s * 1664525u + 1013904223u)) / 4294967296.0;
        double start = Time("2020-01-01T00:00:00Z");

        for (int n = 0; n < 300; n++)
        {
            double t = start + Rnd() * 10 * 365 * 86400000, lat = -38 + Rnd() * 10, lon = 141 + Rnd() * 13;

            // Act
            SolarPosition a = Solar.SolarPosition(t, lat, lon);
            var b = Almanac(t, lat, lon);

            // Assert
            Less(Math.Abs(a.TrueElevation - b.Elevation), 0.05);
            if (b.Elevation < 85) Less(Angle(a.Azimuth, b.Azimuth), 0.1 / Math.Cos(b.Elevation * Deg));
        }
    }

    /// <summary>
    /// What:  sunrise, solar noon, sunset and day length in Sydney in December and June.
    /// Why:   the day limits drive the moisture cycle.
    /// ELI18: The sun rises and sets at the published times.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("2025-12-21T01:00:00Z", "2025-12-20T18:41:00Z", "2025-12-21T09:05:00Z", 14.4)]
    [DataRow("2025-06-21T02:00:00Z", "2025-06-20T21:00:00Z", "2025-06-21T06:54:00Z", 9.9)]
    public void SunTimes_Sydney_MatchesThePublishedTimes(string day, string sunrise, string sunset, double hours)
    {
        // Arrange
        double t = Time(day);

        // Act
        SunTimes st = Solar.SunTimes(t, SydneyLat, SydneyLon);

        // Assert
        Less(Math.Abs(st.Sunrise - Time(sunrise)), 3 * Min);
        Less(Math.Abs(st.Sunset - Time(sunset)), 3 * Min);
        Close(st.DayLengthHours, hours, 1);
    }

    /// <summary>
    /// What:  solar noon in Sydney at the summer solstice.
    /// Why:   all day curves are centred on solar noon.
    /// ELI18: The sun is highest at about 12:53 local time.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SunTimes_SydneySummer_HasSolarNoonNear1253()
    {
        // Arrange
        double expected = Time("2025-12-21T01:53:00Z");

        // Act
        SunTimes st = SydneyTimes("2025-12-21T01:00:00Z");

        // Assert
        Less(Math.Abs(st.SolarNoon - expected), 2 * Min);
    }

    /// <summary>
    /// What:  the sun height at the returned sunrise and sunset.
    /// Why:   sunrise means the upper limb on the horizon.
    /// ELI18: At sunrise the centre of the sun is a little below the horizon.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SunTimes_AtSunriseAndSunset_TheSunIsJustBelowTheHorizon()
    {
        // Arrange
        SunTimes st = Solar.SunTimes(Time("2025-09-01T02:00:00Z"), -36.5, 148.3);

        // Act
        double rise = Solar.SolarPosition(st.Sunrise, -36.5, 148.3).TrueElevation, set = Solar.SolarPosition(st.Sunset, -36.5, 148.3).TrueElevation;

        // Assert
        Close(rise, -0.833, 1);
        Close(set, -0.833, 1);
    }

    /// <summary>
    /// What:  day length near the poles.
    /// Why:   no sunrise exists there; the formula must not give NaN.
    /// ELI18: Near the pole a day can last 24 hours or 0 hours.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow(80.0, 24.0)]
    [DataRow(-80.0, 0.0)]
    public void SunTimes_PolarLatitude_GivesAWholeDayOrNone(double lat, double hours)
    {
        // Arrange
        double t = Time("2025-06-21T12:00:00Z");

        // Act
        SunTimes st = Solar.SunTimes(t, lat, 0);

        // Assert
        Assert.AreEqual(hours, st.DayLengthHours);
    }

    /// <summary>
    /// What:  size and trends of the clear-sky irradiance.
    /// Why:   the fuel temperature comes from it.
    /// ELI18: A higher sun, a higher place and cleaner air give more light.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void ClearSkyIrradiance_VariedInputs_IsPlausibleAndMonotonic()
    {
        // Arrange
        double[] elevations = [80, 60, 40, 20, 10, 5, 2];

        // Act
        Irradiance high = Solar.ClearSkyIrradiance(90, 0, 3);
        Irradiance[] falling = [.. elevations.Select(e => Solar.ClearSkyIrradiance(e, 800, 3))];

        // Assert
        Greater(high.Ghi, 1000);
        Less(high.Ghi, 1120);
        Greater(high.Dni, 850);
        Less(high.Dni, 1000);
        Greater(high.Dhi, 60);
        double previous = double.PositiveInfinity;
        for (int i = 0; i < falling.Length; i++)
        {
            Irradiance c = falling[i];
            Less(c.Ghi, previous);
            previous = c.Ghi;
            Close(c.Dni * Math.Sin(elevations[i] * Deg) + c.Dhi, c.Ghi, 6);
            AtLeast(c.Dhi, 0);
        }
        Greater(Solar.ClearSkyIrradiance(30, 1500).Ghi, Solar.ClearSkyIrradiance(30, 0).Ghi);
        Greater(Solar.ClearSkyIrradiance(30, 0, 2).Dni, Solar.ClearSkyIrradiance(30, 0, 6).Dni);
        Assert.AreEqual(0, Solar.ClearSkyIrradiance(-1).Ghi);
        Less(Math.Abs(Solar.ClearSkyGhiHaurwitz(60) / Solar.ClearSkyIrradiance(60).Ghi - 1), 0.1);
    }

    /// <summary>
    /// What:  the air mass at the zenith, at 30 degrees and near the horizon.
    /// Why:   it sets how much the atmosphere weakens the beam.
    /// ELI18: A low sun shines through more air.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void AirMass_SunHeights_GrowsTowardsTheHorizon()
    {
        // Arrange
        double[] elevations = [90, 30, 0.001, -1];

        // Act
        double[] mass = [.. elevations.Select(Solar.AirMass)];

        // Assert
        Close(mass[0], 1, 3);
        Close(mass[1], 2, 1);
        Greater(mass[2], 35);
        Assert.AreEqual(double.PositiveInfinity, mass[3]);
    }

    /// <summary>
    /// What:  the split of measured irradiance into beam and diffuse.
    /// Why:   the slopes get the beam by their angle; the diffuse part does not turn.
    /// ELI18: The two parts add up to the measured light. Under cloud almost all is diffuse.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void ErbsDecomposition_ClearAndOvercast_ConservesTheTotal()
    {
        // Arrange
        double sinEl = Math.Sin(60 * Deg);

        // Act
        Irradiance clear = Solar.ErbsDecomposition(900, 60), overcast = Solar.ErbsDecomposition(150, 60), night = Solar.ErbsDecomposition(100, -2);

        // Assert
        Less(clear.Dhi / clear.Ghi, 0.25);
        Close(clear.Dni * sinEl + clear.Dhi, 900, 6);
        Greater(overcast.Dhi / overcast.Ghi, 0.95);
        Assert.AreEqual(0, night.Dni);
    }

    /// <summary>
    /// What:  the cloud attenuation at 0, 50 and 100 %.
    /// Why:   the forecast gives cloud cover, not light.
    /// ELI18: Full cloud leaves a quarter of the light. Half cloud removes little.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void CloudAttenuation_CoverValues_FollowsKastenAndCzeplak()
    {
        // Arrange
        double[] covers = [0, 100, 50];

        // Act
        double[] factor = [.. covers.Select(Solar.CloudAttenuation)];

        // Assert
        Assert.AreEqual(1, factor[0]);
        Close(factor[1], 0.25, 6);
        Greater(factor[2], 0.9);
    }

    /// <summary>
    /// What:  the beam and diffuse parts from 0 to 100 % cloud.
    /// Why:   one percent of cloud moved 6 % of the beam into diffuse.
    /// ELI18: A little more cloud changes the light only a little.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void HorizontalIrradiance_RisingCloud_ChangesTheSplitSmoothly()
    {
        // Arrange
        SolarPosition sun = Solar.SolarPosition(Time("2025-10-15T03:00:00Z"), -33.7, 150.3);
        double sinEl = Math.Sin(sun.Elevation * Deg);
        Irradiance Cloud(double? cover) => Solar.HorizontalIrradiance(sun, 900, new InsolationOptions { CloudCover = cover });

        // Act
        Irradiance clear = Cloud(null), one = Cloud(1), overcast = Cloud(100);
        Irradiance[] rising = [.. new double[] { 0, 1, 10, 30, 50, 70, 90, 100 }.Select(c => Cloud(c))];

        // Assert
        Less(Math.Abs(one.Dni / clear.Dni - 1), 0.005);
        Less(Math.Abs(one.Dhi / clear.Dhi - 1), 0.02);
        double previous = double.PositiveInfinity;
        foreach (Irradiance r in rising)
        {
            AtMost(r.Dni, previous + 1e-9);
            AtMost(r.Dni, clear.Dni + 1e-9);
            Close(r.Dni * sinEl + r.Dhi, r.Ghi, 6);
            previous = r.Dni;
        }
        Less(overcast.Dni * sinEl / overcast.Ghi, 0.05);
    }

    /// <summary>
    /// What:  a measured hourly mean just after sunrise, on flat ground and on an east slope.
    /// Why:   it was split into a beam as strong as at noon.
    /// ELI18: Just after sunrise the light stays weak.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void HorizontalIrradiance_MeasuredValueNearSunrise_IsCappedByTheClearSky()
    {
        // Arrange
        SunTimes st = Solar.SunTimes(Time("2025-03-20T02:00:00Z"), -33.7, 150.3);
        SolarPosition sun = Solar.SolarPosition(st.Sunrise + 12 * Min, -33.7, 150.3);
        SolarPosition noon = Solar.SolarPosition(st.SolarNoon, -33.7, 150.3);
        Irradiance clear = Solar.ClearSkyIrradiance(sun.Elevation, 900, 3, sun.DistanceAU);
        GridSpec g = Synthetic.TestGrid(1500, 30);
        Terrain t = Build(g, Synthetic.Plane(g, -Math.Tan(30 * Deg), 0));

        // Act
        Irradiance r = Solar.HorizontalIrradiance(sun, 900, new InsolationOptions { Ghi = 80 });
        InsolationResult onSlope = Solar.Insolation(t, st.Sunrise + 12 * Min, new InsolationOptions { Ghi = 80 });
        Irradiance midday = Solar.HorizontalIrradiance(noon, 900, new InsolationOptions { Ghi = 650 });

        // Assert
        Greater(sun.Elevation, 1);
        Less(sun.Elevation, 4);
        AtMost(r.Ghi, Solar.MaxClearSkyRatio * clear.Ghi + 1e-9);
        AtMost(r.Dni, clear.Dni + 1e-9);
        Less(onSlope.Total[At(g, 0, 0)], clear.Dni * 0.9 + clear.Dhi + 5);
        Assert.AreEqual(650, midday.Ghi);
    }

    /// <summary>
    /// What:  the sky-view factor of flat ground and of tilted planes.
    /// Why:   it weights the diffuse light of every cell.
    /// ELI18: Flat ground sees the whole sky. A slope sees less.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SkyViewFactor_OpenPlanes_MatchesTheTiltFormula()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        int k = At(g, 0, 0);

        // Act
        double flat = Solar.SkyViewFactor(Build(g, Synthetic.Plane(g, 0, 0)))[k];

        // Assert
        Close(flat, 1, 3);
        foreach (double s in new double[] { 10, 25, 40 })
        {
            Terrain t = Build(g, Synthetic.Plane(g, Math.Tan(s * Deg) * 0.6, Math.Tan(s * Deg) * 0.8));
            Less(Math.Abs(Solar.SkyViewFactor(t)[k] - (1 + Math.Cos(s * Deg)) / 2), 0.02);
        }
    }

    /// <summary>
    /// What:  the sky-view factor of a gorge floor and of its plateau, and a second call.
    /// Why:   gorge floors get less diffuse light; the result is kept per terrain.
    /// ELI18: From the bottom of a gorge we see less sky than from the top.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SkyViewFactor_Gorge_IsSmallOnTheFloorAndKept()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 20);
        Terrain t = Build(g, Synthetic.EwGorge(g, 400, 150));

        // Act
        float[] v = Solar.SkyViewFactor(t);
        float[] again = Solar.SkyViewFactor(t);

        // Assert
        Close(v[At(g, 0, 0)], 0.639, 1);
        Less(Math.Abs(v[At(g, 0, 0)] - 0.639), 0.03);
        Greater(v[At(g, 0, 1800)], 0.97);
        Assert.AreSame(v, again);
    }

    /// <summary>
    /// What:  the shadow of a mesa for four sun directions.
    /// Why:   the shadow length is height over the tangent of the sun height.
    /// ELI18: A block throws a shadow of the right length away from the sun.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void CastShadows_Mesa_ThrowsAShadowOfTheExpectedLength()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 10);
        Terrain t = Build(g, Synthetic.Mesa(g, 300, 100));
        const double E = 20;
        double length = 100 / Math.Tan(E * Deg);

        foreach (double az in new double[] { 0, 30, 135, 250 })
        {
            // Act
            float[] shadow = Solar.CastShadows(t, az, E);

            // Assert
            double ax = Math.Sin((az + 180) * Deg), ay = Math.Cos((az + 180) * Deg);
            double edge = 150 / Math.Max(Math.Abs(ax), Math.Abs(ay));
            float Along(double d) => shadow[At(g, ax * (edge + d), ay * (edge + d))];
            Assert.AreEqual(1, Along(20), $"azimuth {az}");
            Assert.AreEqual(1, Along(length - 40), $"azimuth {az}");
            Assert.AreEqual(0, Along(length + 40), $"azimuth {az}");
            Assert.AreEqual(0, shadow[At(g, -ax * (edge + 50), -ay * (edge + 50))], $"azimuth {az}");
        }
    }

    static int Marched(GridSpec g, Terrain t, int i, int j, double az, double el)
    {
        double ux = Math.Sin(az * Deg), uy = Math.Cos(az * Deg), tanE = Math.Tan(el * Deg);
        double x = g.X0 + i * g.CellSize, y = g.Y0 + j * g.CellSize, z0 = t.Elevation[j * g.Nx + i];
        double xMax = g.X0 + (g.Nx - 1) * g.CellSize, yMax = g.Y0 + (g.Ny - 1) * g.CellSize;
        for (double d = g.CellSize / 2; ; d += g.CellSize / 4)
        {
            double px = x + ux * d, py = y + uy * d;
            if (px < g.X0 || py < g.Y0 || px > xMax || py > yMax) return 0;
            if (Grid.SampleBilinear(g, t.Elevation, px, py) > z0 + d * tanE) return 1;
        }
    }

    /// <summary>
    /// What:  cast shadows on random hills against ray marching.
    /// Why:   the fast line sweep must agree with the simple method.
    /// ELI18: The quick shadow method and the slow one agree.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow(20.0, 12.0)]
    [DataRow(95.0, 25.0)]
    [DataRow(300.0, 8.0)]
    [DataRow(200.0, 35.0)]
    public void CastShadows_RandomHills_AgreesWithRayMarching(double az, double el)
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 40);
        Terrain t = Build(g, Synthetic.RandomHills(g, 11, 40, 300));

        // Act
        float[] shadow = Solar.CastShadows(t, az, el);

        // Assert
        int agree = 0, total = 0;
        for (int j = 0; j < g.Ny; j += 2)
            for (int i = 0; i < g.Nx; i += 2)
            {
                total++;
                if ((shadow[j * g.Nx + i] >= 0.5 ? 1 : 0) == Marched(g, t, i, j, az, el)) agree++;
            }
        Greater((double)agree / total, 0.97);
    }

    static (GridSpec G, Terrain T) Rectangle()
    {
        GridSpec g = Synthetic.Rect(150, 90, 30, -2235, -1335);
        float[] z = Synthetic.Surface(g, (x, y) => 600
            + 200 * Math.Exp(-((x - 300) * (x - 300) + (y + 200) * (y + 200)) / (2 * 400.0 * 400))
            + 150 * Math.Exp(-((x + 900) * (x + 900) + (y - 300) * (y - 300)) / (2 * 300.0 * 300)));
        return (g, Analysis.BuildTerrain(g, z, "rect"));
    }

    /// <summary>
    /// What:  cast shadows on a grid with more columns than rows.
    /// Why:   the line sweep uses nx and ny in turn.
    /// ELI18: On a wide map the shadows are also correct.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow(20.0, 12.0)]
    [DataRow(300.0, 8.0)]
    [DataRow(60.0, 10.0)]
    [DataRow(135.0, 15.0)]
    [DataRow(250.0, 9.0)]
    public void CastShadows_NonSquareGrid_AgreesWithRayMarching(double az, double el)
    {
        // Arrange
        var (g, t) = Rectangle();

        // Act
        float[] shadow = Solar.CastShadows(t, az, el);

        // Assert
        int agree = 0, shadowed = 0;
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                int marched = Marched(g, t, i, j, az, el);
                shadowed += marched;
                if ((shadow[j * g.Nx + i] >= 0.5 ? 1 : 0) == marched) agree++;
            }
        Greater(shadowed, 50);
        Greater((double)agree / (g.Nx * g.Ny), 0.98);
    }

    /// <summary>
    /// What:  the sky-view factor of a plane on a grid that is not square.
    /// Why:   the horizon lines must follow both directions.
    /// ELI18: On a wide tilted board the visible sky is correct.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SkyViewFactor_NonSquarePlane_MatchesTheTiltFormula()
    {
        // Arrange
        var (g, _) = Rectangle();
        Terrain p = Analysis.BuildTerrain(g, Synthetic.Plane(g, Math.Tan(25 * Deg), 0), "rect-plane");

        // Act
        double v = Solar.SkyViewFactor(p)[45 * g.Nx + 75];

        // Assert
        Less(Math.Abs(v - (1 + Math.Cos(25 * Deg)) / 2), 0.02);
    }

    /// <summary>
    /// What:  shadows on a steep plane at a low sun, from the side and against the slope.
    /// Why:   digital lines shaded stripes of side slopes.
    /// ELI18: A smooth slope has no striped shadows.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void CastShadows_UniformPlane_ShadesAllOrNothing()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        Terrain t = Build(g, Synthetic.Plane(g, Math.Tan(35 * Deg), 0));

        // Act
        float[][] open = [.. new double[] { 10, 170, 200, 350, 290 }.Select(az => Solar.CastShadows(t, az, 10))];
        float[] against = Solar.CastShadows(t, 80, 10);

        // Assert
        foreach (float[] shadow in open) Assert.AreEqual(0, shadow.Max());
        Assert.AreEqual(1, against[(g.Nx * 5)..(g.Nx * 6 - 5)].Min());
    }

    /// <summary>
    /// What:  a repeated shadow request and a sun below the horizon.
    /// Why:   the cache saves the cost of the sweep at each step.
    /// ELI18: The same question gives the same stored answer. At night all is in shadow.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void CastShadows_SamePosition_ReturnsTheStoredArray()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        Terrain t = Build(g, Synthetic.RandomHills(g, 2));

        // Act
        float[] first = Solar.CastShadows(t, 123.456, 21.2), second = Solar.CastShadows(t, 123.456, 21.2);
        float[] night = Solar.CastShadows(t, 10, -3);

        // Assert
        Assert.AreSame(first, second);
        Assert.IsTrue(night.All(v => v == 1));
    }

    /// <summary>
    /// What:  the irradiance of flat open ground, also with a measured value and full cloud.
    /// Why:   flat ground must receive the horizontal value.
    /// ELI18: Flat ground gets the light that the sky gives.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_FlatOpenGround_ReceivesTheHorizontalIrradiance()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        Terrain t = Build(g, Synthetic.Plane(g, 0, 0));
        int k = At(g, 0, 0);

        // Act
        InsolationResult r = Solar.Insolation(t, WinterNoon);
        InsolationResult measured = Solar.Insolation(t, WinterNoon, new InsolationOptions { Ghi = 300 });
        InsolationResult cloudy = Solar.Insolation(t, WinterNoon, new InsolationOptions { CloudCover = 100 });

        // Assert
        Close(r.Total[k], r.Ghi, 0);
        Assert.AreEqual(0, r.Shaded[k]);
        Greater(r.SunElevation, 32);
        Greater(r.Ghi, 400);
        Less(r.Ghi, 700);
        Close(measured.Total[k], 300, 0);
        Less(cloudy.Ghi, 0.3 * r.Ghi);
    }

    static (GridSpec G, Terrain T) Ridge()
    {
        GridSpec g = Synthetic.TestGrid(6000, 30);
        return (g, Build(g, Synthetic.EwRidge(g, 300, 500)));
    }

    /// <summary>
    /// What:  the winter noon light on the north and south flanks of a ridge.
    /// Why:   a mirrored aspect dries the wrong side.
    /// ELI18: In winter the north side of a ridge gets much more sun than the south side.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_WinterRidge_GivesMoreToTheNorthFlank()
    {
        // Arrange
        var (g, t) = Ridge();
        int north = At(g, 0, 500), south = At(g, 0, -500);

        // Act
        InsolationResult noon = Solar.Insolation(t, WinterNoon);

        // Assert
        Less(Angle(t.AspectDeg[north], 0), 1);
        Less(Angle(t.AspectDeg[south], 180), 1);
        Greater(noon.Total[north], 1.5 * noon.Total[south]);
    }

    /// <summary>
    /// What:  the daily energy on a ridge in winter and summer.
    /// Why:   the season changes the difference between the flanks.
    /// ELI18: The two sides differ much in winter and little in summer.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void DailyInsolation_RidgeFlanks_DifferMostInWinter()
    {
        // Arrange
        var (g, t) = Ridge();
        int north = At(g, 0, 500), south = At(g, 0, -500), flat = At(g, 0, 2900);

        // Act
        DailyInsolation winter = Solar.DailyInsolation(t, WinterNoon);
        DailyInsolation summer = Solar.DailyInsolation(t, Time("2025-12-21T02:00:00Z"));

        // Assert
        double winterRatio = (double)winter.Energy[north] / winter.Energy[south], summerRatio = (double)summer.Energy[north] / summer.Energy[south];
        Greater(winterRatio, 2);
        Less(summerRatio, winterRatio / 1.5);
        Greater(summerRatio, 0.85);
        Less(summerRatio, 1.25);
        double open = winter.Energy[flat];
        Greater(winter.Energy[north], open);
        Less(winter.Energy[south], 0.6 * open);
        Greater(open, 8);
        Less(open, 15);
        Greater(winter.SunHours[north], winter.SunHours[south]);
    }

    /// <summary>
    /// What:  the floor of a gorge at winter and summer noon.
    /// Why:   walls block the low sun.
    /// ELI18: In winter the bottom of the gorge is in shadow. In summer the sun reaches it.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_GorgeFloor_IsShadedAtLowSunOnly()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 20);
        Terrain t = Build(g, Synthetic.EwGorge(g, 400, 150));
        int floor = At(g, 0, 0), plateau = At(g, 0, 1800);

        // Act
        InsolationResult winter = Solar.Insolation(t, WinterNoon);
        InsolationResult summer = Solar.Insolation(t, Time("2025-12-21T02:00:00Z"));

        // Assert
        Assert.AreEqual(1, winter.Shaded[floor]);
        Assert.AreEqual(0, winter.Direct[floor]);
        Assert.AreEqual(0, winter.Shaded[plateau]);
        Less(winter.Total[floor], 0.35 * winter.Total[plateau]);
        Assert.AreEqual(0, summer.Shaded[floor]);
        Greater(summer.Direct[floor], 500);
    }

    /// <summary>
    /// What:  slopes that face towards and away from a low sun.
    /// Why:   a slope that faces away gets no beam, but still some light.
    /// ELI18: A steep slope that turns its back to the sun has only sky light.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_SlopeFacingAway_IsSelfShaded()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        int k = At(g, 0, 0);

        // Act
        InsolationResult towards = Solar.Insolation(Build(g, Synthetic.Plane(g, 0, -Math.Tan(40 * Deg))), WinterNoon);
        InsolationResult away = Solar.Insolation(Build(g, Synthetic.Plane(g, 0, Math.Tan(40 * Deg))), WinterNoon);

        // Assert
        Assert.AreEqual(0, towards.Shaded[k]);
        Assert.AreEqual(1, away.Shaded[k]);
        Assert.AreEqual(0, away.Direct[k]);
        Greater(away.Total[k], 0);
    }

    /// <summary>
    /// What:  insolation at night and at a time that is not a number.
    /// Why:   a NaN time must not fill the fields with NaN.
    /// ELI18: At night there is no light, and every cell is in shadow.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("night")]
    [DataRow("nan")]
    public void Insolation_NightOrBadTime_GivesNoLight(string what)
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        Terrain t = Build(g, Synthetic.RandomHills(g));
        double time = what == "nan" ? double.NaN : Time("2025-06-21T14:00:00Z");

        // Act
        InsolationResult r = Solar.Insolation(t, time);

        // Assert
        if (what == "night") Less(r.SunElevation, 0);
        Assert.IsTrue(r.Total.All(v => v == 0));
        Assert.IsTrue(r.Shaded.All(v => v == 1));
    }

    /// <summary>
    /// What:  beam energy on 30 degree slopes against the figures of the fuel moisture research.
    /// Why:   these ratios are the reference of the slope effect on moisture.
    /// ELI18: The sun on slopes matches the published numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_ThirtyDegreeSlopes_MatchesTheBeamGeometry()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, 1500, 30);
        int k = At(g, 0, 0);
        double s30 = Math.Tan(30 * Deg);
        Terrain Facing(double aspect) => Build(g, Synthetic.Plane(g, -s30 * Math.Sin(aspect * Deg), -s30 * Math.Cos(aspect * Deg)));
        Terrain flat = Build(g, Synthetic.Plane(g, 0, 0));
        double Beam(Terrain t, string day, double h0, double h1)
        {
            double noon = Solar.SunTimes(Time(day), -33.7, 150.3).SolarNoon, e = 0;
            for (double tm = noon + h0 * 3600e3; tm <= noon + h1 * 3600e3; tm += 5 * Min) e += Solar.Insolation(t, tm).Direct[k];
            return e;
        }
        const string June = "2025-06-21T02:00:00Z", October = "2025-10-15T02:00:00Z", December = "2025-12-21T02:00:00Z";

        // Act
        double southWinter = Beam(Facing(180), June, -12, 12) / Beam(flat, June, -12, 12);
        double open = Beam(flat, October, 1, 4);
        double northWest = Beam(Facing(315), October, 1, 4) / open, southEast = Beam(Facing(135), October, 1, 4) / open;
        double southSummer = Beam(Facing(180), December, -12, 12) / Beam(flat, December, -12, 12);

        // Assert
        Greater(southWinter, 0.02);
        Less(southWinter, 0.07);
        Close(northWest, 1.29, 1);
        Close(southEast, 0.45, 1);
        Greater(southSummer, 0.8);
        Less(southSummer, 0.9);
    }

    /// <summary>
    /// What:  dailyInsolation with an instantaneous measured value, and at a polar day.
    /// Why:   one hour's value must not be applied to the whole day.
    /// ELI18: The day total does not use a single measurement. A polar day has long sun.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void DailyInsolation_GhiAndPolarDay_IgnoresTheValueAndIntegrates()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(1500, 30);
        Terrain t = Build(g, Synthetic.Plane(g, 0.2, 0));
        double day = WinterNoon;

        // Act
        DailyInsolation a = Solar.DailyInsolation(t, day, new DailyInsolationOptions { StepMinutes = 60 });
        DailyInsolation b = Solar.DailyInsolation(t, day, new DailyInsolationOptions { StepMinutes = 60, Ghi = 900 });
        DailyInsolation polar = Solar.DailyInsolation(t, Time("2025-06-21T12:00:00Z"),
            new DailyInsolationOptions { StepMinutes = 60, Location = new LatLon { Lat = 80, Lon = 0 } });

        // Assert
        CollectionAssert.AreEqual(a.Energy[..20], b.Energy[..20]);
        Greater(polar.SunHours[At(g, 0, 0)], 12);
        Greater(polar.Energy[At(g, 0, 0)], 5);
    }

    /// <summary>
    /// What:  the time of insolation on 200 x 200 cells, first and repeated.
    /// Why:   it runs at each simulation hour.
    /// ELI18: C# computes the sunlight of a large map quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_LargeGrid_IsFastOnTheFirstAndLaterCalls()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);
        Terrain t = Build(g, Synthetic.RandomHills(g, 5, 60, 300));
        Solar.Insolation(Build(g, Synthetic.RandomHills(g, 6)), WinterNoon);

        // Act
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Solar.Insolation(t, WinterNoon);
        double first = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int h = 0; h < 10; h++) Solar.Insolation(t, WinterNoon + h * 1200000);
        double later = System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds / 10;

        // Assert
        Less(first, 150);
        Less(later, 40);
    }

    /// <summary>
    /// What:  shade and winter energy of low and high ground in the Grose Valley.
    /// Why:   real terrain checks the shadows and the aspects together.
    /// ELI18: In winter the valley floors get less sun than the ridges.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_GroseDemInWinter_ShadesValleysMoreThanRidges()
    {
        // Arrange
        var (grid, elevation) = Synthetic.DemoDem("grose", new LatLon { Lat = -33.62, Lon = 150.33 }, 6000, 30);
        Terrain t = Analysis.BuildTerrain(grid, elevation, "demo");

        // Act
        InsolationResult r = Solar.Insolation(t, Time("2025-06-21T23:30:00Z"));
        DailyInsolation day = Solar.DailyInsolation(t, WinterNoon, new DailyInsolationOptions { StepMinutes = 60 });
        TerrainDerived d = Analysis.TerrainDerived(t);

        // Assert
        (double Shaded, double Energy) Stat(Func<int, bool> pick)
        {
            var cells = Enumerable.Range(0, t.Landform.Length).Where(pick).ToList();
            return (cells.Average(k => (double)r.Shaded[k]), cells.Average(k => (double)day.Energy[k]));
        }
        var low = Stat(k => t.Landform[k] is (byte)Landform.ValleyFloor or (byte)Landform.Gully && d.RelPos[k] < 0.25);
        var ridge = Stat(k => t.Landform[k] is (byte)Landform.Ridge or (byte)Landform.Peak);
        Greater(low.Shaded, ridge.Shaded);
        Less(low.Energy, ridge.Energy);
        var north = Stat(k => t.SlopeDeg[k] > 10 && Angle(t.AspectDeg[k], 0) < 45);
        var south = Stat(k => t.SlopeDeg[k] > 10 && Angle(t.AspectDeg[k], 180) < 45);
        Greater(north.Energy, 1.3 * south.Energy);
    }
}
