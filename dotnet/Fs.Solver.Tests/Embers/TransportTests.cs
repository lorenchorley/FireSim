// src/embers/transport.test.ts: fall, turbulence, domain exit and lofting, with the expected values of the TypeScript.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class TransportTests
{
    private static LandingInfo NoLanding(double x, double y) => new()
    {
        Moisture = 30, FuelType = FuelType.DryForestShrubby, Burnable = false, Burnt = false, FuelTempC = 20, SurfaceHazard = 0,
        NearSurfaceHazard = 0, Family = FuelFamily.Vesta2, Curing = 0, BedWindMs = 0, DistToFront = 1e9, FrontDirX = 0, FrontDirY = 0, RosLocal = 0,
    };

    private static (EmberModel Model, List<EmberLandingEvent> Events, double X0) Setup(double extent = 40000, double cell = 60)
    {
        var g = Square(extent, cell);
        var events = new List<EmberLandingEvent>();
        var model = new EmberModel(Flat(g, 300), UniformMap(g),
            new EmberModelOptions { MaxEmbers = 5000, Tier = QualityTier.Standard, OnLanding = events.Add }, new Rng(9));
        model.SetEnvironment(new EmberEnvironment { AirDensity = 1.1 });
        return (model, events, g.X0);
    }

    private static void RunFor(EmberModel m, double seconds, WindFn wind, double dt = 10, TurbFn? turb = null)
    {
        for (double t = 0; t < seconds; t += dt) m.Step(dt, wind, turb ?? NoTurb, NoLanding, (_, _, _, _) => { });
    }

    private static void Inject(EmberModel m, double x, double z, EmberClass cls, double vt0, double tauB, double? tauF = null) =>
        m.InjectParticle(new EmberInjection { X = x, Y = 0, Z = z, EmberClass = cls, Vt0 = vt0, TauB = tauB, TauF = tauF });

    /// <summary>
    /// What:  a ribbon released at the height that burns out exactly at landing.
    /// Why:   an error in the burning fall changes the longest spot distance.
    /// ELI18: A bark ribbon drops from a high point in a steady wind. It must land after its full life, far downwind.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_RibbonAtItsBurnoutHeight_LandsAtWindTimesLife()
    {
        // Arrange
        var (model, events, x0) = Setup();
        const double vt0 = 5.5, tauB = 400;
        double zStar = EmberPhysics.BurnoutFallCoefficient(0.25, 0.3) * vt0 * tauB;
        double xs = x0 + 1000;
        Inject(model, xs, 300 + zStar, EmberClass.Ribbon, vt0, tauB, 60);

        // Act
        RunFor(model, tauB + 60, UniformWind(16.7, 0));

        // Assert
        Close(0.8005, zStar / (vt0 * tauB), 4);
        Assert.HasCount(1, events);
        Between(0.95, 1.05, (events[0].X - xs) / (16.7 * tauB));
        Above(0.95, events[0].FlightTime / tauB);
    }

    /// <summary>
    /// What:  a twig released at v_t0 tau_b / 2.
    /// Why:   the Albini law of the twigs would be broken.
    /// ELI18: A small branch drops from its highest useful point and lands after its full life.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_TwigAtItsBurnoutHeight_LandsAtWindTimesLife()
    {
        // Arrange
        var (model, events, x0) = Setup();
        const double vt0 = 5;
        double tauB = EmberParams.Default.AlbiniK * vt0; // 121.7 s
        double zb = (vt0 * tauB) / 2; // 304 m
        double xs = x0 + 1000;
        Inject(model, xs, 300 + zb, EmberClass.Twig, vt0, tauB, 20);

        // Act
        RunFor(model, 200, UniformWind(16.7, 0));

        // Assert
        Assert.HasCount(1, events);
        Between(0.95, 1.05, (events[0].X - xs) / (16.7 * tauB));
    }

    /// <summary>
    /// What:  a brand released higher than it can fall while it burns.
    /// Why:   it would land and could start a fire although it is gone.
    /// ELI18: An ember that starts too high burns to nothing in the air.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_BrandAboveItsBurnoutHeight_BurnsOutInFlight()
    {
        // Arrange
        var (model, events, x0) = Setup();
        Inject(model, x0 + 1000, 300 + 1.2 * 0.5 * 5 * 121.7, EmberClass.Twig, 5, 121.7);

        // Act
        RunFor(model, 300, UniformWind(10, 0));

        // Assert
        Assert.IsEmpty(events);
        Assert.AreEqual(1, model.Stats().BurntOutInFlight);
        Assert.AreEqual(0, model.Stats().Base.Active);
    }

    /// <summary>
    /// What:  flight times in two air densities.
    /// Why:   mountain fires would have the fall speed of sea level.
    /// ELI18: In thin air an ember falls faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_ThinnerAir_FallsFasterBySquareRootOfDensity()
    {
        // Arrange
        var times = new List<double>();

        // Act
        foreach (double rho in new[] { 1.1, 0.8 })
        {
            var (model, events, x0) = Setup();
            model.SetEnvironment(new EmberEnvironment { AirDensity = rho });
            Inject(model, x0 + 1000, 300 + 200, EmberClass.Heavy, 10, 600);
            RunFor(model, 100, UniformWind(5, 0), 1);
            times.Add(events[0].FlightTime);
        }

        // Assert
        Close(Math.Sqrt(1.1 / 0.8), times[0] / times[1], 1);
    }

    /// <summary>
    /// What:  the lateral spread of 800 brands in a daytime boundary layer against the Ornstein-Uhlenbeck formula.
    /// Why:   turbulence sets the width of the spotting area.
    /// ELI18: A cloud of embers gets wider with time. The width must follow the known law.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_ConvectiveBoundaryLayer_SpreadsLikeTheDispersionLaw()
    {
        // Arrange
        var (model, _, x0) = Setup();
        const int n = 800;
        for (int q = 0; q < n; q++) Inject(model, x0 + 2000, 300 + 1100, EmberClass.Ribbon, 5.5, 1400);
        const double zi = 1500, ws = 2;

        // Act
        RunFor(model, 100, UniformWind(0, 0), 10, ConstTurb(zi, ws, 0.5));
        var p = model.Particles();
        double s2 = 0;
        for (int q = 0; q < p.Count; q++) s2 += (double)p.Data[q * 4 + 1] * p.Data[q * 4 + 1];

        // Assert
        double su = 0.6 * ws;
        double lag = (0.15 * zi) / su / Math.Sqrt(1 + Math.Pow(5.5 / su, 2)); // crossing trajectories
        const double t = 100;
        double expected = 2 * su * su * lag * lag * (t / lag - 1 + Math.Exp(-t / lag));
        Assert.AreEqual(n, p.Count);
        Between(0.75, 1.25, s2 / p.Count / expected);
    }

    /// <summary>
    /// What:  ten identical brands without turbulence scales.
    /// Why:   random noise would appear in calm test cases and in a night without scales.
    /// ELI18: Without turbulence, equal embers fly the same path.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_NoTurbulenceScales_GivesIdenticalPaths()
    {
        // Arrange
        var (model, _, x0) = Setup();
        for (int q = 0; q < 10; q++) Inject(model, x0 + 1000, 900, EmberClass.Ribbon, 5.5, 1000);

        // Act
        RunFor(model, 30, UniformWind(3, 0));

        // Assert
        var p = model.Particles();
        for (int q = 1; q < p.Count; q++) Assert.AreEqual(p.Data[0], p.Data[q * 4]);
    }

    /// <summary>
    /// What:  a heavy brand that leaves the east edge.
    /// Why:   spot fires beyond the map would be lost from the statistics.
    /// ELI18: An ember that leaves the map is counted, with the distance it would still fly.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_BrandLeavingTheDomain_IsCountedInTheBeyondEdgeHistogram()
    {
        // Arrange
        var (model, _, x0) = Setup(6000, 60);
        double xEdge = x0 + (100 - 0.5) * 60;
        // 900 m above ground, 10 m/s fall in a 20 m/s wind: 90 s, 1.8 km beyond the edge
        Inject(model, xEdge - 30, 300 + 900, EmberClass.Heavy, 10, 600, 600);
        model.SetEnvironment(new EmberEnvironment
        {
            Weather = new WeatherHour { Time = 0, Temperature = 25, RelativeHumidity = 30, WindSpeed10 = 20, WindDir10 = 270 },
        });

        // Act
        RunFor(model, 10, UniformWind(20, 0));

        // Assert
        var st = model.Stats().Base;
        Assert.AreEqual(1, st.LeftDomain);
        Assert.AreEqual(0, st.Active);
        Assert.HasCount(30, st.BeyondEdgeHistogram);
        Assert.AreEqual(1, Array.FindLastIndex(st.BeyondEdgeHistogram, v => v > 0));
    }

    /// <summary>
    /// What:  a brand that leaves the domain but would burn out before it lands.
    /// Why:   the histogram would show fires that cannot happen.
    /// ELI18: An ember that would burn out in the air does not count as a landing outside the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_BrandThatWouldBurnOutOutside_IsNotInTheHistogram()
    {
        // Arrange
        var (model, _, x0) = Setup(6000, 60);
        double xEdge = x0 + (100 - 0.5) * 60;
        // a twig 400 m above ground with a life of 60 s can fall only 150 m
        Inject(model, xEdge - 30, 300 + 400, EmberClass.Twig, 5, 60, 20);

        // Act
        RunFor(model, 10, UniformWind(20, 0));

        // Assert
        var st = model.Stats().Base;
        Assert.AreEqual(1, st.LeftDomain);
        Assert.IsTrue(st.BeyondEdgeHistogram.All(v => v == 0));
    }

    /// <summary>
    /// What:  wind above the model top.
    /// Why:   high embers would use the wind of the top cell and fly too short.
    /// ELI18: Above the top of the air model, the embers use the wind of the weather forecast.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_AboveTheModelTop_UsesTheAmbientProfile()
    {
        // Arrange
        var (model, _, x0) = Setup(40000, 60);
        model.SetEnvironment(new EmberEnvironment
        {
            ModelTopAGL = 500,
            Weather = new WeatherHour { Time = 0, Temperature = 25, RelativeHumidity = 30, WindSpeed10 = 30, WindDir10 = 270 },
        });
        Inject(model, x0 + 1000, 300 + 2000, EmberClass.Ribbon, 5.5, 1400);

        // Act
        RunFor(model, 10, UniformWind(5, 0));

        // Assert
        Close(300, model.Particles().Data[0] - (x0 + 1000), 0);
    }

    private static (List<double> MaxH, EmberModel Model) LoftRun(QualityTier tier)
    {
        var front = new PlanarFront { X0 = -1500, Y0 = 0, DirDeg = 90, Ros = 0.5, Intensity = 20000, FlameHeight = 20, HalfLength = 500 };
        var g = Square(8000, 30);
        var fuel = UniformMap(g);
        var fire = PlanarFire(g, front);
        var aux = Aux(g.Nx * g.Ny);
        var maxH = new List<double>();
        var model = new EmberModel(Flat(g, 300), fuel, new EmberModelOptions
        {
            MaxEmbers = 3000, Tier = tier,
            OnLanding = e =>
            {
                if (e.EmberClass == EmberClass.Flake) maxH.Add(e.MaxHeightAGL);
            },
        }, new Rng(4));
        for (double t = 0; t < 900; t += 10)
        {
            model.Emit(fire, fuel, BurningAt(fire, t, 10, 400), 10, t, aux);
            model.Step(10, UniformWind(8, 0), ConstTurb(1500, 1.5, 0.5), NoLanding, (_, _, _, _) => { });
        }
        maxH.Sort();
        return (maxH, model);
    }

    /// <summary>
    /// What:  flake heights in the fast tier up to the plume top.
    /// Why:   the fast tier would loft no ember, or above the plume.
    /// ELI18: The smoke column lifts the flakes. They must not go much higher than the column.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmitAndStep_FastTier_LoftsFlakesUpToThePlumeTop()
    {
        // Arrange
        const QualityTier tier = QualityTier.Fast;

        // Act
        var (maxH, model) = LoftRun(tier);
        double zp = model.Stats().PlumeTopAGL;

        // Assert
        Above(500, zp);
        Above(200, maxH.Count);
        Above(0.2 * zp, maxH[FsConv.ToInt32(Math.Floor(0.95 * maxH.Count))]);
        Assert.IsTrue(maxH[^1] <= zp * 1.3, $"{maxH[^1]} above {zp}"); // cap and turbulence after release
    }

    /// <summary>
    /// What:  flake heights in the standard tier, where the sub-grid plume lofts.
    /// Why:   without the plume field the flakes stay at their launch height.
    /// ELI18: The rising air above the fire carries the flakes up.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmitAndStep_StandardTier_LoftsFlakesAboveTheirLaunch()
    {
        // Arrange
        const QualityTier tier = QualityTier.Standard;

        // Act
        var (maxH, _) = LoftRun(tier);

        // Assert
        Above(200, maxH.Count);
        Above(40, maxH[FsConv.ToInt32(Math.Floor(0.9 * maxH.Count))]);
    }
}
