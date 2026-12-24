// src/atmosphere/background.test.ts carried over. Not carried: the two cases on the Katoomba elevation model (they need the
// bundled model) and the 3-D half of the air temperature case (the 3-D atmosphere has its own tests).
using System.Reflection;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;
using static AirTestUtils;

[TestClass]
public class BackgroundTests
{
    static global::Fs.Solver.Terrain.InsolationResult Sun(Terrain t, double time) => global::Fs.Solver.Terrain.Solar.Insolation(t, time);

    static int Stamps(AtmosBase a)
        => ((System.Collections.ICollection)typeof(AtmosBase).GetField("Seq", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(a)!).Count;

    /// What:  the mass-consistent solve on flat ground.
    /// Why:   the solve would change a wind that already has no error.
    /// ELI18: The test solves the wind over flat ground. The first guess must stay the same.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Solve_FlatGround_KeepsTheFirstGuess()
    {
        // Arrange
        Terrain t = Flat();
        WeatherHour w = Hour(Utc(2025, 1, 5, 3), 7, 250);
        w.WindProfile = [new WindAtHeight { HeightAGL = 80, Speed = 10.5, Dir = 262 }];
        AtmosGrid g = AtmosGrid.BuildAtmosGrid(t, null, null, QualityTier.Standard, 6000);
        var solver = new MassConsistentSolver(g);
        BackgroundProfile p = Profile.BuildProfile(w, Series(700, w), g.ZMin, g.Relief);
        float[] u0 = new float[g.NU], v0 = new float[g.NV], w0 = new float[g.NW];
        double du = 0, wm = 0;

        // Act
        BgWind bg = solver.Solve(p, [], null);
        solver.FirstGuess(p, [], u0, v0, w0);
        for (int q = 0; q < g.NU; q++) du = Math.Max(du, Math.Abs((double)bg.U[q] - u0[q]));
        for (int q = 0; q < g.NW; q++) wm = Math.Max(wm, Math.Abs((double)bg.W[q]));

        // Assert
        Assert.IsLessThan(1e-4, du);
        Assert.IsLessThan(1e-4, wm);
    }

    /// What:  the profile wind at the height of a forecast level.
    /// Why:   the forecast wind aloft would be changed.
    /// ELI18: The test reads the wind at 80 m. It must be the forecast wind at 80 m.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ProfileWind_ForecastHeight_GivesTheForecastWind()
    {
        // Arrange
        WeatherHour w = Hour(Utc(2025, 1, 5, 3), 7, 250);
        w.WindProfile = [new WindAtHeight { HeightAGL = 80, Speed = 10.5, Dir = 262 }];
        BackgroundProfile p = Profile.BuildProfile(w, Series(700, w), 700, 0);
        var o = new double[2];

        // Act
        Profile.ProfileWind(p, 80, o);

        // Assert
        Assert.AreEqual(10.5, Hypot(o[0], o[1]), 5e-7);
        Assert.AreEqual(262, Units.UvToWind(o[0], o[1]).Dir, 5e-5);
    }

    static (Terrain, DiagnosticWind, WeatherHour[]) Turning()
    {
        Terrain t = Flat(3000, 30, 500);
        WeatherHour[] hours = [Hour(Utc(2025, 1, 5, 3), 8, 300), Hour(Utc(2025, 1, 5, 4), 8, 200)];
        DiagnosticWind a = Fast(t, Series(500, hours), 3000, 1);
        a.SetAmbient(hours[0], hours[1]);
        return (t, a, hours);
    }

    /// What:  the stamps between two hours whose wind direction differs by 100 degrees.
    /// Why:   a wind change would cross the hour as a slow blend of two winds.
    /// ELI18: The test turns the wind a lot in one hour. The air must get a step every 10 minutes.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SetAmbient_LargeTurn_AddsTenMinuteStamps()
    {
        // Arrange
        var (_, a, _) = Turning();

        // Act
        int stamps = Stamps(a);

        // Assert
        Assert.AreEqual(7, stamps);
    }

    /// What:  the fire wind in the middle of a turning hour.
    /// Why:   the fire would turn at the wrong time.
    /// ELI18: The test looks half way. The wind must be half way through the turn.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_MidTurn_FollowsTheDirection()
    {
        // Arrange
        var (t, a, hours) = Turning();
        a.SetTime(hours[0].Time + 1800e3);
        int k = CellAt(t, 0, 0);

        // Act
        Winds r = FireWinds(a, t);
        double dir = Units.UvToWind(r.U[k], r.V[k]).Dir;

        // Assert
        Assert.IsLessThan(3, Math.Abs(Units.AngleDiffDeg(dir, 250)));
    }

    /// What:  the stamps between two hours whose wind direction differs little.
    /// Why:   every hour would pay seven solves.
    /// ELI18: The test turns the wind a little. The air needs only the two hours.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SetAmbient_SmallTurn_AddsNoStamp()
    {
        // Arrange
        var (_, a, hours) = Turning();
        WeatherHour later = Hour(hours[1].Time, 8, 290);

        // Act
        a.SetAmbient(hours[0], later);

        // Assert
        Assert.AreEqual(2, Stamps(a));
    }

    static (Terrain, Winds) Edited()
    {
        Terrain t = Flat(6000, 30, 500);
        WeatherHour[] hours = [Hour(Utc(2025, 1, 5, 3), 5, 270), Hour(Utc(2025, 1, 5, 4), 5, 270)];
        DiagnosticWind a = Fast(t, Series(500, hours), 6000, 1, new AtmosphereOptions
        {
            WindEdits = [new WindEdit { Id = "e1", Time = 0, X = 0, Y = 0, Radius = 1200, Speed = 5, Dir = 200 }],
            ScenarioStartMs = hours[0].Time,
        });
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        return (t, FireWinds(a, t));
    }

    /// What:  the wind inside the circle of a user wind edit.
    /// Why:   the edit of the user would do nothing.
    /// ELI18: The test paints a wind. The wind there must turn to the painted direction.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_InsideAWindEdit_FollowsTheEdit()
    {
        // Arrange
        var (t, r) = Edited();
        int k = CellAt(t, 0, 0);

        // Act
        var (speed, dir) = Units.UvToWind(r.U[k], r.V[k]);

        // Assert
        Assert.IsLessThan(25, Math.Abs(Units.AngleDiffDeg(dir, 200)));
        Assert.IsGreaterThan(3, speed);
    }

    /// What:  the wind far from a user wind edit.
    /// Why:   one edit would change the wind everywhere.
    /// ELI18: The test looks far away. The wind there must stay the forecast wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_FarFromAWindEdit_KeepsTheForecast()
    {
        // Arrange
        var (t, r) = Edited();
        int k = CellAt(t, -2700, 2700);

        // Act
        var (speed, dir) = Units.UvToWind(r.U[k], r.V[k]);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(speed - 5) / 5);
        Assert.IsLessThan(5, Math.Abs(Units.AngleDiffDeg(dir, 270)));
    }

