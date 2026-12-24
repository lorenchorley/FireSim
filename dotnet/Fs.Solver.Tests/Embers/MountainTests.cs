// src/embers/mountain.test.ts: lee eddy on separated lee slopes, VLS launch at crest height and the source location in the
// provenance, over a ridge with a 15 degree windward and a 25 degree lee slope.
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class MountainTests
{
    private const double H = 300; // ridge height (m)
    private static readonly double Lee = H / FsMath.Tan((25 * Math.PI) / 180); // 643 m lee slope (east of the crest)
    private static readonly double Windward = H / FsMath.Tan((15 * Math.PI) / 180); // 1120 m windward slope (west of the crest)

    private static double RidgeZ(double x) =>
        x < -Windward || x > Lee ? 500 : x <= 0 ? 500 + H * (1 + x / Windward) : 500 + H * (1 - x / Lee);

    private sealed record RidgeRun(List<EmberLandingEvent> Events, GridSpec G);

    private static RidgeRun Ridge(bool mountain, PlanarFront front, double seconds, bool vls = false, EmberLoft? loft = null)
    {
        var g = Square(8000, 30);
        var terrain = TerrainFrom(g, (x, _) => RidgeZ(x));
        var fuel = UniformMap(g);
        var fire = PlanarFire(g, front);
        int n = g.Nx * g.Ny;
        var aux = Aux(n);
        var sep = new float[n];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                double x = g.X0 + i * g.CellSize;
                if (x > 30 && x < Lee - 30) sep[j * g.Nx + i] = 1;
            }
        if (vls)
            for (int k = 0; k < n; k++) aux.VlsActive[k] = (byte)(sep[k] > 0 ? 1 : 0);
        var events = new List<EmberLandingEvent>();
        var model = new EmberModel(terrain, fuel, new EmberModelOptions { MaxEmbers = 3000, Tier = QualityTier.Fast, Loft = loft, OnLanding = events.Add },
            new Rng(11));
        float[] Fill(float v)
        {
            var a = new float[n];
            Array.Fill(a, v);
            return a;
        }
        model.SetEnvironment(new EmberEnvironment { Sep = sep, URidge = Fill(10), Relief = Fill((float)H), MountainPhenomena = mountain, AirDensity = 1.1 });
        var wind = UniformWind(10, 0); // 10 m/s from the west: the resolved flow knows nothing of the eddy
        var turb = ConstTurb(1200, 1, 0.6);
        double now = 0;
        var landing = PlanarLanding(g, fire, front, () => now, new LandingSetup { Moisture = 5 });
        for (double t = 0; t < seconds; t += 10)
        {
            now = t;
            model.Emit(fire, fuel, BurningAt(fire, t, 10, 200), 10, t, aux);
            now = t + 10;
            model.Step(10, wind, turb, landing, (_, _, _, _) => { });
        }
        return new RidgeRun(events, g);
    }

    // A fire on the windward slope that goes to the crest (x from -900 m to about -120 m in 30 min).
    private static readonly PlanarFront WindwardFront =
        new() { X0 = -900, Y0 = 0, DirDeg = 90, Ros = 0.43, Intensity = 10000, FlameHeight = 15, HalfLength = 1000 };

    private static readonly Lazy<RidgeRun> On = new(() => Ridge(true, WindwardFront, 1800));
    private static readonly Lazy<RidgeRun> Off = new(() => Ridge(false, WindwardFront, 1800));

    private static bool OnLeeSlope(EmberLandingEvent e) => e.X > 0 && e.X < Lee;

    private static double LeeFraction(RidgeRun r) => r.Events.Where(OnLeeSlope).Sum(e => e.Weight) / r.Events.Sum(e => e.Weight);

    private static double MeanLeeX(RidgeRun r) => r.Events.Where(OnLeeSlope).Sum(e => e.X * e.Weight) / r.Events.Where(OnLeeSlope).Sum(e => e.Weight);

    /// <summary>
    /// What:  share of embers that land on the lee slope with and without the lee eddy.
    /// Why:   the eddy would have no effect on where embers land.
    /// ELI18: The air turns round behind a ridge and drops embers on the back slope.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_LeeEddy_LandsMoreEmbersOnTheLeeSlope()
    {
        // Arrange
        var on = On.Value;
        var off = Off.Value;

        // Act
        double fOn = LeeFraction(on), fOff = LeeFraction(off);

        // Assert
        Above(0.001, fOff);
        Above(2 * fOff, fOn);
        Assert.IsTrue(on.Events.Any(e => e.LeeEddy && OnLeeSlope(e)));
        Assert.IsFalse(off.Events.Any(e => e.LeeEddy));
    }

    /// <summary>
    /// What:  mean position of the lee slope landings with and without the eddy.
    /// Why:   the return flow would blow downhill.
    /// ELI18: The turning air carries embers back up towards the top of the ridge.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_LeeEddy_DriftsTheLandingsBackUpTheSlope()
    {
        // Arrange
        var on = On.Value;
        var off = Off.Value;

        // Act
        double xOn = MeanLeeX(on), xOff = MeanLeeX(off);

        // Assert
        Below(xOff, xOn);
    }

    /// <summary>
    /// What:  source class and height drop of embers from a windward fire.
    /// Why:   the explanation of a spot fire would name the wrong source.
    /// ELI18: The model remembers that an ember came from the front slope and how far it fell.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_WindwardSources_RecordsTheSourceClassAndRidgeDrop()
    {
        // Arrange
        var on = On.Value;

        // Act
        var src = on.Events.Where(e => e.SourceCell >= 0).ToList();
        var valley = on.Events.Where(e => e.X > Lee + 100).ToList();

        // Assert
        Assert.IsTrue(src.All(e => e.SourceClass is SourceClass.Windward or SourceClass.Ridge));
        Above(0.5 * src.Count, src.Count(e => e.SourceClass == SourceClass.Windward));
        Assert.IsNotEmpty(valley);
        foreach (var e in valley)
        {
            double sx = on.G.X0 + (e.SourceCell % on.G.Nx) * on.G.CellSize;
            // the launch is at or above the source ground; the landing is at 500 m
            Assert.IsTrue(e.RidgeDrop >= RidgeZ(sx) - 500 - 25, $"{e.RidgeDrop} at {sx}");
        }
    }

    /// <summary>
    /// What:  embers of VLS cells on the lee slope start at the height of the crest.
    /// Why:   fire channelling on lee slopes would not throw embers high.
    /// ELI18: A strong sideways fire lifts light embers to the top of the ridge. Heavy pieces stay low.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_VlsCellsOnTheLeeSlope_LaunchAtTheCrestHeight()
    {
        // Arrange
        var front = new PlanarFront { X0 = 150, Y0 = 0, DirDeg = 90, Ros = 0.5, Intensity = 8000, FlameHeight = 12, HalfLength = 800 };

        // Act
        var r = Ridge(true, front, 600, vls: true, loft: EmberLoft.None);

        // Assert
        foreach (var cls in new[] { EmberClass.Flake, EmberClass.Twig })
        {
            var events = r.Events.Where(e => e.EmberClass == cls).ToList();
            Above(10, events.Count);
            foreach (var e in events)
            {
                double sx = r.G.X0 + (e.SourceCell % r.G.Nx) * r.G.CellSize;
                Above(0.8 * (500 + H - RidgeZ(sx)), e.MaxHeightAGL);
            }
        }
        foreach (var e in r.Events.Where(e => e.EmberClass == EmberClass.Heavy)) Below(5, e.MaxHeightAGL);
        Above(0.8 * r.Events.Count, r.Events.Count(e => e.SourceClass == SourceClass.Leeward));
    }
}
