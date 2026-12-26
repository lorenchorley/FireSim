// Port of src/atmosphere/atmosphere.test.ts, one behaviour per test, with its limits.
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

// Inside the namespace, so that the name wins over the namespace Fs.Solver.Terrain.
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class AtmosphereTests
{
    private static Atmosphere.Atmosphere Make(Terrain t, WeatherSeries s, double extent, TerrainHiRes? hiRes = null) =>
        new(t, hiRes, FuelDouble(t.Grid), Features(t), QualityTier.Standard, extent, s, new Rng(3));

    private static void Spin(Atmosphere.Atmosphere a, double seconds)
    {
        double t = 0;
        while (t < seconds)
        {
            double dt = Math.Min(a.MaxStableDt(), seconds - t);
            a.Step(dt);
            t += dt;
        }
    }

    private static Atmosphere.Atmosphere Hill(double height, double sigma, double speed, out Terrain t)
    {
        t = Analytic(4000, 40, (x, y) => 500 + height * FsMath.Exp(-(x * x + y * y) / (2 * sigma * sigma)));
        WeatherHour[] hours = [Hour(UtcMs(2025, 1, 5, 0), speed, 270), Hour(UtcMs(2025, 1, 5, 1), speed, 270)];
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 4000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        return a;
    }

    /// <summary>
    /// What:  over flat ground, the 10 m wind the fire gets stays within 1 % of the forecast after a 900 s spin-up, with and without coupling.
    /// Why:   the 3-D air could change the forecast wind and every fire would spread at the wrong speed.
    /// ELI18: The ground is flat. The air must give the fire the same wind as the weather forecast.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_FlatTerrainForecast_KeepsTheForecastWind()
    {
        // Arrange
        Terrain t = Flat(6000, 30, 715);
        WeatherSeries s = OpenMeteo("openmeteo-forecast-katoomba.json");
        s.SourceElevation = 715;
        Atmosphere.Atmosphere a = Make(t, s, 6000);
        WeatherHour first = s.Hours[14], second = s.Hours[15];
        a.SetAmbient(first, second);
        a.SetTime(first.Time);
        Spin(a, 900);
        var (fu, fv) = Units.WindToUV(first.WindSpeed10, first.WindDir10);
        double speed = FsMath.Hypot(fu, fv), worst = 0;

        // Act
        foreach (double coupling in (double[])[0, 1])
        {
            a.SetCoupling(coupling);
            Winds r = FireWinds(a, t);
            for (int k = 0; k < r.U.Length; k += 37) worst = Math.Max(worst, FsMath.Hypot(r.U[k] - fu, r.V[k] - fv) / speed);
        }

        // Assert
        Assert.IsTrue(a.SpunUp);
        Assert.IsLessThan(0.01, worst);
    }

    /// <summary>
    /// What:  under 500 W/m² of sun for two hours over flat ground, the wind for the fire stays within 3 % of the forecast.
    /// Why:   a uniform buoyancy once drove the wind to two and a half times the forecast.
    /// ELI18: The sun heats flat ground. The wind must not grow by itself.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_HeatedFlatTerrain_KeepsTheForecastWind()
    {
        // Arrange
        Terrain t = Flat(6000, 30, 500);
        double t0 = UtcMs(2025, 12, 20, 2);
        WeatherHour[] hours = [.. Enumerable.Range(0, 3).Select(q => Hour(t0 + q * 3.6e6, 5.6, 270, temperature: 34, relativeHumidity: 18))];
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 6000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0);
        a.SetSurfaceHeating(Solar.Insolation(t, t0), hours[0], 100, Night());
        var (fu, fv) = Units.WindToUV(5.6, 270);
        double worst = 0;

        // Act
        for (int q = 0; q < 4; q++)
        {
            Spin(a, 1800);
            a.SetTime(t0 + (q + 1) * 1800e3);
            Winds r = FireWinds(a, t);
            for (int k = 0; k < r.U.Length; k += 17) worst = Math.Max(worst, FsMath.Hypot(r.U[k] - fu, r.V[k] - fv) / 5.6);
        }

        // Assert
        Assert.IsLessThan(0.03, worst);
    }

    private static Atmosphere.Atmosphere KatoombaWindy(out Terrain terrain, out double t0)
    {
        var (t, hiRes) = Katoomba();
        WeatherHour[] hours = [Hour(UtcMs(2025, 10, 15, 1), 8, 290), Hour(UtcMs(2025, 10, 15, 2), 8, 300)];
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 715), 6000, hiRes);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        a.SetSurfaceHeating(Solar.Insolation(t, hours[0].Time), hours[0], 60, Night());
        terrain = t;
        t0 = hours[0].Time;
        return a;
    }

    /// <summary>
    /// What:  over the real Katoomba ground, the projection leaves a relative residual under 1e-3.
    /// Why:   air that is not free of divergence makes mass from nothing and the wind grows or dies.
    /// ELI18: Air does not appear or disappear. The model must keep this true.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_KatoombaDem_ProjectionLeavesLittleDivergence()
    {
        // Arrange
        Atmosphere.Atmosphere a = KatoombaWindy(out _, out double t0);
        a.TrackDivergence = true;
        Spin(a, 300);
        a.SetTime(t0 + 600e3);

        // Act
        for (int q = 0; q < 5; q++) a.Step(8);

        // Assert
        Assert.IsLessThan(1e-3, a.LastProjection.RelResidual);
    }

    /// <summary>
    /// What:  after a restore, the same steps give the same wind for the fire and the same theta, bit for bit.
    /// Why:   a field that the checkpoint forgets makes a rewound run differ from the first run.
    /// ELI18: We save the air, we go on, we go back to the save and we go on again. We must get the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Restore_ThenStep_SameBits()
    {
        // Arrange
        Atmosphere.Atmosphere a = KatoombaWindy(out Terrain terrain, out double t0);
        Spin(a, 300);
        object checkpoint = a.Checkpoint();
        a.SetTime(t0 + 600e3);
        for (int q = 0; q < 5; q++) a.Step(8);
        float[] wind = FireWinds(a, terrain).U;
        float[] theta = (float[])a.State.Theta.Clone();

        // Act
        a.Restore(checkpoint);
        a.SetTime(t0 + 600e3);
        for (int q = 0; q < 5; q++) a.Step(8);
        float[] windAgain = FireWinds(a, terrain).U;

        // Assert
        Assert.IsNull(Recorded.Diff(wind, windAgain), "U_fire: " + Recorded.Diff(wind, windAgain));
        Assert.IsNull(Recorded.Diff(theta, a.State.Theta), "theta: " + Recorded.Diff(theta, a.State.Theta));
    }

    /// <summary>
    /// What:  with a coupling of 0 the fire-induced wind is zero everywhere, under a strong fire.
    /// Why:   a user who switches the coupling off would still get the wind of the fire.
    /// ELI18: With coupling off, the fire does not change the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_CouplingZero_NoFireInducedWind()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(150, 500, 6, out Terrain t);
        Spin(a, 120);
        a.SetCoupling(0);
        int n = t.Grid.Nx * t.Grid.Ny;

        // Act
        Winds r = FireWinds(a, t, Context(t, firePowerW: 1e9, frontDist: new float[n]));

        // Assert
        for (int k = 0; k < n; k += 11) Assert.AreEqual(0f, r.IndU[k]);
    }

    /// <summary>
    /// What:  the view keeps the model's own terrain-following levels and holds the model's wind under a hill.
    /// Why:   the 3-D pictures would show no wind under hill tops, as an older flat resample did.
    /// ELI18: The picture of the air must follow the ground. There must be wind above the hill.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_HillInTheWind_TerrainFollowingWithTheModelWind()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(150, 500, 6, out _);
        Spin(a, 120);
        int hill = (a.Grid.Ny >> 1) * a.Grid.Nx + (a.Grid.Nx >> 1);

        // Act
        AtmosphereView v = a.View();

        // Assert
        Assert.AreEqual(a.Grid.Nz, v.Nz);
        Assert.HasCount(a.Grid.Plane * a.Grid.Nz, v.U);
        Assert.AreEqual(a.Grid.ZetaC[0], v.Levels[0], 1e-4);
        Assert.AreEqual(AirLayout.TerrainFollowing, v.Layout);
        Assert.AreEqual(AtmosphereViewKind.Prognostic, v.Kind);
        Assert.AreEqual(a.Grid.Hp, v.TopM);
        Assert.AreEqual(a.Grid.ZMin, v.BaseM);
        Assert.IsGreaterThan(100f, v.TerrainHeight[hill]);
        Assert.AreEqual(a.State.Uc[hill], v.U[hill]);
        Assert.IsGreaterThan(0.0, FsMath.Hypot(v.U[hill], v.V[hill]));
    }

    /// <summary>
    /// What:  before the 900 s of spin-up, the diagnostics say the air is not spun up and give a finite Froude number.
    /// Why:   the app would show air that is not ready as ready.
    /// ELI18: The air needs time to start. The report must say that it is not ready yet.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Diagnostics_BeforeSpinUp_NotSpunUp()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(150, 500, 6, out _);
        Spin(a, 120);

        // Act
        AtmosDiagnostics d = a.Diagnostics();

        // Assert
        Assert.IsFalse(d.SpunUp);
        Assert.IsTrue(double.IsFinite(d.FrH));
    }

    /// <summary>
    /// What:  the turbulence sampled above a hill in the wind is positive, horizontally and vertically.
    /// Why:   embers would fly in smooth air and land in a line.
    /// ELI18: Real wind is not smooth. The model must say how rough it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SampleTurb_HillInTheWind_PositiveTurbulence()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(150, 500, 6, out _);
        Spin(a, 120);
        var turb = new float[3];

        // Act
        a.SampleTurb(0, 0, 50, turb);

        // Assert
        Assert.IsGreaterThan(0f, turb[0]);
        Assert.IsGreaterThan(0f, turb[2]);
    }

    /// <summary>
    /// What:  before any step, the step length is the upper clamp and <c>StepLimit</c> says so (2).
    /// Why:   the engine statistics would name a wind bound when there is no wind.
    /// ELI18: With no wind, only the largest step length stops the step.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void StepLimit_BeforeAnyStep_UpperClamp()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(300, 600, 12, out _);

        // Act
        int limit = a.StepLimit();
        double dt = a.MaxStableDt();

        // Assert
        Assert.AreEqual(2, limit);
        Assert.AreEqual(AtmosParams.DtMax, dt);
    }

    /// <summary>
    /// What:  over 40 steps, the bound <c>StepLimit</c> names is the one <c>MaxStableDt</c> used, with the wind maxima it shows.
    /// Why:   the engine statistics would blame the wrong wind for short steps.
    /// ELI18: The model says why its step is short. The reason must agree with the numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void StepLimit_HillInAStrongWind_NamesTheBoundUsed()
    {
        // Arrange
        Atmosphere.Atmosphere a = Hill(300, 600, 12, out _);
        var bad = new List<string>();

        // Act
        for (int q = 0; q < 40; q++)
        {
            a.Step(Math.Min(a.MaxStableDt(), 10));
            int limit = a.StepLimit();
            double dt = a.MaxStableDt();
            double h = AtmosParams.Courant * (a.Grid.Dx / Math.Max(a.MaxWindH, 1e-6));
            bool agrees = limit == 2 ? dt == AtmosParams.DtMax
                : limit == 0 ? Math.Abs(dt - Math.Min(AtmosParams.DtMax, Math.Max(AtmosParams.DtMin, h))) < 1e-9
                : h >= dt - 1e-9;
            if (!agrees || !(a.MaxWindH > 0) || !(a.MaxWindV >= 0)) bad.Add($"step {q}: limit {limit}, dt {dt}, horizontal bound {h}");
        }

        // Assert
        Assert.AreEqual("", string.Join("; ", bad));
        Assert.IsGreaterThan(5.0, a.MaxWindH);
    }
}
