// Port of the 3-D tests of src/atmosphere/physics.test.ts (spec §8.11, §15 V6/V7/V21), one behaviour per test, with its limits.
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

// Inside the namespace, so that the name wins over the namespace Fs.Solver.Terrain.
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class AtmospherePhysicsTests
{
    private static Atmosphere.Atmosphere Make(Terrain t, WeatherSeries s, double extent, TerrainHiRes? hiRes = null, FuelMap? fuel = null) =>
        new(t, hiRes, fuel ?? FuelDouble(t.Grid), Features(t), QualityTier.Standard, extent, s, new Rng(5));

    private static FuelMap Grass(Terrain t) => FuelDouble(t.Grid, FuelType.Grassland, 0, 0);

    private static WeatherHour[] Hours(int count, double t0, double speed, double from, double temperature = 20) =>
        [.. Enumerable.Range(0, count).Select(q => Hour(t0 + q * 3600e3, speed, from, temperature))];

    private static double Fastest(AtmosphereState s)
    {
        double m = 0;
        for (int q = 0; q < s.Uc.Length; q++) m = Math.Max(m, Math.Sqrt((double)s.Uc[q] * s.Uc[q] + (double)s.Vc[q] * s.Vc[q] + (double)s.Wc[q] * s.Wc[q]));
        return m;
    }

    private static double Speed(Winds r, int k) => FsMath.Hypot(r.U[k], r.V[k]);

    /// <summary>
    /// What:  stratified air at rest over the real Katoomba ground, with no sun and no fire, stays at rest for one hour.
    /// Why:   a wrong slope term would make wind from nothing over every hill.
    /// ELI18: Nothing pushes the air. The air must not move.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_RestingAirOverKatoomba_StaysAtRest()
    {
        // Arrange
        var (terrain, hiRes) = Katoomba();
        double t0 = UtcMs(2025, 6, 15, 15);
        WeatherHour[] hours = Hours(2, t0, 0, 0, 5);
        Atmosphere.Atmosphere a = Make(terrain, AirTestKit.Series(hours, 715), 6000, hiRes);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0);

        // Act
        RunFor(a, 3600);

        // Assert
        double m = Fastest(a.State);
        foreach (float th in a.State.Theta) m = Math.Max(m, Math.Abs(th));
        Assert.IsLessThan(1e-6, m);
    }

    /// <summary>
    /// What:  a 5 K cold pool in the valley loses less than 1 K in three hours and drains more slowly than 3 m/s.
    /// Why:   the model could mix away the night inversion, and the night fire would get the day wind.
    /// ELI18: Cold air sits in the valley at night. It must stay there.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_ColdPoolOverKatoomba_KeepsTheInversion()
    {
        // Arrange
        var (terrain, hiRes) = Katoomba();
        double t0 = UtcMs(2025, 6, 15, 15);
        WeatherHour[] hours = Hours(4, t0, 0, 0, 5);
        Atmosphere.Atmosphere a = Make(terrain, AirTestKit.Series(hours, 715), 6000, hiRes);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0);
        a.SetNightState(Night(5));
        Initialise(a);
        double start = a.Diagnostics().Inversion.DTheta, fastest = 0;

        // Act
        for (int h = 1; h <= 3; h++)
        {
            RunFor(a, 3600);
            a.SetAmbient(hours[h], hours[Math.Min(3, h + 1)]);
            a.SetTime(t0 + h * 3600e3);
            fastest = Math.Max(fastest, Fastest(a.State));
        }

        // Assert
        Inversion end = a.Diagnostics().Inversion;
        Assert.IsGreaterThan(4.5, start);
        Assert.IsTrue(end.Present);
        Assert.IsLessThan(1.0, start - end.DTheta);
        Assert.IsLessThan(3.0, fastest);
    }

    /// <summary>
    /// What:  the wind at the crest of a gentle Gaussian hill speeds up by 1.6·h/L, within 30 %.
    /// Why:   ridge tops would burn as slowly as flat ground.
    /// ELI18: Wind goes faster over a hill. The model must add the right amount.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_GaussianHill_SpeedsUpAtTheCrest()
    {
        // Arrange
        const double h = 150, halfWidth = 1000;
        double sig = halfWidth / Math.Sqrt(2 * FsMath.Log(2));
        Terrain t = Analytic(9000, 30, (x, y) => 500 + h * FsMath.Exp(-(x * x + y * y) / (2 * sig * sig)));
        WeatherHour[] hours = Hours(2, UtcMs(2025, 1, 5, 3), 8, 270);
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 9000, null, Grass(t));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        RunFor(a, 1800);

        // Act
        Winds r = FireWinds(a, t, Context(t, slopeFlowOn: false));

        // Assert
        double upwind = Speed(r, CellAt(t, -4000, 0));
        double speedUp = (Speed(r, CellAt(t, 0, 0)) - upwind) / upwind;
        double target = 1.6 * h / halfWidth;
        Assert.IsGreaterThan(0.7 * target, speedUp);
        Assert.IsLessThan(1.3 * target, speedUp);
    }

    private static Atmosphere.Atmosphere SteepRidge(out Terrain t)
    {
        t = Analytic(6000, 30, (x, _) => 400 + 450 * FsMath.Exp(-(x * x) / (2 * 450 * 450)));
        WeatherHour[] hours = Hours(2, UtcMs(2025, 1, 5, 3), 10, 270);
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 400), 6000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        RunFor(a, 1800);
        return a;
    }

    /// <summary>
    /// What:  over a steep ridge the wind speeds up on the crest and slows strongly on the lee slope.
    /// Why:   the fire would run down a lee slope as fast as it runs over the crest.
    /// ELI18: Behind a sharp ridge the wind is weak. The model must show this.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_SteepRidge_LeeWake()
    {
        // Arrange
        Atmosphere.Atmosphere a = SteepRidge(out Terrain t);

        // Act
        Winds r = FireWinds(a, t, Context(t, slopeFlowOn: false));

        // Assert
        float At(double x) => r.U[CellAt(t, x, 0)];
        Assert.IsGreaterThan(1.4 * At(-2500), At(0));
        Assert.IsLessThan(0.4 * At(0), At(900));
    }

    /// <summary>
    /// What:  with a full separation weight on a lee cell, the wind for the fire blows back up the slope at 0.3 of the ridge wind.
    /// Why:   the eddy behind a ridge, which carries fire up lee slopes, would be lost.
    /// ELI18: Behind a sharp ridge the air can turn back. The model must turn the wind there.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_SeparationWeightOnTheLee_ReversesTheWind()
    {
        // Arrange
        Atmosphere.Atmosphere a = SteepRidge(out Terrain t);
        var sep = new float[t.Grid.Nx * t.Grid.Ny];
        int lee = CellAt(t, 500, 0);
        sep[lee] = 1;

        // Act
        Winds r = FireWinds(a, t, Context(t, slopeFlowOn: false, sep: sep));

        // Assert
        Assert.IsLessThan(0f, r.U[lee]);
        if (float.IsFinite(r.Ridge[lee])) Assert.AreEqual(-0.3 * r.Ridge[lee], r.U[lee], 0.05);
    }

    /// <summary>
    /// What:  a 0.5 K warm bubble rises more than 50 m in 300 s, with a symmetric updraft.
    /// Why:   buoyancy or the grid could be skewed, and every plume would lean for no reason.
    /// ELI18: Warm air goes up. In calm air it goes straight up, the same on all sides.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_WarmBubble_RisesSymmetrically()
    {
        // Arrange
        Terrain t = Flat(4000, 40, 500);
        WeatherHour[] hours = Hours(2, UtcMs(2025, 1, 5, 3), 0, 270);
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 4000, null, Grass(t));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        Initialise(a);
        AtmosGrid g = a.Grid;
        float[] th = a.State.Theta;
        double xc = g.Grid.X0 + (g.Nx - 1) / 2.0 * g.Dx, yc = g.Grid.Y0 + (g.Ny - 1) / 2.0 * g.Dx;
        for (int k = 0; k < g.Nz; k++)
            for (int j = 0; j < g.Ny; j++)
                for (int i = 0; i < g.Nx; i++)
                {
                    double x = (g.Grid.X0 + i * g.Dx - xc) / 300, y = (g.Grid.Y0 + j * g.Dx - yc) / 300, z = (g.ZetaC[k] - 400) / 200;
                    double r = Math.Sqrt(x * x + y * y + z * z);
                    if (r < 1) th[k * g.Plane + j * g.Nx + i] = (float)(0.5 * FsMath.Pow(FsMath.Cos(Math.PI * r / 2), 2));
                }
        double Centroid()
        {
            float[] now = a.State.Theta;
            double s = 0, sz = 0;
            for (int k = 0; k < g.Nz; k++)
                for (int c = 0; c < g.Plane; c++)
                    if (now[k * g.Plane + c] > 0.02)
                    {
                        s += now[k * g.Plane + c];
                        sz += now[k * g.Plane + c] * g.ZetaC[k];
                    }
            return sz / s;
        }
        double z0 = Centroid();

        // Act
        RunFor(a, 300);

        // Assert
        float[] w = a.State.Wc;
        double asymmetry = 0, up = 0;
        for (int k = 0; k < g.Nz; k++)
            for (int j = 0; j < g.Ny; j++)
                for (int i = 0; i < g.Nx; i++)
                {
                    int q = k * g.Plane + j * g.Nx + i;
                    double mirrorX = w[k * g.Plane + j * g.Nx + (g.Nx - 1 - i)], mirrorY = w[k * g.Plane + (g.Ny - 1 - j) * g.Nx + i];
                    asymmetry = Math.Max(asymmetry, Math.Max(Math.Abs(w[q] - mirrorX), Math.Abs(w[q] - mirrorY)));
                    up = Math.Max(up, w[q]);
                }
        Assert.IsGreaterThan(z0 + 50, Centroid());
        Assert.IsGreaterThan(0.5, up);
        Assert.IsLessThan(1e-4 * up, asymmetry);
    }

    /// <summary>A 150 m disc of 100 kW/m² on flat grass, stepped 60 times with its heat.</summary>
    private sealed record Plume7GW(Atmosphere.Atmosphere Air, Terrain Terrain, double PowerW, float[] FrontDist)
    {
        public int West => CellAt(Terrain, -400, 0);
        public int North => CellAt(Terrain, 0, 400);
        public int South => CellAt(Terrain, 0, -400);

        public FireWindContextExt Ctx() => Context(Terrain, slopeFlowOn: false, firePowerW: PowerW, frontDist: FrontDist);

        public static Plume7GW Burn()
        {
            Terrain t = Flat(6000, 30, 500);
            WeatherHour[] hours = Hours(2, UtcMs(2025, 1, 5, 3), 3, 270);
            Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 6000, null, Grass(t));
            a.SetAmbient(hours[0], hours[1]);
            a.SetTime(hours[0].Time);
            GridSpec fg = t.Grid;
            int n = fg.Nx * fg.Ny;
            var q = new float[n];
            var front = new float[n];
            double power = 0;
            for (int j = 0; j < fg.Ny; j++)
                for (int i = 0; i < fg.Nx; i++)
                {
                    double r = FsMath.Hypot(fg.X0 + i * 30, fg.Y0 + j * 30);
                    if (r < 150) q[j * fg.Nx + i] = 100;
                    front[j * fg.Nx + i] = (float)Math.Max(0, r - 150);
                    power += (double)q[j * fg.Nx + i] * 900 * 1000;
                }
            for (int s = 0; s < 60; s++)
            {
                a.AddFireHeat(fg, q, new float[n]);
                a.Step(Math.Min(a.MaxStableDt(), 10));
            }
            return new Plume7GW(a, t, power, front);
        }
    }

    /// <summary>
    /// What:  a 7 GW fire makes an updraft over 5 m/s, and the diagnostics give its power.
    /// Why:   the fire heat could stop reaching the air and there would be no plume.
    /// ELI18: A big fire makes hot air that goes up fast.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AddFireHeat_SevenGigawattFire_StrongUpdraft()
    {
        // Arrange
        Plume7GW f = Plume7GW.Burn();

        // Act
        AtmosDiagnostics d = f.Air.Diagnostics();

        // Assert
        Assert.IsGreaterThan(5.0, d.MaxUpdraft);
        Assert.AreEqual(f.PowerW / 1e6, d.FirePowerMW, 0.5);
    }

    /// <summary>
    /// What:  at the ground around a 7 GW fire, the fire-induced wind blows toward the fire.
    /// Why:   the fire would not feel its own indraft, which changes how it spreads.
    /// ELI18: Hot air goes up and new air comes in from the sides to replace it.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_SevenGigawattFire_IndraftTowardTheFire()
    {
        // Arrange
        Plume7GW f = Plume7GW.Burn();

        // Act
        Winds r = FireWinds(f.Air, f.Terrain, f.Ctx());

        // Assert
        Assert.IsGreaterThan(0.1f, r.IndU[f.West]);
        Assert.IsLessThan(-0.1f, r.IndV[f.North]);
        Assert.IsGreaterThan(0.1f, r.IndV[f.South]);
    }

    /// <summary>
    /// What:  at a head cell, the fire-induced wind along the outward normal is removed and nothing else changes.
    /// Why:   the head would be pushed by its own indraft a second time, or other cells would lose their indraft.
    /// ELI18: At the head of the fire we take away one part of the wind. The other parts stay.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_HeadCell_RemovesTheOutwardComponent()
    {
        // Arrange
        Plume7GW f = Plume7GW.Burn();
        Winds r = FireWinds(f.Air, f.Terrain, f.Ctx());
        int n = f.Terrain.Grid.Nx * f.Terrain.Grid.Ny;
        var head = new byte[n];
        var hx = new float[n];
        head[f.West] = 1;
        hx[f.West] = -1;
        FireWindContextExt ctx = f.Ctx();
        ctx.HeadMask = head;
        ctx.HeadDirX = hx;
        ctx.HeadDirY = new float[n];

        // Act
        Winds rh = FireWinds(f.Air, f.Terrain, ctx);

        // Assert
        Assert.IsLessThan(1e-6f, Math.Abs(rh.IndU[f.West]));
        Assert.AreEqual(r.IndV[f.West], rh.IndV[f.West], 1e-6f);
        Assert.AreEqual(r.U[f.West] - r.IndU[f.West], rh.U[f.West], 1e-5f);
        Assert.AreEqual(r.IndV[f.North], rh.IndV[f.North]);
    }

    /// <summary>
    /// What:  after the coupling is switched off, a burning fire induces no wind.
    /// Why:   the one-way mode would still pull the wind toward the fire.
    /// ELI18: With coupling off, the fire does not pull the air.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_CouplingSwitchedOff_NoIndraft()
    {
        // Arrange
        Plume7GW f = Plume7GW.Burn();
        f.Air.SetCoupling(0);

        // Act
        Winds r = FireWinds(f.Air, f.Terrain, f.Ctx());

        // Assert
        Assert.AreEqual(0f, r.IndU[f.West]);
    }

    /// <summary>
    /// What:  the heat of one burning cell ends up in the air: the energy gained is the convective share of the fire's, within 10 %.
    /// Why:   a wrong volume, density or share would make plumes too weak or too strong.
    /// ELI18: The heat that goes into the air must be the heat that the fire gives.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AddFireHeat_OneBurningCell_ConservesEnergy()
    {
        // Arrange
        Terrain t = Flat(3000, 30, 500);
        WeatherHour[] hours = Hours(2, UtcMs(2025, 1, 5, 3), 0, 270);
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 500), 3000, null, Grass(t));
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        Initialise(a);
        int n = t.Grid.Nx * t.Grid.Ny;
        var q = new float[n];
        q[CellAt(t, 0, 0)] = 50;
        const double dt = 3;

        // Act
        a.AddFireHeat(t.Grid, q, new float[n]);
        a.Step(dt);

        // Assert
        AtmosGrid g = a.Grid;
        BackgroundProfile p = Profile.BuildProfile(hours[0], AirTestKit.Series(hours, 500), g.ZMin, g.Relief);
        float[] z = Heights(a), th = a.State.Theta;
        double energy = 0;
        for (int o = 0; o < g.N; o++)
        {
            int c = o % g.Plane, k = (o - c) / g.Plane;
            double pressure = Profile.PressureAt(p, z[o]);
            double pi = FsMath.Pow(pressure / 1000, 0.2857);
            double temperature = (th[o] + 300.0) * pi;
            double rho = pressure * 100 / (287 * temperature);
            energy += rho * Physics.CP * pi * th[o] * g.J[c] * g.Dzeta[k] * g.Dx * g.Dx;
        }
        double expected = AtmosParams.ChiC * 50e3 * 900 * dt;
        Assert.IsGreaterThan(0.9, energy / expected);
        Assert.IsLessThan(1.1, energy / expected);
    }

    private static Terrain Ridge() => Analytic(6000, 30, (_, y) => 400 + 500 * FsMath.Exp(-(y * y) / (2 * 800 * 800)));

    /// <summary>
    /// What:  on sunlit slopes in calm air at 11:00, the wind blows 1 to 3 m/s up the slope, under a heat flux over 150 W/m².
    /// Why:   the daytime slope wind, which drives fire uphill, would be missing or too strong.
    /// ELI18: The sun warms the slope. The warm air goes up the hill.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_SunlitSlopesAtEleven_AnabaticFlow()
    {
        // Arrange
        Terrain ridge = Ridge();
        double t0 = UtcMs(2025, 10, 15, 0);
        WeatherHour[] hours = Hours(3, t0 - 3600e3, 0.5, 90, 25);
        Atmosphere.Atmosphere a = Make(ridge, AirTestKit.Series(hours, 900), 6000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0 - 1800e3);
        a.SetSurfaceHeating(Solar.Insolation(ridge, t0), hours[1], 30, Night());
        RunFor(a, 1800);
        a.SetAmbient(hours[1], hours[2]);
        a.SetTime(t0);

        // Act
        Winds r = FireWinds(a, ridge, Context(ridge, slopeFlowOn: false));

        // Assert: mean upslope component over the slopes over 10° that face north.
        double sum = 0;
        int count = 0, nx = ridge.Grid.Nx;
        for (int k = 0; k < r.U.Length; k++)
        {
            double aspect = ridge.AspectDeg[k];
            int i = k % nx;
            if (!(ridge.SlopeDeg[k] > 10) || !double.IsFinite(aspect) || i < 8 || i > nx - 9) continue;
            if (!(aspect < 90 || aspect > 270)) continue;
            sum += -(r.U[k] * FsMath.Sin(aspect * Units.Deg) + r.V[k] * FsMath.Cos(aspect * Units.Deg));
            count++;
        }
        Assert.IsGreaterThan(1.0, sum / count);
        Assert.IsLessThan(3.0, sum / count);
        Assert.IsGreaterThan(150f, a.Diagnostics().HeatFlux[CellAt(ridge, 0, 600)]);
    }

    private static readonly double GorgeNight = UtcMs(2025, 3, 14, 16);

    private static Terrain Gorge() => Analytic(6000, 30, (_, y) => 1000 - 500 * FsMath.Exp(-(y * y) / (2 * 450 * 450)));

    private static (Atmosphere.Atmosphere Air, Winds Wind) Night3D(Terrain gorge, double speed)
    {
        double t0 = GorgeNight;
        WeatherHour[] hours = Hours(3, t0 - 3600e3, speed, 0, 10);
        Atmosphere.Atmosphere a = Make(gorge, AirTestKit.Series(hours, 1000), 6000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(t0 - 1800e3);
        a.SetSurfaceHeating(Solar.Insolation(gorge, t0), hours[1], 30, Night(5));
        RunFor(a, 1800);
        a.SetAmbient(hours[1], hours[2]);
        a.SetTime(t0);
        return (a, FireWinds(a, gorge));
    }

    /// <summary>
    /// What:  before sunrise in calm air, at least 60 % of the slopes over 10° drain downhill at 0.5 to 3 m/s, under an inversion.
    /// Why:   the night drainage, which turns a fire at night, would be missing.
    /// ELI18: At night cold air slides down the slopes.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_CalmNight_KatabaticDrainage()
    {
        // Arrange
        Terrain gorge = Gorge();

        // Act
        var (a, r) = Night3D(gorge, 0.5);

        // Assert
        int count = 0, down = 0;
        for (int k = 0; k < r.U.Length; k++)
        {
            double aspect = gorge.AspectDeg[k];
            if (!(gorge.SlopeDeg[k] > 10) || !double.IsFinite(aspect)) continue;
            double speed = Speed(r, k);
            double cosine = (r.U[k] * FsMath.Sin(aspect * Units.Deg) + r.V[k] * FsMath.Cos(aspect * Units.Deg)) / Math.Max(speed, 1e-9);
            count++;
            if (cosine > 0.5 && speed >= 0.5 && speed <= 3) down++;
        }
        Assert.IsGreaterThan(0.6, (double)down / count);
        Assert.IsTrue(a.Diagnostics().Inversion.Present);
    }

    /// <summary>
    /// What:  before sunrise under a 10 m/s ridge wind, the 3-D air keeps the valley floor under 2 m/s and the ridge over 7 m/s.
    /// Why:   the decoupled night valley would get the ridge wind and the night fire would run.
    /// ELI18: At night the valley is quiet even when the wind is strong on the ridge.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_WindyNight_ValleyDecoupledFromTheRidge()
    {
        // Arrange
        Terrain gorge = Gorge();

        // Act
        var (_, r) = Night3D(gorge, 10);

        // Assert
        Assert.IsLessThan(2.0, Speed(r, CellAt(gorge, 0, 0)));
        Assert.IsGreaterThan(7.0, Speed(r, CellAt(gorge, 0, -2800)));
    }

    /// <summary>
    /// What:  the same quiet valley and windy ridge in the fast tier.
    /// Why:   the two tiers would tell the user different things about the same night.
    /// ELI18: The simple air model must also keep the night valley quiet.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_WindyNightFastTier_ValleyDecoupledFromTheRidge()
    {
        // Arrange
        Terrain gorge = Gorge();
        WeatherHour[] hours = Hours(2, GorgeNight, 10, 0, 10);
        var f = new DiagnosticWind(gorge, null, FuelDouble(gorge.Grid), Features(gorge), QualityTier.Fast, 6000, AirTestKit.Series(hours, 1000), new Rng(1));
        f.SetAmbient(hours[0], hours[1]);
        f.SetTime(GorgeNight);
        f.SetSurfaceHeating(Solar.Insolation(gorge, GorgeNight), hours[0], 30, Night(5));

        // Act
        Winds r = FireWinds(f, gorge);

        // Assert
        Assert.IsLessThan(2.0, Speed(r, CellAt(gorge, 0, 0)));
        Assert.IsGreaterThan(7.0, Speed(r, CellAt(gorge, 0, -2800)));
    }

    private static double WorstAgainstForecast(Atmosphere.Atmosphere a, Terrain t, double speed, double from)
    {
        var (fu, fv) = Units.WindToUV(speed, from);
        Winds r = FireWinds(a, t, Context(t, slopeFlowOn: false));
        double worst = 0;
        for (int k = 0; k < r.U.Length; k += 41) worst = Math.Max(worst, FsMath.Hypot(r.U[k] - fu, r.V[k] - fv) / FsMath.Hypot(fu, fv));
        return worst;
    }

    /// <summary>
    /// What:  over flat ground, a windy hour of a replay fixture keeps its 10 m wind within 1 % after the spin-up.
    /// Why:   the replay of a historic fire would run with a different wind from the recorded one.
    /// ELI18: For an old fire day, the air must give the same wind as the data of that day.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("replay-gospers-2019-12-19.json")]
    [DataRow("replay-katoomba-2013-10-16.json")]
    public void SurfaceWindForFire_ReplayFixtureOnFlatTerrain_KeepsTheForecastWind(string file)
    {
        // Arrange
        Terrain t = Flat(6000, 30, 700);
        WeatherSeries s = OpenMeteo(file);
        s.SourceElevation = 700;
        Atmosphere.Atmosphere a = Make(t, s, 6000);
        int h = 0;
        for (int q = 0; q < s.Hours.Length - 1; q++)
            if (s.Hours[q].WindSpeed10 > s.Hours[h].WindSpeed10 && q < 40) h = q;
        WeatherHour first = s.Hours[h];
        a.SetAmbient(first, s.Hours[h + 1]);
        a.SetTime(first.Time);
        RunFor(a, 900);

        // Act
        double worst = WorstAgainstForecast(a, t, first.WindSpeed10, first.WindDir10);

        // Assert
        Assert.IsLessThan(0.01, worst);
    }

    /// <summary>
    /// What:  a preset series with pressure levels keeps its 10 m wind within 1 % over flat ground, and gives a C-Haines value.
    /// Why:   the built-in weather presets would blow with a different wind from the one they name.
    /// ELI18: A ready-made weather day must give the wind it says.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void SurfaceWindForFire_PresetLevels_KeepsTheForecastWind()
    {
        // Arrange
        PressureLevelData Level(double hPa, double height, double temperature, double rh, double speed) =>
            new() { HPa = hPa, Height = height, Temperature = temperature, RelativeHumidity = rh, WindSpeed = speed, WindDir = 310 };
        PressureLevelData[] levels = [Level(850, 1500, 26, 20, 14), Level(700, 3100, 12, 15, 17), Level(500, 5800, -8, 20, 22)];
        WeatherHour[] hours = [.. Enumerable.Range(0, 2).Select(q => Hour(UtcMs(2025, 12, 20, 3 + q), 11, 310, temperature: 35, levels: levels))];
        Terrain t = Flat(6000, 30, 700);
        Atmosphere.Atmosphere a = Make(t, AirTestKit.Series(hours, 700, UpperAirSource.Preset), 6000);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time);
        RunFor(a, 900);

        // Act
        double worst = WorstAgainstForecast(a, t, 11, 310);

        // Assert
        Assert.IsLessThan(0.01, worst);
        Assert.IsNotNull(a.Diagnostics().CHaines);
    }

    /// <summary>
    /// What:  the plume top of the column model is within a factor two of the Briggs formula in a stable air.
    /// Why:   smoke and embers would be lofted far too low or too high.
    /// ELI18: Two ways to find how high the smoke goes must give a close answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1e9)]
    [DataRow(1e10)]
    public void PlumeColumn_StableSounding_RisesWithinTwiceOfBriggs(double power)
    {
        // Arrange
        PressureLevelData Level(double hPa, double height, double temperature, double rh, double speed) =>
            new() { HPa = hPa, Height = height, Temperature = temperature, RelativeHumidity = rh, WindSpeed = speed, WindDir = 270 };
        PressureLevelData[] levels = [Level(925, 800, 22, 40, 6), Level(850, 1500, 18, 35, 8), Level(700, 3100, 6, 30, 12), Level(500, 5800, -12, 30, 18)];
        WeatherHour w = Hour(UtcMs(2025, 1, 5, 3), 5, 270, temperature: 24, levels: levels);
        BackgroundProfile p = Profile.BuildProfile(w, AirTestKit.Series([w], 300, UpperAirSource.Model), 300, 400);
        double briggs = Plume.BriggsRise(AtmosParams.ChiC * power, 5, Math.Max(p.NSquared, 1e-4), 1.15, 297).Rise;

        // Act
        double rise = Plume.PlumeColumn(p, power, 1e5, 300, 1.15, 297).Rise;

        // Assert
        Assert.IsGreaterThan(briggs / 2, rise);
        Assert.IsLessThan(briggs * 2, rise);
    }

    /// <summary>
    /// What:  an unstable air column still gives finite wind ratio, Froude number, Briggs rise and plume top.
    /// Why:   a hot afternoon would put values that are not numbers into the run.
    /// ELI18: On a very hot day all the results are still numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void BuildProfile_UnstableColumn_GivesFiniteResults()
    {
        // Arrange
        PressureLevelData[] levels =
        [
            new() { HPa = 850, Height = 1480, Temperature = 309.2 * FsMath.Pow(850.0 / 1000, 0.2857) - 273.15, RelativeHumidity = 20, WindSpeed = 8, WindDir = 300 },
            new() { HPa = 700, Height = 3100, Temperature = 12, RelativeHumidity = 15, WindSpeed = 12, WindDir = 300 },
        ];
        const double surface = 925;
        WeatherHour w = Hour(UtcMs(2025, 1, 5, 4), 6, 300, temperature: 315.5 * FsMath.Pow(surface / 1000, 0.2857) - 273.15, levels: levels);
        w.SurfacePressure = surface;

        // Act
        BackgroundProfile p = Profile.BuildProfile(w, AirTestKit.Series([w], 715, UpperAirSource.Model), 700, 400);
        double[] results =
        [
            p.Froude, Profile.AlphaVRatio(p), Plume.BriggsRise(1e9, 6, p.NSquared, 1.1, 315).Rise, Plume.PlumeColumn(p, 1e9, 1e5, 715, 1.1, 315).TopASL,
        ];

        // Assert
        Assert.IsGreaterThan(p.Th[2], p.Th[1]); // warmer at 2 m than at 850 hPa
        Assert.IsTrue(results.All(double.IsFinite));
    }
}
