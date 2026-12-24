// Whole runs of the ember model against goldens/*.bin.gz, made by make-goldens.mjs from the TypeScript, for the paths no
// recording reaches. The scenes are those of the script.
using System.Runtime.InteropServices;
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Sim.Remote;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

using Tree = OrderedDictionary<string, object?>;

[TestClass]
public sealed class EmberGoldenTests
{
    private static readonly string[] Classes = ["flake", "ribbon", "leaf", "twig", "heavy"];

    private sealed class Scene
    {
        public required double Extent;
        public required Func<double, double, double> Z;
        public required UniformFuel Fuel;
        public required PlanarFront Front;
        public required QualityTier Tier;
        public EmberLoft? Loft;
        public required int MaxEmbers;
        public required double Seed;
        public required double U10;
        public required double WindFrom;
        public required double Seconds;
        public bool Vls;
        public bool Mountain;
        public required Func<EmberEnvironment> Env;
        public double EnvAt = -1;
        public Func<EmberEnvironment>? LaterEnv;
        public double ShrinkAt = -1;
        public int ShrinkTo;
        public double CheckpointAt = -1;
    }

    private static double Ridge(double x, double y) => 500 + Math.Max(0, 200 - Math.Abs(x - 500) * 0.25) + 0.01 * y;

    private static EmberEnvironment Later() => new()
    {
        Weather = new WeatherHour
        {
            Time = 0, Temperature = 28, RelativeHumidity = 20, WindSpeed10 = 12, WindDir10 = 265,
            WindProfile =
            [
                new WindAtHeight { HeightAGL = 5, Speed = 6, Dir = 250 }, new WindAtHeight { HeightAGL = 80, Speed = 15, Dir = 262 },
                new WindAtHeight { HeightAGL = 80.5, Speed = 16, Dir = 262 },
            ],
            PressureLevels =
            [
                new PressureLevelData { HPa = 850, Height = 1500, Temperature = 15, RelativeHumidity = 30, WindSpeed = 20, WindDir = 270 },
                new PressureLevelData { HPa = 925, Height = 520, Temperature = 22, RelativeHumidity = 25, WindSpeed = 14, WindDir = 268 },
            ],
        },
        ModelTopAGL = 400,
    };

    private static Scene SceneOf(string name) => name switch
    {
        "plume" => new Scene
        {
            Extent = 6000, Z = Ridge, Fuel = new UniformFuel { Flags = 12, BarkHazard = 3.5, CanopyHeight = 12 },
            Front = new PlanarFront { X0 = -1500, Y0 = 0, DirDeg = 80, Ros = 0.5, Intensity = 14000, FlameHeight = 18, HalfLength = 600 },
            Tier = QualityTier.Standard, MaxEmbers = 120, Seed = 5, U10 = 14, WindFrom = 260, Seconds = 900, Vls = true, Mountain = true,
            Env = () => new EmberEnvironment { TemperatureC = 32, NSquared = 1e-4 }, EnvAt = 300, LaterEnv = Later, ShrinkAt = 600, ShrinkTo = 60,
            CheckpointAt = 450,
        },
        "exits" => new Scene
        {
            Extent = 3000, Z = (_, _) => 500, Fuel = new UniformFuel(),
            Front = new PlanarFront { X0 = -500, Y0 = 0, DirDeg = 90, Ros = 0.6, Intensity = 20000, FlameHeight = 25, HalfLength = 400 },
            Tier = QualityTier.Fast, MaxEmbers = 100, Seed = 9, U10 = 25, WindFrom = 270, Seconds = 400,
            Env = () => new EmberEnvironment { TemperatureC = 35 }, EnvAt = 200,
            LaterEnv = () => new EmberEnvironment { PlumeTopAGL = 2500, AmbientMoisture = 7, AmbientFuelTempC = 33 }, CheckpointAt = 100,
        },
        _ => new Scene
        {
            Extent = 4000, Z = Ridge, Fuel = new UniformFuel { BarkHazard = 3 },
            Front = new PlanarFront { X0 = 560, Y0 = 0, DirDeg = 90, Ros = 0.5, Intensity = 8000, FlameHeight = 12, HalfLength = 800 },
            Tier = QualityTier.Fast, Loft = EmberLoft.None, MaxEmbers = 3000, Seed = 11, U10 = 9, WindFrom = 270, Seconds = 600, Vls = true,
            Mountain = true, Env = () => new EmberEnvironment { AirDensity = 1.1 }, CheckpointAt = 300, ShrinkAt = 400, ShrinkTo = 200,
        },
    };