    /// What:  the ratio of the 80 m wind to the 10 m wind of the recorded forecast.
    /// Why:   the wind that the fire feels would be scaled wrong.
    /// ELI18: The test compares two heights of a real forecast. The middle ratio is near 1.51.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BuildProfile_ForecastFixture_HasTheExpectedWindRatio()
    {
        // Arrange
        WeatherSeries s = OpenMeteoFixture("openmeteo-forecast-katoomba.json");
        var o = new double[2];
        var ratios = new List<double>();

        // Act
        foreach (WeatherHour w in s.Hours)
        {
            if (w.WindSpeed10 < 1) continue;
            Profile.ProfileWind(Profile.BuildProfile(w, s, 700, 300), 80, o);
            ratios.Add(Hypot(o[0], o[1]) / w.WindSpeed10);
        }
        ratios.Sort();
        double median = ratios[ratios.Count >> 1];

        // Assert
        Assert.IsTrue(median > 1.46 && median < 1.56, $"median {median}");
    }

    static (BackgroundProfile Day, BackgroundProfile Night) Synthetic()
    {
        WeatherHour day = Hour(Utc(2025, 1, 5, 3), 6, 270), night = Hour(Utc(2025, 1, 5, 16), 6, 270);
        day.BoundaryLayerHeight = 1200;
        WeatherSeries s = Series(700, day, night);
        s.UpperAirSource = UpperAirSource.Synthetic;
        s.Location = new LatLon { Lat = -33.7, Lon = 150.3 };
        return (Profile.BuildProfile(day, s, 700, 300), Profile.BuildProfile(night, s, 700, 300));
    }

