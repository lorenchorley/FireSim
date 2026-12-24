// The fast-tier air, and the air functions no recording reaches, against the TypeScript on generated inputs
// (goldens/fast-tier.bin.gz, made by make-golden.ts: the same calls in the same order).
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;
using Map = OrderedDictionary<string, object?>;

[TestClass]
public class FastTierGoldenTests
{
    /// <summary>The golden frame with a cursor over its records.</summary>
    sealed class Golden
    {
        public readonly Map In;
        readonly List<object?> _log;
        int _next;

        public Golden()
        {
            string path = Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Atmosphere", "goldens", "fast-tier.bin.gz");
            var root = (Map)Codec.DecodeValue(Samples.Bytes(path), new DecodeLimits { MaxHeaderBytes = int.MaxValue, MaxArrays = int.MaxValue })!;
            In = (Map)root["inputs"]!;
            _log = (List<object?>)root["log"]!;
        }

        public T Read<T>(string name) => Codec.Bind<T>(In[name]);
        public float[] Floats(string name) => (float[])In[name]!;
        public object? Take() => _log[_next++];
        public void Check(object? actual, string what) => Exact.Same(_log[_next], actual, $"record {_next++}: {what}");
        public bool Done => _next == _log.Count;
    }

    static TerrainFeatures Features(Golden gold, int n)
    {
        var f = (Map)gold.In["features"]!;
        var crest = (int[])gold.In["crest"]!;
        float[] F(string name) => f.TryGetValue(name, out object? v) && v is float[] a ? a : new float[n];
        byte[] B(string name) => f.TryGetValue(name, out object? v) && v is byte[] a ? a : new byte[n];
        return new TerrainFeatures
        {
            FlowAcc = F("flowAcc"), Drainage = B("drainage"), Trench = F("trench"), GullyAxis = F("gullyAxis"), GullyBase = new int[n],
            Saddle = B("saddle"), Ridge = B("ridge"), Cliff = B("cliff"), NarrowValley = B("narrowValley"), Slope30 = F("slope30"),
            ValleyDrop = F("valleyDrop"), CrestRise = F("crestRise"), CrestDist = F("crestDist"),
            Crest = (k, dir) =>
            {
                int kc = crest[FsConv.ToInt32(dir / 22.5) * n + k];
                return kc < 0 ? null : new CrestInfo { D = 0, ZCrest = 0, Relief = 0, KCrest = kc };
            },
        };
    }

    static void Winds(Golden gold, AtmosBase a, GridSpec g, FireWindContext ctx)
    {
        int n = g.Nx * g.Ny;
        float[][] o = [new float[n], new float[n], new float[n], new float[n], new float[n], new float[n], new float[n]];
        a.SurfaceWindForFire(g, o[0], o[1], o[2], o[3], o[4], o[5], o[6], ctx);
        gold.Check(o, "surfaceWindForFire");
    }

    static void Air(Golden gold, AtmosBase a, GridSpec g)
    {
        var t = new float[g.Nx * g.Ny];
        var rho = new float[g.Nx * g.Ny];
        a.AirAt(g, t, rho);
        gold.Check(new[] { t, rho }, "airAt");
    }

    static void Points(Golden gold, AtmosBase a)
    {
        var s = new List<object?>();
        for (int q = 0; q < 24; q++)
        {
            double x = -1500 + 130 * q;
            double y = 1100 - 97 * q;
            double z = q < 20 ? 2 + q * q * 3 : 6000;
            var w = new float[3];
            var tu = new float[3];
            a.Sample(x, y, z, w);
            a.SampleTurb(x, y, z, tu);
            s.Add(w);
            s.Add(tu);
        }
        gold.Check(s, "sample and sampleTurb");
    }

    static InsolationResult Sun(float[] total, double elevation) => new()
    {
        Total = total, Direct = total, Shaded = new byte[total.Length], SunAzimuth = 30, SunElevation = elevation, Ghi = 500, Dni = 700, Dhi = 100,
    };

    static StableNightState Night(double dTheta, double hInv = 150) => new()
    {
        DTheta = dTheta, DThetaAtSunrise = dTheta, TSunrise = null, DThetaMax = 5, HInv = hInv, Gate = 1, TBreak = null, Sn = Units.Clamp(dTheta / 3, 0, 1),
    };