    private static uint Fnv(uint h, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes) h = unchecked((h ^ b) * 16777619u);
        return h;
    }

    private static uint ParticleHash(EmberModel m)
    {
        uint h = 0x811c9dc5;
        foreach (object? a in ((Tree)RecordedFrames.State(m)["particles"]!).Values)
        {
            var array = (Array)a!;
            var bytes = new byte[Buffer.ByteLength(array)];
            Buffer.BlockCopy(array, 0, bytes, 0, bytes.Length);
            h = Fnv(h, bytes);
        }
        return h;
    }

    private static double Draws(double seed, uint state)
    {
        uint inverse = 1;
        for (int q = 0; q < 5; q++) inverse = unchecked(inverse * (2 - 0x6d2b79f5u * inverse));
        uint s0 = FsConv.ToUint32(seed);
        return unchecked((state - (s0 == 0 ? 0x9e3779b9u : s0)) * inverse);
    }

    private static double Flag(bool b) => b ? 1 : 0;

    private static double[] EventRow(EmberLandingEvent e) =>
    [
        e.X, e.Y, e.Cell, (int)e.EmberClass, e.Weight, e.P, e.PSpot, e.Travel, e.FlightTime, e.MaxHeightAGL, (int)e.State, (int)e.Outcome,
        Flag(e.Scheduled), Flag(e.Holdover), e.Moisture, e.SourceCell, Flag(e.LeeEddy), e.RidgeDrop, (int)e.SourceClass,
    ];

    private static double[] SpotRow(Spot s)
    {
        var p = s.Prov;
        return
        [
            s.X, s.Y, s.T, s.Travel, p.SourceCell, (int)p.EmberClass, p.EmitTime, p.MaxHeightAGL, p.FlightTime, p.Distance, p.MeanWindAloft.U,
            p.MeanWindAloft.V, (int)p.LandingState, p.LandingMoisture, p.PIgnite, p.LandingSlope, p.LandingAspect, Flag(p.LeeEddy), p.RidgeDrop,
            p.ConvectiveNumber, (int)p.SourceClass,
        ];
    }

    private static Tree Tree(object value) => (Tree)Codec.DecodeValue(Codec.EncodeValue(value))!;

    /// <summary>Null when the statistics, overlays, events, spots and checkpoint at the end are those of the golden.</summary>
    private static string? FinalDiff(Tree golden, EmberModel m, List<EmberLandingEvent> events, List<Spot> spots)
    {
        var s = m.Stats();
        var b = s.Base;
        var stats = new Tree
        {
            ["active"] = (double)b.Active, ["leftDomain"] = (double)b.LeftDomain, ["landings10min"] = b.Landings10min,
            ["ignitions10min"] = (double)b.Ignitions10min, ["shortRange10min"] = b.ShortRange10min,
            ["maxIgnitableDistance10min"] = b.MaxIgnitableDistance10min, ["beyondEdgeHistogram"] = b.BeyondEdgeHistogram,
            ["ignitionCapableShare"] = b.IgnitionCapableShare, ["exitShare10min"] = s.ExitShare10min, ["emissionRate"] = s.EmissionRate,
            ["classWeights"] = s.ClassWeights, ["classPopulation"] = s.ClassPopulation, ["plumeTopAGL"] = s.PlumeTopAGL,
            ["firePowerW"] = s.FirePowerW, ["holdovers"] = (double)s.Holdovers, ["pendingIgnitions"] = (double)s.PendingIgnitions,
            ["burntOutInFlight"] = (double)s.BurntOutInFlight, ["dropped"] = (double)s.Dropped, ["emittedBrands"] = s.EmittedBrands,
            ["particleSteps"] = s.ParticleSteps,
        };
        var (landing, ignitions) = m.Overlays();
        var rows = events.SelectMany(EventRow).ToArray();
        var actual = new Tree
        {
            ["stats"] = stats,
            ["particles"] = m.Particles().Data,
            ["landing"] = landing,
            ["ignitions"] = ignitions,
            ["events"] = (double)events.Count,
            ["firstEvents"] = events.Take(20).SelectMany(EventRow).ToArray(),
            ["eventHash"] = (double)Fnv(0x811c9dc5, MemoryMarshal.AsBytes(rows.AsSpan())),
            ["spots"] = spots.SelectMany(SpotRow).ToArray(),
            ["checkpoint"] = Tree(m.Checkpoint()),
        };
        foreach (var (key, value) in actual)
            if (RecordedFrames.Diff(golden[key], value, key) is { } d) return d;
        return null;
    }

    private static string? Run(string name, bool restore)
    {
        var sc = SceneOf(name);
        var golden = RecordedFrames.Frame(Path.Combine(GoldenFolder, name + ".bin.gz"));
        var expected = (double[])golden["steps"]!;
        var g = Square(sc.Extent, 30);
        int n = g.Nx * g.Ny;
        double XOf(int k) => g.X0 + (k % g.Nx) * g.CellSize;
        bool Lee(int k) => XOf(k) > 530 && XOf(k) < 900;
        float[] Fill(Func<int, double> f) => Enumerable.Range(0, n).Select(k => (float)f(k)).ToArray();
        var terrain = TerrainFrom(g, sc.Z);
        var fuel = UniformMap(g, sc.Fuel);
        var fire = PlanarFire(g, sc.Front);
        var aux = Aux(n);
        if (sc.Vls)
            for (int k = 0; k < n; k++) aux.VlsActive[k] = (byte)(Lee(k) ? 1 : 0);
        Array.Fill(aux.Nc, 3f);
        var env = sc.Env();
        if (sc.Mountain)
        {
            env.Sep = Fill(k => Lee(k) ? 0.8 : 0);
            env.URidge = Fill(_ => 9);
            env.MountainPhenomena = true;
        }
        var events = new List<EmberLandingEvent>();
        var spots = new List<Spot>();
        var rng = new Rng(sc.Seed);
        var model = new EmberModel(terrain, fuel, new EmberModelOptions { MaxEmbers = sc.MaxEmbers, Tier = sc.Tier, Loft = sc.Loft, OnLanding = events.Add }, rng);
        model.SetEnvironment(env);
        double now = 0;
        var basic = PlanarLanding(g, fire, sc.Front, () => now, new LandingSetup { Moisture = 4, FuelTempC = 35 });
        FuelFamily[] families = [FuelFamily.Vesta2, FuelFamily.Pine, FuelFamily.Heath, FuelFamily.Grass, FuelFamily.None];
        LandingFn landing = (x, y) =>
        {
            var info = basic(x, y);
            info.Moisture = x > 0 ? 9 : 4;
            info.SurfaceHazard = Math.Abs(y) < 300 ? 3.6 : 1.4;
            info.Family = families[FsConv.ToInt32(Math.Floor(Math.Abs(y) / 100)) % 5];
            info.Curing = 60;
            return info;
        };
        var west = PowerLawWind(sc.U10, sc.WindFrom);
        WindFn wind = (x, y, z, o) =>
        {
            west(x, y, z, o);
            if (x < 0) o[2] = 0.2f;
        };
        TurbFn turb = (x, y, _, o) =>
        {
            o[0] = (float)(1200 + 0.2 * x);
            o[1] = (float)(x < -800 ? 0 : 2 + 0.0002 * y);
            o[2] = 0.7f;
        };

        double from = 0;
        int step = 0;
        int eventsBefore = 0, spotsBefore = 0;
        if (restore)
        {
            var mid = Codec.Bind<EmberCheckpoint>(golden["mid"]);
            if (sc.EnvAt >= 0 && sc.EnvAt < sc.CheckpointAt) model.SetEnvironment(sc.LaterEnv!());
            model.Restore(mid);
            from = sc.CheckpointAt;
            step = FsConv.ToInt32(from / 10);
            // The counts of the golden run at the checkpoint.
            spotsBefore = FsConv.ToInt32(expected[6 * step - 2]);
            eventsBefore = FsConv.ToInt32(expected[6 * step - 1]);
        }
        for (double t = from; t < sc.Seconds; t += 10, step++)
        {
            if (t == sc.EnvAt && !(restore && t < sc.CheckpointAt)) model.SetEnvironment(sc.LaterEnv!());
            if (t == sc.ShrinkAt) model.SetMaxEmbers(sc.ShrinkTo);
            now = t;
            model.Emit(fire, fuel, BurningAt(fire, t, 10, 200), 10, t, aux);
            now = t + 10;
            model.Step(10, wind, turb, landing, (x, y, travel, prov) => spots.Add(new Spot { X = x, Y = y, T = now, Travel = travel, Prov = prov }));
            double[] got = [model.Count, model.NAct, Draws(sc.Seed, rng.State), ParticleHash(model), spots.Count + spotsBefore, events.Count + eventsBefore];
            string[] what = ["particles", "emitters", "draws", "particle hash", "spots", "landings"];
            for (int q = 0; q < 6; q++)
                if (got[q] != expected[6 * step + q]) return $"t = {t}: {what[q]} {got[q]}, TypeScript {expected[6 * step + q]}";
        }
        return restore ? null : FinalDiff(golden, model, events, spots);
    }

    private static string GoldenFolder => Path.Combine(Probes.Samples.DotnetRoot, "Fs.Solver.Tests", "Embers", "goldens");

    /// <summary>
    /// What:  every step, then the statistics, overlays, landings, spot fires and checkpoint of three scenes.
    /// Why:   the recorded runs do not reach the sub-grid plume, the full store, the exits or the crest launch.
    /// ELI18: C# runs the same made-up fires as TypeScript. Each result must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow("plume")]
    [DataRow("exits")]
    [DataRow("crest")]
    public void EmitAndStep_SceneOfTheGoldenScript_GivesTheTypeScriptRun(string scene)
    {
        // Arrange
        string name = scene;

        // Act
        string? difference = Run(name, restore: false);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  a model restored from a checkpoint of the TypeScript runs on as the TypeScript did.
    /// Why:   a field that is not restored makes a rewound run differ from the first run.
    /// ELI18: C# loads a saved state that TypeScript wrote. The fire continues in the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow("plume")]
    [DataRow("exits")]
    [DataRow("crest")]
    public void Restore_CheckpointOfTheTypeScript_ContinuesTheSameRun(string scene)
    {
        // Arrange
        string name = scene;

        // Act
        string? difference = Run(name, restore: true);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  injected brands through delays, cancelled ignitions, a capped list of holdovers and their conversion.
    /// Why:   no recording holds a holdover.
    /// ELI18: Some embers smoulder for hours and then start a fire. C# must do this at the same times as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void Step_InjectedBrandsOverSixHours_GivesTheTypeScriptHoldovers()
    {
        // Arrange
        var golden = RecordedFrames.Frame(Path.Combine(GoldenFolder, "holdovers.bin.gz"));
        var expected = (double[])golden["steps"]!;
        var g = Square(3000, 30);
        var events = new List<EmberLandingEvent>();
        var spots = new List<Spot>();
        var rng = new Rng(21);
        var m = new EmberModel(Flat(g, 500), UniformMap(g), new EmberModelOptions
        {
            MaxEmbers = 150, Tier = QualityTier.Fast, Params = p => p.Ignition.MaxHoldovers = 20, OnLanding = events.Add,
        }, rng);
        m.SetEnvironment(new EmberEnvironment { AirDensity = 1.1 });
        var accepted = new List<byte>();
        for (int q = 0; q < 200; q++)
            accepted.Add((byte)(m.InjectParticle(new EmberInjection
            {
                X = -1000 + 10 * q, Y = (q % 10) * 30, Z = 501 + (q % 7) * 40, EmberClass = (EmberClass)(q % Classes.Length), Vt0 = 3 + (q % 8),
                TauB = 600, TauF = q % 3 == 0 ? 100 : 0.01, Weight = 1 + q * 3,
            }) ? 1 : 0));
        double moisture = 5;
        bool burnt = false;
        LandingFn landing = (x, y) => new LandingInfo
        {
            Moisture = moisture, FuelType = FuelType.DryForestShrubby, Burnable = x < 700, Burnt = burnt && y > 150, FuelTempC = 30,
            SurfaceHazard = x < 0 ? 3.5 : 2, NearSurfaceHazard = 2.9, Family = FuelFamily.Vesta2, Curing = 100, BedWindMs = 1, DistToFront = 5000,
            FrontDirX = 1, FrontDirY = 0, RosLocal = 0.2,
        };
        double t = 0;
        int step = 0;
        string? difference = null;
        void Run(int count, double dt)
        {
            for (int q = 0; q < count; q++, t += dt, step++)
            {
                m.Step(dt, UniformWind(0.5, 0.2), NoTurb, landing, (x, y, travel, prov) => spots.Add(new Spot { X = x, Y = y, T = t + dt, Travel = travel, Prov = prov }));
                var s = m.Stats();
                double[] got = [m.Count, s.Holdovers, s.PendingIgnitions, Draws(21, rng.State), ParticleHash(m), spots.Count];
                for (int c = 0; c < 6; c++)
                    if (got[c] != expected[6 * step + c]) difference ??= $"t = {t}: column {c} is {got[c]}, TypeScript {expected[6 * step + c]}";
            }
        }

        // Act
        Run(5, 1);
        Run(20, 10);
        moisture = 40;
        Run(40, 5);
        moisture = 12;
        burnt = true;
        Run(60, 60);
        moisture = 4;
        burnt = false;
        Run(240, 60);
        difference ??= RecordedFrames.Diff(golden["accepted"], accepted.ToArray(), "accepted");
        difference ??= FinalDiff(golden, m, events, spots);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  injections into a full store: which brand is dropped and when a newborn is refused.
    /// Why:   another victim or another order changes every later particle index and draw.
    /// ELI18: The store of embers has a limit. When it is full, the oldest glowing leaf or twig goes away first.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void InjectParticle_FullStore_DropsTheSameBrandsAsTheTypeScript()
    {
        // Arrange
        var golden = RecordedFrames.Frame(Path.Combine(GoldenFolder, "full.bin.gz"));
        var expected = (double[])golden["steps"]!;
        var g = Square(6000, 60);
        var rng = new Rng(4);
        var m = new EmberModel(Flat(g, 300), UniformMap(g), new EmberModelOptions { MaxEmbers = 40, Tier = QualityTier.Fast }, rng);
        m.SetEnvironment(new EmberEnvironment { AirDensity = 1.1 });
        var accepted = new List<byte>();
        var open = new LandingInfo
        {
            Moisture = 30, FuelType = FuelType.DryForestShrubby, Burnable = false, Burnt = false, FuelTempC = 20, SurfaceHazard = 0,
            NearSurfaceHazard = 0, Family = FuelFamily.Vesta2, Curing = 0, BedWindMs = 0, DistToFront = 1e9, FrontDirX = 0, FrontDirY = 0,
            RosLocal = 0,
        };
        int step = 0;
        string? difference = null;
        void Inject(int count)
        {
            for (int q = 0; q < count; q++)
                accepted.Add((byte)(m.InjectParticle(new EmberInjection
                {
                    X = -500 + 20 * q, Y = 0, Z = 2300 + q, EmberClass = (EmberClass)(q % Classes.Length), Vt0 = 3 + (q % 4), TauB = 600,
                    TauF = 0.5 + (q % 3),
                }) ? 1 : 0));
        }
        void Run(int count)
        {
            for (int q = 0; q < count; q++, step++)
            {
                m.Step(1, UniformWind(2, 0), ConstTurb(1500, 2, 0.8), (_, _) => open, (_, _, _, _) => { });
                double[] got = [m.Count, m.Dropped, Draws(4, rng.State), ParticleHash(m)];
                for (int c = 0; c < 4; c++)
                    if (got[c] != expected[4 * step + c]) difference ??= $"step {step}: column {c} is {got[c]}, TypeScript {expected[4 * step + c]}";
            }
        }

        // Act
        Inject(30);
        Run(3);
        Inject(20);
        Run(3);
        Inject(30);
        Run(3);
        difference ??= RecordedFrames.Diff(golden["accepted"], accepted.ToArray(), "accepted");
        difference ??= FinalDiff(golden, m, [], []);

        // Assert
        Assert.IsNull(difference);
    }
}
