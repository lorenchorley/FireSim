// The 3-D air against TypeScript in Node 22 on generated inputs (make-golden.ts, the same calls in the same order).
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

[TestClass]
public sealed class AirGoldenTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// What:  a night with a cold pool and a day with a fire: state, view, samples, fire wind, diagnostics and restore have the TypeScript bits.
    /// Why:   the recorded runs are by day and never read the view or restore, so a fault there would pass every other test.
    /// ELI18: The old program and the new program do the same made-up day. All their answers must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Step_NightThenFireDay_SameBitsAsTypeScript()
    {
        // Arrange
        string path = Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Atmosphere3D", "goldens", "air-run.json");
        var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(path))!;

        // Act
        Dictionary<string, string> actual = Run();

        // Assert
        var bad = expected.Where(e => !actual.TryGetValue(e.Key, out string? h) || h != e.Value).Select(e => e.Key).ToArray();
        TestContext.WriteLine($"{expected.Count} hashes compared");
        Assert.AreEqual("", string.Join(", ", bad));
        Assert.HasCount(expected.Count, actual);
    }

    /// <summary>FNV-1a 32 over the values as doubles, every NaN as one value.</summary>
    private static string Hash(IEnumerable<double> values)
    {
        uint h = 0x811c9dc5;
        Span<byte> bytes = stackalloc byte[8];
        foreach (double value in values)
        {
            double v = double.IsNaN(value) ? 12345678.5 : value;
            MemoryMarshal.Write(bytes, in v);
            foreach (byte b in bytes) h = (h ^ b) * 0x01000193;
        }
        return h.ToString("x8");
    }

    private static string Hash(float[] values) => Hash(values.Select(x => (double)x));

    private static Dictionary<string, string> Run()
    {
        const double t0 = 1_741_968_000_000;
        var terrain = Analytic(2400, 40, (x, y) => 500 + 300 * FsMath.Exp(-(x * x + y * y) / (2 * 500 * 500)) - 80 * FsMath.Exp(-FsMath.Pow((y + 500) / 200, 2)));
        GridSpec g = terrain.Grid;
        int n = g.Nx * g.Ny;
        WeatherHour[] hours =
        [
            Hour(t0, 4, 300, 10, 70), Hour(t0 + 3600e3, 6, 320, 12, 60),
            Hour(t0 + 8 * 3600e3, 9, 250, 30, 20), Hour(t0 + 9 * 3600e3, 12, 270, 32, 18),
        ];
        var a = new Atmosphere.Atmosphere(terrain, null, FuelDouble(g), Features(terrain), QualityTier.Standard, 2400, AirTestKit.Series(hours, 500), new Rng(3),
            new AtmosphereOptions { Coupling = 1, ScenarioStartMs = t0 });

        float[] heat = new float[n], crown = new float[n], frontDist = new float[n], sep = new float[n], headX = new float[n], headY = new float[n];
        var head = new byte[n];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                int k = j * g.Nx + i;
                double x = g.X0 + i * g.CellSize, y = g.Y0 + j * g.CellSize;
                double r = Math.Sqrt((x + 300) * (x + 300) + y * y);
                if (r < 200)
                {
                    heat[k] = 80;
                    crown[k] = 0.5f;
                }
                frontDist[k] = (float)Math.Max(0, r - 200);
                if (x > 200 && x < 500) sep[k] = 0.7f;
                if (r >= 160 && r < 200 && x > -300)
                {
                    head[k] = 1;
                    headX[k] = 0.8f;
                    headY[k] = 0.6f;
                }
            }

        var output = new Dictionary<string, string>();

        void Snap(string label)
        {
            AtmosphereState s = a.State;
            foreach (var (name, v) in new (string, float[])[] { ("u", s.U), ("v", s.V), ("w", s.W), ("theta", s.Theta), ("smoke", s.Smoke), ("uc", s.Uc), ("vc", s.Vc), ("wc", s.Wc) })
                output[$"{label}.state.{name}"] = Hash(v);
            AtmosphereView view = a.View();
            foreach (var (name, v) in new (string, float[])[]
                     {
                         ("levels", view.Levels), ("terrainHeight", view.TerrainHeight), ("surfaceU", view.SurfaceU), ("surfaceV", view.SurfaceV),
                         ("u", view.U), ("v", view.V), ("w", view.W), ("thetaAnomaly", view.ThetaAnomaly), ("smoke", view.Smoke),
                     })
                output[$"{label}.view.{name}"] = Hash(v);
            output[$"{label}.view.numbers"] = Hash([view.Nz, view.TopM!.Value, view.BaseM!.Value]);

            var random = new Rng(7);
            var samples = new List<double>();
            var turbulence = new List<double>();
            var at = new float[3];
            for (int q = 0; q < 300; q++)
            {
                double x = random.Range(-1500, 1500);
                double y = random.Range(-1500, 1500);
                double z = q % 10 == 0 ? random.Range(2000, 9000) : random.Range(-10, 800);
                a.Sample(x, y, z, at);
                samples.AddRange([at[0], at[1], at[2]]);
                a.SampleTurb(x, y, z, at);
                turbulence.AddRange([at[0], at[1], at[2]]);
            }
            output[$"{label}.samples"] = Hash(samples);
            output[$"{label}.turbulence"] = Hash(turbulence);

            var winds = new float[7][];
            for (int i = 0; i < 7; i++) winds[i] = new float[n];
            var ctx = new FireWindContextExt
            {
                Sep = sep, FrontDist = frontDist, FirePowerW = 5e8, PlumeTopAGL = 900, SlopeFlowOn = true, Time = 0, HeadMask = head, HeadDirX = headX, HeadDirY = headY,
            };
            a.SurfaceWindForFire(g, winds[0], winds[1], winds[2], winds[3], winds[4], winds[5], winds[6], ctx);
            for (int i = 0; i < 7; i++) output[$"{label}.fireWind.{i}"] = Hash(winds[i]);
            float[] airT = new float[n], airRho = new float[n];
            a.AirAt(g, airT, airRho);
            output[$"{label}.airT"] = Hash(airT);
            output[$"{label}.airRho"] = Hash(airRho);

            AtmosDiagnostics d = a.Diagnostics();
            output[$"{label}.diagnostics"] = Hash(
            [
                d.SpunUp ? 1 : 0, d.Inversion.Present ? 1 : 0, d.Inversion.DTheta, d.Inversion.TopASL, d.Inversion.MixedLayerTopAGL, d.CHaines ?? -1, d.Pft ?? -1,
                d.FrH, d.NSquared, d.PlumeTopASL, d.PlumeLclASL, d.FirePowerMW, d.MaxUpdraft, d.URidgeMedian,
            ]);
            output[$"{label}.fireInfluence"] = Hash(d.FireInfluence);
            output[$"{label}.heatFlux"] = Hash(d.HeatFlux);
            output[$"{label}.slopeFlow"] = Hash(d.SlopeFlow!);
            output[$"{label}.step"] = Hash([a.DivergenceMetric(), a.StepLimit(), a.MaxStableDt(), a.MaxWindH, a.MaxWindV]);
        }

        double t = t0;

        void Steps(int steps, int fireFrom)
        {
            for (int q = 0; q < steps; q++)
            {
                double dt = Math.Min(a.MaxStableDt(), 10);
                if (q >= fireFrom) a.AddFireHeat(g, heat, crown);
                a.Step(dt);
                t += dt * 1000;
                a.SetTime(t);
            }
        }

        void Phase(int first, double night, double kbdi)
        {
            a.SetAmbient(hours[first], hours[first + 1]);
            t = hours[first].Time;
            a.SetTime(t);
            a.SetNightState(Night(night));
            a.SetSurfaceHeating(Solar.Insolation(terrain, t), hours[first], kbdi, Night(night));
        }

        Phase(0, 5, 30);
        Snap("start");
        Steps(30, 10);
        Snap("night");
        Phase(2, 0, 80);
        Steps(20, 0);
        Snap("day");
        object checkpoint = a.Checkpoint();
        double kept = t;
        Steps(5, 0);
        output["after.u"] = Hash(a.State.U);
        output["after.theta"] = Hash(a.State.Theta);
        a.Restore(checkpoint);
        t = kept;
        a.SetTime(t);
        Steps(5, 0);
        output["restored.u"] = Hash(a.State.U);
        output["restored.theta"] = Hash(a.State.Theta);
        return output;
    }
}
