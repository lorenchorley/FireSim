// src/atmosphere/diagnosticWind.test.ts carried over: the fast tier.
using System.Reflection;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;
using static AirTestUtils;

[TestClass]
public class DiagnosticWindTests
{
    static global::Fs.Solver.Terrain.InsolationResult Sun(Terrain t, double time) => global::Fs.Solver.Terrain.Solar.Insolation(t, time);

    static float[] PyroUp(DiagnosticWind a)
        => ((PyrogenicPotential)typeof(DiagnosticWind).GetField("_pyro", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(a)!).Up;

    /// What:  the fire wind on flat ground against the forecast wind of four recorded series.
    /// Why:   the fire would run with another wind than the forecast on every phone.
    /// ELI18: The test uses flat ground. The fire wind must be the forecast wind within 1 %.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("openmeteo-forecast-katoomba.json", 24)]
    [DataRow("replay-gospers-2019-12-19.json", 24)]
    [DataRow("replay-katoomba-2013-10-16.json", 24)]
    [DataRow("replay-thredbo-2020-01-02.json", 12)]
    public void SurfaceWindForFire_FlatGroundFixture_ReproducesTheForecast(string file, int hours)
    {
        // Arrange
        Terrain t = Flat();
        WeatherSeries s = OpenMeteoFixture(file);
        s.SourceElevation = 700;
        DiagnosticWind a = Fast(t, s);
        double worst = 0;
        int used = 0;
        var profile = new double[2];

        // Act
        for (int h = 0; h < hours; h++)
        {
            WeatherHour first = s.Hours[h], second = s.Hours[h + 1];
            // A degenerate profile takes the log-law fallback: no exact match.
            bool degenerate = ((WeatherHour[])[first, second]).Any(w =>
            {
                Profile.ProfileWind(Profile.BuildProfile(w, s, 700, 0), 50, profile);
                return Hypot(profile[0], profile[1]) < 1 || w.WindSpeed10 < 0.5;
            });
            if (degenerate) continue;
            used++;
            a.SetAmbient(first, second);
            a.SetTime(first.Time + 0.37 * (second.Time - first.Time));
            WeatherHour mixed = WeatherInterp.InterpolateHour(first, second, 0.37);
            var (fu, fv) = Units.WindToUV(mixed.WindSpeed10, mixed.WindDir10);
            double speed = Hypot(fu, fv);
            Winds r = FireWinds(a, t);
            for (int k = 0; k < r.U.Length; k += 97) worst = Math.Max(worst, Hypot(r.U[k] - fu, r.V[k] - fv) / Math.Max(speed, 0.5));
        }

        // Assert
        Assert.IsGreaterThan(hours / 2, used);
        Assert.IsLessThan(0.01, worst);
    }

    static (Terrain, DiagnosticWind, WeatherHour[]) Preset()
    {
        Terrain t = Flat();
        PressureLevelData Level(double hPa, double height, double temp, double rh, double speed)
            => new() { HPa = hPa, Height = height, Temperature = temp, RelativeHumidity = rh, WindSpeed = speed, WindDir = 310 };
        PressureLevelData[] levels = [Level(850, 1500, 26, 20, 14), Level(700, 3100, 12, 15, 17), Level(500, 5800, -8, 20, 22)];
        WeatherHour[] hours = [.. ((int[])[0, 1]).Select(q =>
        {
            WeatherHour w = Hour(Utc(2025, 12, 20, 3 + q), 11, 310);
            w.PressureLevels = levels;
            w.Temperature = 35;
            return w;
        })];
        WeatherSeries s = Series(700, hours);
        s.UpperAirSource = UpperAirSource.Preset;
        DiagnosticWind a = Fast(t, s);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time + 1800e3);
        return (t, a, hours);
    }

    /// What:  the fire wind on flat ground with pressure levels of a preset.
    /// Why:   the presets would give another wind than they state.
    /// ELI18: The test uses a made-up hot day. The fire wind must be the stated wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_PresetSeries_ReproducesTheForecast()
    {
        // Arrange
        var (t, a, _) = Preset();
        var (fu, fv) = Units.WindToUV(11, 310);
        double worst = 0;

        // Act
        Winds r = FireWinds(a, t);
        for (int k = 0; k < r.U.Length; k += 13) worst = Math.Max(worst, Hypot(r.U[k] - fu, r.V[k] - fv) / 11);

        // Assert
        Assert.IsLessThan(0.01, worst);
    }

