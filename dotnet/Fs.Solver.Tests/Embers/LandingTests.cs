// src/embers/landing.test.ts: landing, the exclusion zone, ignition probability, pile synergy, delays and holdovers.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Fuel.Moisture;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class LandingTests
{
    private static LandingInfo Base() => new()
    {
        Moisture = 5, FuelType = FuelType.DryForestShrubby, Burnable = true, Burnt = false, FuelTempC = 30, SurfaceHazard = 3.4,
        NearSurfaceHazard = 2.9, Family = FuelFamily.Vesta2, Curing = 100, BedWindMs = 1, DistToFront = 5000, FrontDirX = 1, FrontDirY = 0,
        RosLocal = 0.2,
    };

    private sealed class Rig
    {
        public readonly EmberModel Model;
        public readonly List<EmberLandingEvent> Events = [];
        public readonly List<Spot> Spots = [];
        public LandingInfo Info = Base();

        public Rig(FuelType fuelType = FuelType.DryForestShrubby)
        {
            var g = Square(3000, 30);
            Model = new EmberModel(Flat(g, 500), UniformMap(g, new UniformFuel { Type = fuelType }),
                new EmberModelOptions { MaxEmbers = 1000, Tier = QualityTier.Fast, OnLanding = Events.Add }, new Rng(21));
            Model.SetEnvironment(new EmberEnvironment { AirDensity = 1.1 });
        }

        public void Run(double seconds, double dt = 1)
        {
            for (double t = 0; t < seconds; t += dt)
                Model.Step(dt, UniformWind(0, 0), NoTurb, (_, _) => Info.Copy(),
                    (x, y, travel, prov) => Spots.Add(new Spot { X = x, Y = y, T = Model.Clock + dt, Travel = travel, Prov = prov }));
        }

        public void Drop(double x = 0, double tauF = 100, double weight = 1) => Model.InjectParticle(new EmberInjection
        {
            X = x, Y = 0, Z = 501, EmberClass = EmberClass.Heavy, Vt0 = 10, TauB = 600, TauF = tauF, Weight = weight,
        });
    }

    // The (m/m0)^0.25 factor of a heavy brand (tau_b 600 s).
    private static double Mass(EmberLandingEvent e) => Math.Sqrt(Math.Sqrt(1 - e.FlightTime / 600));

    /// <summary>
    /// What:  brands that land on burnt or non-burnable cells.
    /// Why:   the fire would start again on ground that is already black or on water.
    /// ELI18: An ember on burnt ground or on a road does not start a fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_BurntOrNonBurnableCell_DiscardsTheBrand()
    {
        // Arrange
        var r = new Rig();
        r.Info = Base();
        r.Info.Burnt = true;
        r.Drop(weight: 1000);

        // Act
        r.Run(2);
        r.Info = Base();
        r.Info.Burnable = false;
        r.Drop(weight: 1000);
        r.Run(60);

        // Assert
        CollectionAssert.AreEqual(new[] { LandingOutcome.Discarded, LandingOutcome.Discarded }, r.Events.Select(e => e.Outcome).ToArray());
        Assert.IsEmpty(r.Spots);
    }

    /// <summary>
    /// What:  the exclusion zone d_ex = max(2 cells, rate of spread x 180 s), downwind only.
    /// Why:   short range spotting would be counted two times: it is already in the spread rate.
    /// ELI18: An ember that lands just ahead of the fire does not start a new fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    [DataRow(170.0, 1.0, 1.0, LandingOutcome.ShortRange)]
    [DataRow(190.0, 1.0, 1.0, LandingOutcome.Attempt)]
    [DataRow(50.0, 0.1, 1.0, LandingOutcome.ShortRange)]
    [DataRow(70.0, 0.1, 1.0, LandingOutcome.Attempt)]
    [DataRow(50.0, 1.0, -1.0, LandingOutcome.Attempt)]
    public void Step_LandingNearTheFront_AppliesTheExclusionZone(double distance, double ros, double frontDirX, LandingOutcome expected)
    {
        // Arrange
        var r = new Rig();
        var info = Base();
        info.DistToFront = distance;
        info.RosLocal = ros;
        info.FrontDirX = frontDirX; // the wind blows east: -1 is upwind of the front
        r.Model.InjectParticle(new EmberInjection { X = 0, Y = 0, Z = 501, EmberClass = EmberClass.Heavy, Vt0 = 10, TauB = 600, TauF = 100 });

        // Act
        r.Model.Step(1, UniformWind(5, 0), NoTurb, (_, _) => info, (_, _, _, _) => { });

        // Assert
        Assert.AreEqual(expected, r.Events[^1].Outcome);
        Close(expected == LandingOutcome.ShortRange ? 1 : 0, r.Model.Stats().Base.ShortRange10min, 6);
    }

    /// <summary>
    /// What:  ignition probability of flaming and glowing brands and of the fuel families.
    /// Why:   every spot fire comes from this product.
    /// ELI18: The chance of a new fire depends on the ember and on the fuel where it lands.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_Landings_GiveTheProductOfFuelAndBrandFactors()
    {
        // Arrange
        var r = new Rig();
        double pig = FuelPhysics.IgnitionProbability(30, 5);
        r.Info.SurfaceHazard = 1;

        // Act
        r.Drop(tauF: 100);
        r.Run(1);
        r.Info = Base();
        r.Drop(tauF: 0.01);
        r.Run(1);
        r.Info = Base();
        r.Info.Family = FuelFamily.Heath;
        r.Info.NearSurfaceHazard = 1.5;
        r.Drop(x: 300);
        r.Run(1);
        r.Info = Base();
        r.Info.Family = FuelFamily.Grass;
        r.Info.Curing = 60;
        r.Drop(x: 600);
        r.Run(1);

        // Assert
        var e = r.Events;
        Assert.AreEqual(LandingState.Flaming, e[0].State);
        Close(pig * 1 * 0.5 * Mass(e[0]), e[0].P, 6); // fuel factor min(1, 1/2)
        Assert.AreEqual(LandingState.Glowing, e[1].State);
        Close(pig * 0.3 * 0.5 * Mass(e[1]), e[1].P, 6); // glow factor 0.3 x clamp(1/2); fuel factor of hazard 3.4 is 1
        Close(pig * 0.75 * Mass(e[2]), e[2].P, 6);
        Close(pig * 0.6 * Mass(e[3]), e[3].P, 6);
    }

    /// <summary>
    /// What:  the receptivity of wet forest from the catalogue.
    /// Why:   wet forest would catch like dry forest.
    /// ELI18: Damp forest catches fire from an ember less often.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_WetForest_HalvesTheProbability()
    {
        // Arrange
        var r = new Rig(FuelType.WetForest);
        r.Drop();

        // Act
        r.Run(1);

        // Assert
        Close(FuelPhysics.IgnitionProbability(30, 5) * 0.5 * Mass(r.Events[0]), r.Events[0].P, 6);
    }

    /// <summary>
    /// What:  three or more brands in one cell within 60 s raise the probability; the count starts again later.
    /// Why:   ember showers would ignite no more than single embers.
    /// ELI18: Many embers on the same spot make a fire more likely. After one minute the count starts again.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_BrandsPiledInOneCell_RaiseTheProbability()
    {
        // Arrange
        var r = new Rig();
        r.Info.SurfaceHazard = 1;
        r.Info.Moisture = 10;

        // Act
        for (int q = 0; q < 5; q++)
        {
            r.Drop();
            r.Run(1);
        }
        r.Run(70, 10);
        r.Drop();
        r.Run(1);

        // Assert
        var p = r.Events.Select(e => e.P / Mass(e)).ToArray();
        double p0 = FuelPhysics.IgnitionProbability(30, 10) * 0.5;
        Close(p0, p[0], 5);
        Close(p0, p[1], 5);
        Close(p0 * 1.4, p[2], 5);
        Close(p0 * 1.8, p[4], 5);
        Close(p0, p[5], 5);
    }

    /// <summary>
    /// What:  the cap of the ignition probability.
    /// Why:   a heavy pile would give a probability above one.
    /// ELI18: The chance never goes above 95 percent.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_HeavyPileOnDryFuel_IsCappedAtPMax()
    {
        // Arrange
        var r = new Rig();
        r.Info.Moisture = 2;
        r.Drop(weight: 50);

        // Act
        r.Run(1);

        // Assert
        Assert.IsTrue(r.Events[0].P <= 0.95, $"{r.Events[0].P}");
    }

    /// <summary>
    /// What:  ignition delays of flaming and glowing landings.
    /// Why:   spot fires would start at the wrong time.
    /// ELI18: A flaming ember starts a fire after some seconds. A glowing one needs minutes.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    [DataRow(100.0, LandingState.Flaming, 5.0, 31.0)]
    [DataRow(0.01, LandingState.Glowing, 60.0, 601.0)]
    public void Step_LandedBrand_IgnitesAfterTheDelayOfItsState(double tauF, LandingState state, double low, double high)
    {
        // Arrange
        for (int q = 0; q < 12; q++)
        {
            var r = new Rig();
            r.Drop(tauF: tauF, weight: 500);

            // Act
            r.Run(700);

            // Assert
            Assert.HasCount(1, r.Spots);
            var s = r.Spots[0];
            double delay = s.T - (s.Prov.EmitTime + s.Prov.FlightTime);
            Assert.IsTrue(delay >= low - 1e-6 && delay <= high, $"delay {delay}");
            Assert.AreEqual(state, s.Prov.LandingState);
        }
    }

    /// <summary>
    /// What:  a scheduled ignition on a cell that burns first.
    /// Why:   a spot fire would appear inside the burnt area.
    /// ELI18: If the main fire arrives first, the ember does not start a second fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_CellBurnsBeforeTheDelay_CancelsTheIgnition()
    {
        // Arrange
        var r = new Rig();
        r.Drop(tauF: 0.01, weight: 500);
        r.Run(2);
        int pending = r.Model.Stats().PendingIgnitions;
        r.Info.Burnt = true;

        // Act
        r.Run(700, 10);

        // Assert
        Assert.AreEqual(1, pending);
        Assert.IsEmpty(r.Spots);
        Assert.AreEqual(0, r.Model.Stats().PendingIgnitions);
    }

    /// <summary>
    /// What:  a glowing brand that smoulders in heavy fuel and starts a fire when the fuel gets dry.
    /// Why:   overnight holdovers would never start the next day.
    /// ELI18: An ember hides in a thick log. It does nothing while the fuel is damp. It starts a fire when the fuel is dry.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_HoldoverInHeavyFuel_ConvertsOnlyWhenDry()
    {
        // Arrange
        var r = new Rig();
        r.Info.Moisture = 40; // no immediate spot
        r.Info.SurfaceHazard = 3.5;
        r.Drop(tauF: 0.01, weight: 300);
        r.Run(2);
        bool held = r.Events[0].Holdover;
        int holdovers = r.Model.Stats().Holdovers;

        // Act
        r.Info.Moisture = 12;
        r.Run(4 * 3600, 60);
        int spotsWhileDamp = r.Spots.Count;
        r.Info.Moisture = 4;
        r.Run(10 * 3600, 60);

        // Assert
        Assert.IsTrue(held);
        Assert.AreEqual(1, holdovers);
        Assert.AreEqual(0, spotsWhileDamp);
        Assert.HasCount(1, r.Spots);
        Assert.AreEqual(LandingState.Holdover, r.Spots[0].Prov.LandingState);
        Assert.AreEqual(0, r.Model.Stats().Holdovers);
    }

    /// <summary>
    /// What:  a glowing brand on light litter.
    /// Why:   every ember in grass or thin litter would smoulder for hours.
    /// ELI18: Thin fuel cannot hide an ember.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_LightLitter_NeverHoldsOver()
    {
        // Arrange
        var r = new Rig();
        r.Info.Moisture = 40;
        r.Info.SurfaceHazard = 2;
        r.Drop(tauF: 0.01, weight: 300);

        // Act
        r.Run(2);

        // Assert
        Assert.AreEqual(0, r.Model.Stats().Holdovers);
    }

    /// <summary>
    /// What:  provenance of a spot fire, statistics and the two map overlays with their decay.
    /// Why:   the explanation of a spot fire and the maps would show wrong values.
    /// ELI18: The model remembers where each new fire came from, and draws where embers landed.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_TwigFromHeight_RecordsProvenanceStatsAndOverlays()
    {
        // Arrange
        var r = new Rig();
        r.Model.InjectParticle(new EmberInjection
        {
            X = 0, Y = 0, Z = 800, EmberClass = EmberClass.Twig, Vt0 = 5, TauB = 121, TauF = 200, Weight = 400, SourceCell = 7,
        });
        r.Info.DistToFront = 800;

        // Act
        r.Run(150); // lands after about 110 s, ignites 5 to 30 s later
        var p = r.Spots[0].Prov;
        var st = r.Model.Stats().Base;
        var (landing, ignitions) = r.Model.Overlays();
        double density = landing.Sum(v => (double)v);
        double expected = ignitions.Sum(v => (double)v);
        r.Run(600, 60);
        double later = r.Model.Overlays().Landing.Sum(v => (double)v);

        // Assert
        Assert.HasCount(1, r.Spots);
        Assert.AreEqual(EmberClass.Twig, p.EmberClass);
        Assert.AreEqual(7, p.SourceCell);
        Close(300, p.RidgeDrop, 0);
        Close(300, p.MaxHeightAGL, 0);
        Above(60, p.FlightTime);
        Assert.AreEqual(0, p.LandingSlope);
        Assert.AreEqual(5, p.LandingMoisture);
        Above(0.3, p.PIgnite);
        Close(400, st.Landings10min, 3);
        Assert.AreEqual(1, st.Ignitions10min);
        Assert.AreEqual(1, st.IgnitionCapableShare);
        Between((400.0 / 900) * Math.Exp(-45.0 / 600), 400.0 / 900, density);
        Above(0, expected);
        Close(Math.Exp(-1), later / density, 2);
    }
}