    /// What:  the synthetic temperature of a day without upper air.
    /// Why:   the plume would rise in the wrong air by day.
    /// ELI18: The test reads the made-up air of a day. It is mixed below the layer top and stable above it.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BuildProfile_SyntheticDay_IsMixedToTheLayerTopThenStable()
    {
        // Arrange
        BackgroundProfile p = Synthetic().Day;

        // Act
        double mixed = Profile.ThetaRaw(p, 700 + 1100) - Profile.ThetaRaw(p, 702);
        double above = (Profile.ThetaRaw(p, 700 + 2200) - Profile.ThetaRaw(p, 700 + 1200)) / 1000;

        // Assert
        Assert.IsTrue(p.Synthetic);
        Assert.AreEqual(0, mixed, 5e-7);
        Assert.AreEqual(3.3e-3, above, 5e-6);
    }

    /// What:  the synthetic temperature of a night without upper air.
    /// Why:   the night air would not be stable.
    /// ELI18: The test reads the made-up air of a night. It is stable from the ground.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BuildProfile_SyntheticNight_IsStableThroughout()
    {
        // Arrange
        BackgroundProfile p = Synthetic().Night;

        // Act
        double gradient = (Profile.ThetaRaw(p, 1500) - Profile.ThetaRaw(p, 800)) / 700;

        // Assert
        Assert.AreEqual(3.3e-3, gradient, 5e-6);
    }

    /// What:  the synthetic wind above the ground.
    /// Why:   the wind aloft would grow without limit.
    /// ELI18: The test reads the wind at two heights. It grows to 1 km and then stays.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1000.0)]
    [DataRow(2500.0)]
    public void ProfileWind_SyntheticAir_FollowsThePowerLawToOneKilometre(double z)
    {
        // Arrange
        BackgroundProfile p = Synthetic().Night;
        var o = new double[2];
        Profile.ProfileWind(p, 10, o);
        double u10 = Hypot(o[0], o[1]);

        // Act
        Profile.ProfileWind(p, z, o);

        // Assert
        Assert.AreEqual(Math.Pow(1000.0 / 10, 0.14), Hypot(o[0], o[1]) / u10, 5e-4);
    }

    /// What:  the air grid of a terrain built without the fine elevation model.
    /// Why:   the air would fail where no fine model exists.
    /// ELI18: The test builds the boxes from the fire grid only. They must be right.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BuildAtmosGrid_WithoutTheFineModel_UsesTheFireGrid()
    {
        // Arrange
        Terrain t = Flat(3000, 30, 812);

        // Act
        AtmosGrid g = AtmosGrid.BuildAtmosGrid(t, null, null, QualityTier.Standard, 3000);

        // Assert
        Assert.AreEqual(100, g.Dx);
        Assert.AreEqual(812, g.Zs[0], 5e-7);
        Assert.AreEqual(0, g.Relief, 5e-7);
    }

    static DiagnosticWind Morning(double time, double speed, out Terrain t)
    {
        t = Flat(3000, 30, 500);
        WeatherHour a0 = Hour(time, speed, 0), a1 = Hour(time + 3600e3, speed, 0);
        DiagnosticWind a = Fast(t, Series(500, a0, a1), 3000, 1);
        a.SetAmbient(a0, a1);
        a.SetTime(time);
        return a;
    }

    /// What:  the night inversion of the diagnostics after sunrise.
    /// Why:   the screen would not warn when the calm valley air breaks up.
    /// ELI18: The test starts with cold air in the morning. The facts must say when it will break.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Diagnostics_MorningColdPool_ReportsTheInversionAndItsBreakTime()
    {
        // Arrange
        double t0 = Utc(2025, 3, 14, 21);
        DiagnosticWind a = Morning(t0, 1, out Terrain t);
        a.SetSurfaceHeating(Sun(t, t0), Hour(t0, 1, 0), 20, Night(4, 150));

        // Act
        AtmosDiagnostics d = a.Diagnostics();

        // Assert
        Assert.IsTrue(d.Inversion.Present);
        Assert.IsGreaterThan(3, d.Inversion.DTheta);
        Assert.IsGreaterThan(0, d.Inversion.BreakEta!.Value);
        Assert.IsNull(d.CHaines);
        Assert.IsFalse(d.SpunUp);
    }