    /// What:  the diagnostics of a preset series with pressure levels.
    /// Why:   the high-air danger number would be missing on preset days.
    /// ELI18: The test reads the facts about the air. They must name the preset.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Diagnostics_PresetSeries_NamesThePresetAndItsCHaines()
    {
        // Arrange
        var (_, a, _) = Preset();

        // Act
        AtmosDiagnostics d = a.Diagnostics();

        // Assert
        Assert.AreEqual(UpperAirSource.Preset, d.UpperAirSource);
        Assert.IsNotNull(d.CHaines);
    }

    /// <summary>Flat ground with a west wind and a north-south strip of fire of 10 MW/m at x = 0, 60 m wide.</summary>
    sealed class Strip
    {
        public readonly Terrain T = Flat(6000, 30, 500);
        public readonly WeatherSeries S = Series(500, Hour(Utc(2025, 1, 10, 2), 5.56, 270), Hour(Utc(2025, 1, 10, 3), 5.56, 270));
        public readonly float[] Q;
        public int N => T.Grid.Nx * T.Grid.Ny;

        public Strip()
        {
            Q = new float[N];
            for (int j = 0; j < T.Grid.Ny; j++)
                for (int i = 0; i < T.Grid.Nx; i++)
                    if (Math.Abs(T.Grid.X0 + i * 30) < 30) Q[j * T.Grid.Nx + i] = (float)(10000.0 / 60);
        }

        public DiagnosticWind Air()
        {
            DiagnosticWind a = Fast(T, S);
            a.SetAmbient(S.Hours[0], S.Hours[1]);
            a.SetTime(S.Hours[0].Time);
            return a;
        }

        public int Column(double x) => FsConv.ToInt32(FsConv.Round((x - T.Grid.X0) / 30));
    }

    /// What:  the indraft that an infinite strip of 10 MW/m induces on both sides.
    /// Why:   the fire would not pull air toward itself.
    /// ELI18: The test lights a long line of fire. Air must flow toward it from both sides.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AddFireHeat_InfiniteStrip_InducesAnIndraftFromBothSides()
    {
        // Arrange
        var strip = new Strip();
        DiagnosticWind a = strip.Air();
        int j = strip.T.Grid.Ny >> 1;

        // Act
        a.AddFireHeat(strip.T.Grid, strip.Q, new float[strip.N]);
        double west = PyroUp(a)[j * strip.T.Grid.Nx + strip.Column(-300)];
        double east = PyroUp(a)[j * strip.T.Grid.Nx + strip.Column(300)];

        // Assert
        Assert.IsTrue(west > 2.4 && west < 3.3, $"west {west}");
        Assert.IsTrue(east < -2.4 && east > -3.3, $"east {east}");
    }

    static (DiagnosticWind, DiagnosticWind, List<double>) Pulsed(Strip strip)
    {
        DiagnosticWind a = strip.Air();
        DiagnosticWind? b = null;
        int kW = (strip.T.Grid.Ny >> 1) * strip.T.Grid.Nx + strip.Column(-300);
        float[] pulse = strip.Q.Select(q => 4 * q).ToArray(), zero = new float[strip.N];
        var samples = new List<double>();
        for (int step = 0; step < 240; step++)
        {
            float[] heat = step % 4 == 0 ? pulse : zero;
            a.AddFireHeat(strip.T.Grid, heat, zero);
            b?.AddFireHeat(strip.T.Grid, heat, zero);
            a.Step(10);
            b?.Step(10);
            if (step >= 180 && step % 6 == 0) samples.Add(PyroUp(a)[kW]);
            if (step == 150)
            {
                b = strip.Air();
                b.Restore(a.Checkpoint());
            }
        }
        return (a, b!, samples);
    }

    /// What:  the indraft of a strip that burns one step in four at four times the heat.
    /// Why:   the indraft would swing between nothing and full at each solve.
    /// ELI18: The test makes the fire pulse. The air flow must stay steady.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_PulsedStrip_GivesASteadyIndraft()
    {
        // Arrange
        var strip = new Strip();

        // Act
        var (_, _, samples) = Pulsed(strip);
        double mean = samples.Average();

        // Assert
        Assert.IsTrue(mean > 2.4 && mean < 3.3, $"mean {mean}");
        Assert.IsLessThan(0.25 * mean, samples.Max() - samples.Min());
    }

    /// What:  a copy restored from a checkpoint in the middle of a pulsed strip.
    /// Why:   a replayed history would differ from the live run.
    /// ELI18: The test saves the air and loads it in a new object. Both must stay equal.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Restore_MidPulse_GivesTheSamePotentialWind()
    {
        // Arrange
        var strip = new Strip();

        // Act
        var (a, b, _) = Pulsed(strip);

        // Assert
        CollectionAssert.AreEqual(PyroUp(a), PyroUp(b));
    }