    /// What:  a long sequence of calls on the fast-tier air, with every output compared bit for bit.
    /// Why:   the fire of every run on a phone is driven by these winds.
    /// ELI18: The test runs the same story in the new program and the old one. Each result must be the same.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DiagnosticWind_GeneratedRun_GivesTheOutputsOfTheTypeScript()
    {
        // Arrange
        var gold = new Golden();
        var terrain = gold.Read<Terrain>("terrain");
        var fuel = gold.Read<FuelMap>("fuel");
        GridSpec g = terrain.Grid;
        int n = g.Nx * g.Ny;
        TerrainFeatures features = Features(gold, n);
        var hourA = gold.Read<WeatherHour>("hourA");
        var hourB = gold.Read<WeatherHour>("hourB");
        var synth = gold.Read<WeatherHour[]>("synth");
        var series = gold.Read<WeatherSeries>("series");
        var series2 = gold.Read<WeatherSeries>("series2");
        float[] total = gold.Floats("total"), sep = gold.Floats("sep"), frontDist = gold.Floats("frontDist");
        var heat = ((List<object?>)gold.In["heat"]!).Cast<float[]>().ToArray();
        FireWindContextExt Ctx(double power, double plume, bool slope) => new() { Sep = sep, FrontDist = frontDist, FirePowerW = power, PlumeTopAGL = plume, SlopeFlowOn = slope, Time = 0 };
        FireWindContextExt plain = Ctx(0, 0, true);
        FireWindContextExt head = Ctx(4e9, 1200, true);
        head.Coupling = 0.8;
        head.HeadMask = (byte[])gold.In["headMask"]!;
        head.HeadDirX = gold.Floats("headDirX");
        head.HeadDirY = gold.Floats("headDirY");
        FireWindContextExt fire = Ctx(4e9, double.NaN, false);

        // Act (every output is compared as it is produced)
        var a = new DiagnosticWind(terrain, null, fuel, features, QualityTier.Fast, 1600, series, new Rng(5),
            new AtmosphereOptions { CellSize = 200, WindEdits = gold.Read<WindEdit[]>("windEdits"), ScenarioStartMs = hourA.Time, Coupling = 1 });
        a.SetAmbient(hourA, hourB);
        a.SetTime(hourA.Time + 300e3);
        gold.Check(a.Ambient, "ambient");
        Winds(gold, a, g, plain);
        Air(gold, a, g);
        Points(gold, a);
        gold.Check(a.Diagnostics(), "diagnostics");
        a.SetSurfaceHeating(Sun(total, 38), a.Ambient, 90, Night(0));
        Winds(gold, a, g, plain);
        Air(gold, a, g);
        foreach (float[] h in heat)
        {
            a.AddFireHeat(g, h, h);
            a.Step(30);
        }
        Winds(gold, a, g, head);
        Winds(gold, a, g, fire);
        Points(gold, a);
        gold.Check(a.Diagnostics(), "diagnostics with fire");
        gold.Check(a.View(), "view");
        a.SetTime(hourA.Time + 1500e3);
        gold.Check(a.Ambient, "ambient later");
        Winds(gold, a, g, head);
        a.SetSurfaceHeating(Sun(total, -12), a.Ambient, 90, Night(4, 180));
        Winds(gold, a, g, fire);
        Air(gold, a, g);
        gold.Check(a.Diagnostics(), "night diagnostics");
        a.SetNightState(Night(1.5, 180));
        a.SetCoupling(0.4);
        Winds(gold, a, g, fire);
        Air(gold, a, g);
        object checkpoint = a.Checkpoint();
        void Later()
        {
            a.SetTime(hourB.Time - 200e3);
            Winds(gold, a, g, head);
            a.AddFireHeat(g, heat[3], heat[3]);
            a.Step(60);
            Winds(gold, a, g, head);
            gold.Check(a.View(), "view later");
            gold.Check(a.Diagnostics(), "diagnostics later");
        }
        Later();
        a.Restore(checkpoint);
        Later();
        a.SetWindEdits([], hourA.Time);
        Winds(gold, a, g, plain);

        var b = new DiagnosticWind(terrain, null, fuel, features, QualityTier.Fast, 1600, series2, new Rng(6), new AtmosphereOptions { CellSize = 200 });
        b.SetAmbient(synth[0], synth[1]);
        b.SetTime(synth[0].Time + 2000e3);
        Winds(gold, b, g, fire);
        Air(gold, b, g);
        Points(gold, b);
        gold.Check(b.Diagnostics(), "synthetic diagnostics");

        // Pure functions.
        foreach (double f in (double[])[0, 0.1, 0.5, 0.73, 1])
        {
            gold.Check(WeatherInterp.InterpolateHour(hourA, hourB, f), "interpolate A B");
            gold.Check(WeatherInterp.InterpolateHour(synth[0], synth[1], f), "interpolate synthetic");
            gold.Check(WeatherInterp.InterpolateHour(hourA, synth[1], f), "interpolate mixed");
        }
        WeatherSeries bare = series.Copy();
        bare.UpperAirSource = null;
        bare.SourceElevation = null;
        bare.Hours = [hourA];
        BackgroundProfile[] profiles =
        [
            Profile.BuildProfile(hourA, series, 500, 400), Profile.BuildProfile(hourB, series, 500, 400),
            Profile.BuildProfile(synth[0], series2, 500, 400), Profile.BuildProfile(synth[1], series2, 500, 900),
            Profile.BuildProfile(hourA, bare, 500, 400),
        ];
        foreach (BackgroundProfile p in profiles)
        {
            gold.Check(p, "buildProfile");
            foreach (var (power, area) in (ReadOnlySpan<(double, double)>)[(0, 0), (5e8, 1e4), (8e9, 4e5), (6e10, 3e6)])
            {
                PlumeResult pl = Plume.PlumeColumn(p, power, area, 700, 1.05, 303);
                gold.Check(pl, "plumeColumn");
                var t = Plume.PyroFirepowerThreshold(p, pl, 700);
                gold.Check(t is { } v ? new Map { ["pft"] = v.Pft, ["zfcAGL"] = v.ZfcAGL } : null, "pyroFirepowerThreshold");
            }
            gold.Check(Profile.PressureAt(p, 2345), "pressureAt");
        }
        for (int q = 0; q < 60; q++)
        {
            var u = (float[])gold.Take()!;
            double qh = -200 + 700.0 * u[0];
            var rise = Plume.BriggsRise(1e8 + 5e10 * u[0], 20.0 * u[1], 1e-3 * u[2], 1.05, 300);
            var haines = Plume.CHaines(10 + 25.0 * u[0], -5 + 20.0 * u[1], -20 + 30.0 * u[2]);
            gold.Check(new List<object?>
            {
                new Map { ["rise"] = rise.Rise, ["windy"] = rise.Windy, ["calm"] = rise.Calm, ["F"] = rise.F },
                Plume.ByramNc(5e7 * u[0], 20.0 * u[1], 3.0 * u[2], 1.05, 300),
                new Map { ["ch"] = haines.Ch, ["ca"] = haines.Ca, ["cb"] = haines.Cb },
                Surface.SensibleHeatFlux(1000.0 * u[0], 0.3 * u[1], 270 + 40.0 * u[2], u[3], 200.0 * u[4]),
                Surface.AnabaticSpeed(qh, 300.0 * u[1], 1.1, 295),
                Surface.KatabaticSpeed(qh, 300.0 * u[1], 1000.0 * u[2], u[3], 1.1, 285),
                Surface.ExpLayerFraction(10.0 * u[0], 10 + 200.0 * u[1], 30),
                Surface.CrownLayerFraction(30.0 * u[0], 30 + 100.0 * u[1], 40.0 * u[2]),
            }, "surface and plume functions");
        }
        float[] wu = gold.Floats("wu"), wv = gold.Floats("wv"), ww = gold.Floats("ww");
        PackedWind packed = AirPack.PackWind(wu, wv, ww)!;
        var (ru, rv, rw) = AirPack.UnpackWind(packed);
        var bound = AirPack.WindPackErrorBound(packed);
        gold.Check(new List<object?>
        {
            packed.Q,
            new List<object?> { packed.Scale.U, packed.Scale.V, packed.Scale.W },
            new Map { ["u"] = ru, ["v"] = rv, ["w"] = rw },
            new List<object?> { bound.U, bound.V, bound.W },
        }, "airPack");

        // Assert
        Assert.IsTrue(gold.Done, "records left over");
    }
}