    /// What:  the turbulence inputs by day.
    /// Why:   the embers would not be stirred by the day air.
    /// ELI18: The test asks how rough the air is at 08:00. There must be a mixed layer and rising air.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SampleTurb_Day_GivesTheMixedLayerAndRisingAir()
    {
        // Arrange
        double t0 = Utc(2025, 3, 14, 21);
        DiagnosticWind a = Morning(t0, 1, out Terrain t);
        a.SetSurfaceHeating(Sun(t, t0), Hour(t0, 1, 0), 20, Night(4, 150));
        var o = new float[3];

        // Act
        a.SampleTurb(0, 0, 20, o);

        // Assert
        Assert.AreEqual((float)AtmosParams.DefaultMixedLayer, o[0]);
        Assert.IsTrue(o[1] > 0 && o[2] > 0);
    }

    /// What:  the turbulence inputs at night.
    /// Why:   night air would be as rough as day air.
    /// ELI18: The test asks how rough the air is at 02:00. The layer is thin and no air rises.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SampleTurb_Night_GivesTheNightLayerAndNoRisingAir()
    {
        // Arrange
        double tn = Utc(2025, 3, 14, 15);
        DiagnosticWind a = Morning(tn, 3, out _);
        var o = new float[3];

        // Act
        a.SampleTurb(0, 0, 20, o);

        // Assert
        Assert.AreEqual(((float)AtmosParams.NightZi, 0f), (o[0], o[1]));
    }

    /// What:  the air temperature at the ground of the fast tier.
    /// Why:   the fuel moisture would start from another temperature.
    /// ELI18: The test reads the temperature 200 m above the weather station. It must be colder.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AirAt_FastTier_GivesTheLapseRateTemplate()
    {
        // Arrange
        Terrain t = Flat(3000, 30, 900);
        double t0 = Utc(2025, 1, 5, 1);
        WeatherHour a0 = Hour(t0, 1, 0), a1 = Hour(t0 + 3600e3, 1, 0);
        a0.Temperature = 25;
        a1.Temperature = 26;
        DiagnosticWind a = Fast(t, Series(700, a0, a1), 3000, 1);
        a.SetAmbient(a0, a1);
        a.SetTime(t0);
        float[] temp = new float[t.Grid.Nx * t.Grid.Ny], rho = new float[temp.Length];

        // Act
        a.AirAt(t.Grid, temp, rho);

        // Assert
        Assert.AreEqual(25 - 9.8 * 0.2, temp[0], 5e-4);
        Assert.IsTrue(rho[0] > 1.0f && rho[0] < 1.1f);
    }

    /// What:  the reported wind ratio at 50 m on flat ground.
    /// Why:   the screen would state another ratio than the fire wind uses.
    /// ELI18: The test reads the ratio of two winds. The fire wind must be the forecast wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Diagnostics_FlatOpenGround_GivesAPlausibleKappaAndTheForecastFireWind()
    {
        // Arrange
        Terrain t = Flat(3000, 30, 500);
        WeatherHour w = Hour(Utc(2025, 1, 5, 3), 6, 270);
        w.WindProfile = [new WindAtHeight { HeightAGL = 80, Speed = 9, Dir = 270 }];
        WeatherHour later = w.Copy();
        later.Time = w.Time + 3600e3;
        DiagnosticWind a = Fast(t, Series(500, w, later), 3000, 1, null, Fuel(t.Grid, 0, 0));
        a.SetAmbient(w, later);
        a.SetTime(w.Time);

        // Act
        double kappa = a.Diagnostics().Kappa;
        Winds r = FireWinds(a, t);

        // Assert
        Assert.IsTrue(kappa > 0.6 && kappa < 0.9, $"kappa {kappa}");
        Assert.AreEqual(Units.WindToUV(6, 270).U, r.U[CellAt(t, 0, 0)], 5e-3);
    }
}