    static (Winds On, Winds Off, int Head, int Back) HeadCorrection()
    {
        var strip = new Strip();
        DiagnosticWind a = strip.Air();
        a.AddFireHeat(strip.T.Grid, strip.Q, new float[strip.N]);
        FireWindContextExt ctx = Context(strip.T);
        ctx.FirePowerW = 1e10;
        for (int k = 0; k < strip.N; k++) ctx.FrontDist[k] = (float)Math.Abs(strip.T.Grid.X0 + k % strip.T.Grid.Nx * 30);
        Winds on = FireWinds(a, strip.T, ctx);
        a.SetCoupling(0);
        Winds off = FireWinds(a, strip.T, ctx);
        int j = strip.T.Grid.Ny >> 1;
        return (on, off, j * strip.T.Grid.Nx + strip.Column(150), j * strip.T.Grid.Nx + strip.Column(-150));
    }

    /// What:  the wind ahead of the head of the fire with and without coupling.
    /// Why:   the head would run faster or slower than the fire model states.
    /// ELI18: The test turns the fire wind off and on. The wind ahead of the fire must not change.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_HeadSide_KeepsTheSpeed()
    {
        // Arrange
        var c = HeadCorrection();

        // Act
        double change = Math.Abs((double)c.On.U[c.Head] - c.Off.U[c.Head]);

        // Assert
        Assert.IsLessThan(0.05 * c.Off.U[c.Head], change);
    }

    /// What:  the wind behind the fire with and without coupling.
    /// Why:   the back of the fire would not feel the indraft.
    /// ELI18: The test looks behind the fire. With the fire wind the flow toward the fire is stronger.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_UpwindSide_GainsTheIndraft()
    {
        // Arrange
        var c = HeadCorrection();

        // Act
        var (on, off, induced) = ((double)c.On.U[c.Back], (double)c.Off.U[c.Back], (double)c.Off.Iu[c.Back]);

        // Assert
        Assert.IsGreaterThan(off + 1, on);
        Assert.AreEqual(0, induced);
    }

    /// What:  the background wind output with and without coupling.
    /// Why:   the fire terms would be counted twice.
    /// ELI18: The test reads the wind without the fire. It must not change with the fire.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_Background_CarriesNoFireTerm()
    {
        // Arrange
        var c = HeadCorrection();

        // Act
        double on = c.On.Bu[c.Head];

        // Assert
        Assert.AreEqual(c.Off.Bu[c.Head], on, 5e-7);
    }

    static (double Valley, double Ridge) Gorge(double dTheta)
    {
        Terrain gorge = Analytic(6000, 30, (_, y) => 1000 - 500 * Math.Exp(-(y * y) / (2.0 * 350 * 350)));
        double t0 = Utc(2025, 3, 15, 17);
        WeatherSeries s = Series(1000, Hour(t0, 10, 0), Hour(t0 + 3600e3, 10, 0));
        DiagnosticWind a = Fast(gorge, s);
        a.SetAmbient(s.Hours[0], s.Hours[1]);
        a.SetTime(t0);
        a.SetSurfaceHeating(Sun(gorge, t0), s.Hours[0], 20, Night(dTheta));
        FireWindContextExt ctx = Context(gorge);
        ctx.SlopeFlowOn = false;
        Winds r = FireWinds(a, gorge, ctx);
        GridSpec g = gorge.Grid;
        int valley = (g.Ny >> 1) * g.Nx + (g.Nx >> 1), ridge = 10 * g.Nx + (g.Nx >> 1);
        return (Hypot(r.U[valley], r.V[valley]), Hypot(r.U[ridge], r.V[ridge]));
    }

    /// What:  the valley-floor wind under a 10 m/s ridge wind before sunrise.
    /// Why:   a night fire in a valley would feel the ridge wind.
    /// ELI18: The test makes a cold night in a deep valley. The valley must be calm and the ridge windy.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_ColdNight_DecouplesTheValleyFloor()
    {
        // Arrange
        double dTheta = 5;

        // Act
        var (valley, ridge) = Gorge(dTheta);

        // Assert
        Assert.IsGreaterThan(8, ridge);
        Assert.IsLessThan(2, valley);
    }

