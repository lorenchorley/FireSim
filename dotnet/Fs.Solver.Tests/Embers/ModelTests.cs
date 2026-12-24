// src/embers/model.test.ts: determinism, checkpoint and restore, particle budget, render packing, NaN safety and the time
// budget of the model as a whole.
using System.Diagnostics;
using System.Globalization;
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Sim.Remote;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class ModelTests
{
    /// <summary>A standard tier model (sub-grid plume on) that can be stepped piece by piece.</summary>
    private sealed class Rig
    {
        public readonly EmberModel Model;
        public readonly List<Spot> Spots = [];
        public double T;
        private double _now;
        private readonly FireField _fire;
        private readonly FuelMap _fuel;
        private readonly FireAux _aux;
        private readonly LandingFn _landing;
        private readonly WindFn _wind = PowerLawWind(12, 260);

        public Rig(double seed)
        {
            var g = Square(12000, 30);
            _fuel = UniformMap(g);
            var front = new PlanarFront { X0 = -4000, Y0 = 0, DirDeg = 80, Ros = 0.4, Intensity = 12000, FlameHeight = 18, HalfLength = 800 };
            _fire = PlanarFire(g, front);
            _aux = Aux(g.Nx * g.Ny);
            Model = new EmberModel(Flat(g), _fuel, new EmberModelOptions { MaxEmbers = 1500, Tier = QualityTier.Standard }, new Rng(seed));
            Model.SetEnvironment(new EmberEnvironment { TemperatureC = 30 });
            _landing = PlanarLanding(g, _fire, front, () => _now, new LandingSetup { Moisture = 5 });
        }

        public void Advance(int steps)
        {
            // Spatially varying turbulence scales: the cache of each column is in use across checkpoints.
            TurbFn turb = (x, y, _, o) =>
            {
                o[0] = (float)(1500 + 0.02 * x);
                o[1] = (float)(2 + 0.0002 * y);
                o[2] = 0.7f;
            };
            for (int q = 0; q < steps; q++)
            {
                _now = T;
                Model.Emit(_fire, _fuel, BurningAt(_fire, T, 10, 200), 10, T, _aux);
                _now = T + 10;
                Model.Step(10, _wind, turb, _landing, (x, y, travel, prov) => Spots.Add(new Spot { X = x, Y = y, T = _now, Travel = travel, Prov = prov }));
                T += 10;
            }
        }
    }

    private static string Key(IEnumerable<Spot> spots) => string.Join(";", spots.Select(s =>
    {
        var p = s.Prov;
        double[] values =
        [
            s.X, s.Y, s.T, s.Travel, p.SourceCell, (int)p.EmberClass, p.EmitTime, p.MaxHeightAGL, p.FlightTime, p.Distance, p.MeanWindAloft.U,
            p.MeanWindAloft.V, (int)p.LandingState, p.LandingMoisture, p.PIgnite, p.LandingSlope, p.LandingAspect, p.LeeEddy ? 1 : 0,
            p.RidgeDrop, p.ConvectiveNumber, (int)p.SourceClass,
        ];
        return string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
    }));

    /// <summary>
    /// What:  two runs with one seed, and one run with another seed.
    /// Why:   a rewound or repeated run would give other spot fires.
    /// ELI18: The same start gives the same fire. A different random number gives a different fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmitAndStep_SameSeed_GivesTheSameSpotsAndParticles()
    {
        // Arrange
        var a = new Rig(5);
        var b = new Rig(5);
        var c = new Rig(6);

        // Act
        a.Advance(150);
        b.Advance(150);
        c.Advance(150);

        // Assert
        Assert.IsNotEmpty(a.Spots);
        Assert.AreEqual(Key(a.Spots), Key(b.Spots));
        CollectionAssert.AreEqual(a.Model.Particles().Data, b.Model.Particles().Data);
        Assert.AreNotEqual(Key(a.Spots), Key(c.Spots));
    }

    /// <summary>
    /// What:  a model restored from an encoded checkpoint runs on like the model that was not stopped.
    /// Why:   rewind would give a different future.
    /// ELI18: A saved fire that is loaded again continues in exactly the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Restore_EncodedCheckpoint_ContinuesBitForBit()
    {
        // Arrange
        var reference = new Rig(9);
        reference.Advance(60);
        var saved = Codec.EncodeValue(reference.Model.Checkpoint());
        int spotsAtSave = reference.Spots.Count;
        reference.Advance(60);
        var other = new Rig(1234); // another seed and history: all must come from the checkpoint
        other.Advance(20);

        // Act
        other.Model.Restore(Codec.Bind<EmberCheckpoint>(Codec.DecodeValue(saved)));
        other.T = 600;
        other.Advance(60);

        // Assert
        CollectionAssert.AreEqual(reference.Model.Particles().Data, other.Model.Particles().Data);
        Assert.AreEqual(Key(reference.Spots.Skip(spotsAtSave)), Key(other.Spots.TakeLast(reference.Spots.Count - spotsAtSave)));
        var expected = reference.Model.Stats();
        var st = other.Model.Stats();
        Assert.AreEqual(expected.Base.Active, st.Base.Active);
        Assert.AreEqual(expected.Base.Landings10min, st.Base.Landings10min);
        CollectionAssert.AreEqual(expected.ClassWeights, st.ClassWeights);
        Assert.AreEqual(expected.PendingIgnitions, st.PendingIgnitions);
        CollectionAssert.AreEqual(expected.Base.BeyondEdgeHistogram, st.Base.BeyondEdgeHistogram);
        CollectionAssert.AreEqual(reference.Model.Overlays().Landing, other.Model.Overlays().Landing);
        CollectionAssert.AreEqual(reference.Model.Overlays().Ignitions, other.Model.Overlays().Ignitions);
    }

    /// <summary>
    /// What:  the number of particles in a long steady head fire with a budget of 2000.
    /// Why:   the store would fill up and drop embers, or stay mostly empty and be noisy.
    /// ELI18: The model keeps about 80 percent of its places in use and does not overflow.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmitAndStep_SteadyEmission_HoldsEightyPercentOfTheBudget()
    {
        // Arrange
        var pops = new List<double>();
        var spec = new LineFireSpec
        {
            U10Kmh = 66.7, RosMh = 1800, Intensity = 13950, FlameHeight = 25, DirDeg = 73, Seconds = 2400, MaxEmbers = 2000,
            OnStep = (t, m) =>
            {
                if (t > 1200 && t % 60 == 0) pops.Add(m.Stats().ClassPopulation.Sum());
            },
        };

        // Act
        var st = RunLineFire(spec).Model.Stats();

        // Assert
        Assert.IsTrue(st.ClassWeights.All(w => w >= 1e-3));
        Between(0.9, 1.1, pops.Average() / (0.8 * 2000));
        Assert.IsTrue(pops.All(p => p <= 2000));
        Assert.AreEqual(0, st.Dropped);
        Above(0.25, st.ClassPopulation[0] / st.Base.Active);
    }

    /// <summary>
    /// What:  a smaller budget during a run.
    /// Why:   a lower quality setting would not reduce the load.
    /// ELI18: When the limit goes down, the number of embers goes down and stays down.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void SetMaxEmbers_Shrinking_KeepsTheStoreWithinTheNewBudget()
    {
        // Arrange
        var r = new Rig(3);
        r.Advance(40);
        int before = r.Model.Stats().Base.Active;

        // Act
        r.Model.SetMaxEmbers(100);
        int after = r.Model.Stats().Base.Active;
        r.Advance(20);

        // Assert
        Above(100, before);
        Assert.IsTrue(after <= 100, $"{after}");
        Assert.IsTrue(r.Model.Stats().Base.Active <= 100);
    }

    /// <summary>
    /// What:  the four numbers for each ember that the renderer reads.
    /// Why:   the embers would be drawn at the wrong place.
    /// ELI18: For each ember the screen gets the position and the glow.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Particles_InjectedEmber_PacksPositionAndTemperature()
    {
        // Arrange
        var g = Square(3000, 30);
        var m = new EmberModel(Flat(g, 700), UniformMap(g), new EmberModelOptions { MaxEmbers = 10, Tier = QualityTier.Fast }, new Rng(1));
        m.InjectParticle(new EmberInjection { X = 10, Y = -20, Z = 900, EmberClass = EmberClass.Ribbon, Vt0 = 5.5, TauB = 400, TauF = 60 });

        // Act
        var p = m.Particles();

        // Assert
        Assert.AreEqual(1, p.Count);
        CollectionAssert.AreEqual(new float[] { 10, -20, 900, 1 }, p.Data);
    }

    /// <summary>
    /// What:  NaN in the fire field, the fuel, the wind, the turbulence and the landing answers.
    /// Why:   one bad cell would turn every weight and position into NaN.
    /// ELI18: Bad input numbers must not break the embers.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmitAndStep_NaNInputs_NeverGivesNaNRatesOrParticles()
    {
        // Arrange
        var g = Square(3000, 30);
        var fuel = UniformMap(g);
        var fire = PlanarFire(g, new PlanarFront { X0 = -1000, Y0 = 0, DirDeg = 90, Ros = 0.3, Intensity = 8000, FlameHeight = 12 });
        for (int k = 0; k < 2000; k++)
        {
            fire.Intensity[k] = float.NaN;
            fire.Ros[k] = float.NaN;
            fire.FlameHeight[k] = float.NaN;
        }
        fuel.BarkHazard[5] = float.NaN;
        fire.BurnState[7] = (byte)BurnState.NonFlammable;
        var m = new EmberModel(Flat(g), fuel, new EmberModelOptions { MaxEmbers = 500, Tier = QualityTier.Fast }, new Rng(2));
        var info = new LandingInfo
        {
            Moisture = double.NaN, FuelType = FuelType.DryForestShrubby, Burnable = true, Burnt = false, FuelTempC = double.NaN, SurfaceHazard = 3,
            NearSurfaceHazard = 2, Family = FuelFamily.Vesta2, Curing = 100, BedWindMs = double.NaN, DistToFront = double.NaN, FrontDirX = 0,
            FrontDirY = 0, RosLocal = double.NaN,
        };
        WindFn nanWind = (x, _, _, o) =>
        {
            o[0] = x > 500 ? float.NaN : 10;
            o[1] = 0;
            o[2] = 0;
        };
        int spots = 0;

        // Act
        double t = 0;
        for (int q = 0; q < 60; q++, t += 10)
        {
            m.Emit(fire, fuel, BurningAt(fire, t, 10, 200), 10, t, Aux(g.Nx * g.Ny));
            m.Step(10, q % 2 != 0 ? nanWind : UniformWind(10, 0), ConstTurb(double.NaN, double.NaN, double.NaN), (_, _) => info, (_, _, _, _) => spots++);
        }

        // Assert
        var st = m.Stats();
        Assert.IsTrue(st.ClassWeights.All(double.IsFinite));
        Assert.IsTrue(double.IsFinite(st.EmissionRate));
        Above(0, st.Base.Active);
        Assert.IsTrue(m.Particles().Data.All(float.IsFinite));
        Assert.AreEqual(0, spots); // NaN moisture gives P_ig 0
    }

    /// <summary>
    /// What:  time of one particle step of the transport with 4000 flakes.
    /// Why:   the simulation would be too slow without a failing test.
    /// ELI18: To move one ember one time must take less than 450 billionths of a second.
    /// </summary>
    [TestMethod]
    [TestCategory("Performance")]
    public void Step_FourThousandParticles_TakesLessThan450NanosecondsPerParticleStep()
    {
        // Arrange
        var g = Square(20000, 30);
        var m = new EmberModel(Flat(g), UniformMap(g), new EmberModelOptions { MaxEmbers = 4000, Tier = QualityTier.Standard }, new Rng(7));
        var r = new Rng(3);
        for (int q = 0; q < 4000; q++)
        {
            double x = -9000 + 2000 * r.Next();
            double y = -1000 + 2000 * r.Next();
            double z = 1500 + 2000 * r.Next();
            m.InjectParticle(new EmberInjection { X = x, Y = y, Z = z, EmberClass = EmberClass.Flake, Vt0 = 4.5, TauB = 1e5, TauF = 30 });
        }
        var info = BusyLanding(0.25);
        var w = UniformWind(3, 0);
        var turb = ConstTurb(1500, 2, 0.8);
        for (int s = 0; s < 10; s++) m.Step(10, w, turb, (_, _) => info, (_, _, _, _) => { }); // warm-up (JIT)
        double s0 = m.Stats().ParticleSteps;

        // Act
        var clock = Stopwatch.StartNew();
        for (int s = 0; s < 30; s++) m.Step(10, w, turb, (_, _) => info, (_, _, _, _) => { });
        double ns = clock.Elapsed.TotalMilliseconds * 1e6 / (m.Stats().ParticleSteps - s0);

        // Assert
        Below(450, ns);
    }

    private static LandingInfo BusyLanding(double ros) => new()
    {
        Moisture = 5, FuelType = FuelType.DryForestShrubby, Burnable = true, Burnt = false, FuelTempC = 35, SurfaceHazard = 3.4,
        NearSurfaceHazard = 2.9, Family = FuelFamily.Vesta2, Curing = 100, BedWindMs = 1.5, DistToFront = 5000, FrontDirX = 1, FrontDirY = 0,
        RosLocal = ros,
    };

    /// <summary>
    /// What:  time of one atmosphere step of the whole model with about 3200 embers, fast tier.
    /// Why:   the simulation would be too slow without a failing test.
    /// ELI18: One step of all the embers must take only some thousandths of a second.
    /// </summary>
    [TestMethod]
    [TestCategory("Performance")]
    public void EmitAndStep_HeadFireWithThousandsOfEmbers_StaysWithinTheTimeBudget()
    {
        // Arrange
        var g = Square(20000, 30);
        var fuel = UniformMap(g);
        var front = new PlanarFront
        {
            X0 = -8000 * FsMath.Sin((73 * Math.PI) / 180), Y0 = -8000 * FsMath.Cos((73 * Math.PI) / 180), DirDeg = 73, Ros = 0.5,
            Intensity = 13950, FlameHeight = 25, HalfLength = 1000,
        };
        var fire = PlanarFire(g, front);
        var aux = Aux(g.Nx * g.Ny);
        var lists = new List<int[]>();
        for (double t = 0; t < 1800; t += 10) lists.Add(BurningAt(fire, t, 10, 200));
        var m = new EmberModel(Flat(g), fuel, new EmberModelOptions { MaxEmbers = 4000, Tier = QualityTier.Fast }, new Rng(7));
        var wind = PowerLawWind(66.7 / 3.6, 253);
        var turb = ConstTurb(1500, 2, 0.8);
        var info = BusyLanding(0.5);
        double ms = 0;
        int n = 0;
        var slack = double.Parse(Environment.GetEnvironmentVariable("PERF_SLACK") ?? "2", CultureInfo.InvariantCulture);

        // Act
        for (int q = 0; q < lists.Count; q++)
        {
            double t = q * 10;
            var clock = Stopwatch.StartNew();
            m.Emit(fire, fuel, lists[q], 10, t, aux);
            m.Step(10, wind, turb, (_, _) => info, (_, _, _, _) => { });
            if (t >= 900)
            {
                ms += clock.Elapsed.TotalMilliseconds;
                n++;
            }
        }

        // Assert
        Above(2500, m.Stats().Base.Active);
        Below(2.5 * slack, ms / n);
    }
}