    /// What:  the valley-floor wind without a cold pool.
    /// Why:   valleys would stay calm by day.
    /// ELI18: The test removes the cold air. The valley wind must be much stronger.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_NoColdPool_DoesNotDecouple()
    {
        // Arrange
        double night = Gorge(5).Valley;

        // Act
        double day = Gorge(0).Valley;

        // Assert
        Assert.IsGreaterThan(night * 2, day);
    }

    /// What:  the slope flow on a north face on a calm night.
    /// Why:   a night fire would not be pushed downhill.
    /// ELI18: The test cools a hill at night. The air must flow down the hill.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_CalmNight_FlowsDownTheSlope()
    {
        // Arrange
        Terrain ridge = Analytic(6000, 30, (_, y) => 400 + 400 * Math.Exp(-(y * y) / (2.0 * 700 * 700)));
        double t0 = Utc(2025, 3, 15, 17);
        WeatherSeries calm = Series(800, Hour(t0, 0.5, 90), Hour(t0 + 3600e3, 0.5, 90));
        DiagnosticWind a = Fast(ridge, calm);
        a.SetAmbient(calm.Hours[0], calm.Hours[1]);
        a.SetTime(t0);
        a.SetSurfaceHeating(Sun(ridge, t0), calm.Hours[0], 20, Night(0));
        GridSpec g = ridge.Grid;
        int north = FsConv.ToInt32(FsConv.Round((700 - g.Y0) / 30)) * g.Nx + (g.Nx >> 1);

        // Act
        Winds r = FireWinds(a, ridge);
        AtmosDiagnostics d = a.Diagnostics();

        // Assert
        Assert.IsGreaterThan(0.5, (double)r.V[north]);
        Assert.IsGreaterThan(0.5, (double)d.SlopeFlow[north]);
        Assert.IsLessThan(0, (double)d.HeatFlux[north]);
    }

    static (Terrain, DiagnosticWind, WeatherHour[]) Hills()
    {
        Terrain t = Analytic(4000, 40, (x, y) => 500 + 200 * Math.Sin(x / 700) * Math.Cos(y / 900));
        WeatherHour[] hours = [.. ((int[])[0, 1, 2]).Select(q => Hour(Utc(2025, 1, 5, q), 6 + q, 250 + 40 * q))];
        DiagnosticWind a = Fast(t, Series(500, hours), 4000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time + 900e3);
        a.SetSurfaceHeating(Sun(t, hours[0].Time), hours[0], 30, Night(0));
        return (t, a, hours);
    }

    /// What:  the fire wind after a restore, against the fire wind of the first pass.
    /// Why:   going back in the history would give another fire.
    /// ELI18: The test saves the air, goes on, goes back and goes on again. Both results must be equal.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Restore_ThenSameCalls_GivesTheSameFireWind()
    {
        // Arrange
        var (t, a, hours) = Hills();
        object checkpoint = a.Checkpoint();
        Winds Later()
        {
            a.SetAmbient(hours[1], hours[2]);
            a.SetTime(hours[1].Time + 1200e3);
            a.Step(10);
            return FireWinds(a, t);
        }
        Winds first = Later();

        // Act
        a.Restore(checkpoint);
        Winds second = Later();

        // Assert
        CollectionAssert.AreEqual(first.U, second.U);
        CollectionAssert.AreEqual(first.V, second.V);
    }

    /// What:  the shape of the view of the fast tier.
    /// Why:   the screens would read the diagnosed wind in the wrong frame.
    /// ELI18: The test reads the picture of the air. It holds wind only, on levels that follow the ground.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_FastTier_PublishesTheWindOnTheNativeLevels()
    {
        // Arrange
        var (_, a, _) = Hills();

        // Act
        AtmosphereView v = a.View();

        // Assert
        Assert.AreEqual((AtmosphereViewKind.Diagnosed, AirLayout.TerrainFollowing), (v.Kind, v.Layout));
        Assert.AreEqual((v.Grid.Nx * v.Grid.Ny * v.Nz, 0, 0, v.Grid.Nx * v.Grid.Ny), (v.U.Length, v.ThetaAnomaly.Length, v.Smoke.Length, v.SurfaceU.Length));
    }

    /// What:  the spin-up flag and the stable step of the fast tier.
    /// Why:   the simulation would wait for a spin-up that never ends.
    /// ELI18: The test asks two facts about the simple air. It needs no warm-up and steps 10 s.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void MaxStableDt_FastTier_IsTenSecondsWithoutSpinUp()
    {
        // Arrange
        var (_, a, _) = Hills();

        // Act
        var facts = (a.SpunUp, a.MaxStableDt());

        // Assert
        Assert.AreEqual((false, 10.0), facts);
    }
}
