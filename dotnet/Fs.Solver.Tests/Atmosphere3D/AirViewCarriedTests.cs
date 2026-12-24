// src/atmosphere/airView.oracle.test.ts and airView.edges.test.ts carried over, on the side of the engines: the sampler they test is part
// of the map and stays in TypeScript. Its agreement with sample() holds for the C# engines because view and samples have the TypeScript bits.
using System.Text.Json;
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;
using static Fs.Solver.Tests.Atmosphere3D.AirTestKit;

namespace Fs.Solver.Tests.Atmosphere3D;

// Inside the namespace, so that the name wins over the namespace Fs.Solver.Terrain.
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class AirViewCarriedTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly WeatherHour[] Hours = [.. Enumerable.Range(0, 3).Select(q => Hour(UtcMs(2025, 1, 5, q), 8 + q, 270 + 20 * q))];
    private static readonly WeatherSeries Weather = AirTestKit.Series(Hours, 600);
    private static readonly WindEdit CliffEdit = new() { Id = "e1", X = -500, Y = 500, Radius = 900, Speed = 18, Dir = 90, Time = 600 };

    private static Terrain Cliff() => Analytic(6000, 40, (x, y) => 400 + (x > 0 ? 180 : 0) + 500 * Math.Max(0, 1 - FsMath.Hypot(x + 1500, y - 800) / 700));

    private static Terrain FlatGround() => Analytic(6000, 40, (_, _) => 650);

    private static Terrain Ridge() => Analytic(6000, 40, (x, _) => 500 + 700 * FsMath.Exp(-FsMath.Pow(x / 600, 2)));

    private static void Advance(AtmosBase a, double seconds, Action? afterStep = null)
    {
        for (double t = 0; t < seconds - 1e-9;)
        {
            double dt = Math.Min(a.MaxStableDt(), seconds - t);
            a.Step(dt);
            afterStep?.Invoke();
            t += dt;
        }
    }

    private static Atmosphere.Atmosphere Standard(Terrain terrain, double seconds = 120, TerrainHiRes? hiRes = null, QualityTier tier = QualityTier.Standard)
    {
        var a = new Atmosphere.Atmosphere(terrain, hiRes, FuelDouble(terrain.Grid), Features(terrain), tier, 6000, Weather, new Rng(3));
        a.SetAmbient(Hours[0], Hours[1]);
        a.SetTime(Hours[0].Time);
        Advance(a, seconds);
        return a;
    }

    private static DiagnosticWind Fast(Terrain terrain, WindEdit? edit = null, double frac = 0.37, WeatherHour[]? hours = null, TerrainHiRes? hiRes = null)
    {
        WeatherSeries series = hours is null ? Weather : AirTestKit.Series(hours, 600);
        hours ??= Hours;
        var a = new DiagnosticWind(terrain, hiRes, FuelDouble(terrain.Grid), Features(terrain), QualityTier.Fast, 6000, series, new Rng(4));
        if (edit is not null) a.SetWindEdits([edit], hours[0].Time);
        a.SetAmbient(hours[0], hours[1]);
        a.SetTime(hours[0].Time + frac * 3600e3);
        a.SetSurfaceHeating(Solar.Insolation(terrain, hours[0].Time), hours[0], 30, Night(0));
        a.Step(10);
        return a;
    }

    private static AtmosphereView ViewAt(DiagnosticWind a, double frac)
    {
        a.SetTime(Hours[0].Time + frac * 3600e3);
        a.Step(10);
        return a.View();
    }

    private static bool SameBytes(float[] a, float[] b) => a.AsSpan().SequenceEqual(b) && a.Select(BitConverter.SingleToInt32Bits).SequenceEqual(b.Select(BitConverter.SingleToInt32Bits));

    private static float[][] Arrays(AtmosphereView v) => [v.Levels, v.TerrainHeight, v.SurfaceU, v.SurfaceV, v.U, v.V, v.W, v.ThetaAnomaly, v.Smoke];

    private static bool SameView(AtmosphereView a, AtmosphereView b) =>
        Arrays(a).Zip(Arrays(b)).All(p => SameBytes(p.First, p.Second)) && a.Layout == b.Layout && a.Kind == b.Kind && a.TopM == b.TopM && a.BaseM == b.BaseM && a.Nz == b.Nz;

    private static int ZeroCells(AtmosphereView v) => Enumerable.Range(0, v.U.Length).Count(k => v.U[k] == 0 && v.V[k] == 0);

    /// <summary>
    /// What:  the view of the standard tier states its layout, kind, top, datum and levels, with no time stamp.
    /// Why:   the map would place or label the wind wrongly, with no error.
    /// ELI18: The view must say what its numbers are and where they are.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_StandardTier_SaysWhatItIs()
    {
        // Arrange
        var a = Standard(Ridge(), 150);
        AtmosGrid g = a.Grid;

        // Act
        AtmosphereView v = a.View();

        // Assert
        Assert.AreEqual(AirLayout.TerrainFollowing, v.Layout);
        Assert.AreEqual(AtmosphereViewKind.Prognostic, v.Kind);
        Assert.AreEqual<double?>(g.Hp, v.TopM);
        Assert.AreEqual<double?>(g.ZMin, v.BaseM);
        Assert.AreEqual(g.Nz, v.Nz);
        CollectionAssert.AreEqual(g.ZetaC.Select(z => (float)z).ToArray(), v.Levels);
        foreach (int c in (int[])[0, 700, g.Plane - 1]) Assert.AreEqual((float)(g.Zs[c] - g.ZMin), v.TerrainHeight[c]);
        Assert.IsNull(v.Time);
    }

    /// <summary>
    /// What:  the view holds copies of the centre arrays of the engine, index for index.
    /// Why:   sending a view would otherwise take the arrays of the model away, or show other values.
    /// ELI18: The view is a copy of the air values. It is not the air values themselves.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_StandardTier_CopiesTheCentreArrays()
    {
        // Arrange
        var a = Standard(Ridge(), 150);
        AtmosphereState st = a.State;

        // Act
        AtmosphereView v = a.View();

        // Assert
        Assert.IsTrue(SameBytes(v.U, st.Uc) && SameBytes(v.V, st.Vc) && SameBytes(v.W, st.Wc));
        Assert.IsTrue(SameBytes(v.ThetaAnomaly, st.Theta) && SameBytes(v.Smoke, st.Smoke));
        Assert.AreNotSame(st.Uc, v.U);
        Assert.HasCount(a.Grid.Plane * a.Grid.Nz, v.U);
    }

    /// <summary>
    /// What:  no cell of the view has a zero wind over a high ridge.
    /// Why:   a flat resample would leave thousands of empty cells under the ridge.
    /// ELI18: Each cell of the air has a wind, also near a mountain.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_StandardTierOverARidge_HasNoZeroCell()
    {
        // Arrange
        var a = Standard(Ridge(), 150);

        // Act
        int zeros = ZeroCells(a.View());

        // Assert
        Assert.AreEqual(0, zeros);
    }

    /// <summary>
    /// What:  a run that reads the view after each step ends the same as a run that does not.
    /// Why:   looking at the air would change the simulation.
    /// ELI18: To look at the wind must not change the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_ReadBetweenSteps_ChangesNothing()
    {
        // Arrange
        var quiet = Standard(Ridge(), 0);
        var curious = Standard(Ridge(), 0);
        int views = 0;

        // Act
        Advance(quiet, 120);
        Advance(curious, 120, () =>
        {
            curious.View();
            views++;
        });

        // Assert
        Assert.IsGreaterThan(5, views);
        Assert.IsTrue(SameView(quiet.View(), curious.View()) && SameBytes(quiet.State.Theta, curious.State.Theta));
    }

    /// <summary>
    /// What:  after a restore the view of the standard tier has the bytes it had at the checkpoint.
    /// Why:   going back in time would show another air than before.
    /// ELI18: Save the air, go on, then load it. The picture is the same as at the save.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_AfterARestore_SameBytes()
    {
        // Arrange
        var a = Standard(Ridge(), 60);
        object checkpoint = a.Checkpoint();
        AtmosphereView before = a.View();
        Advance(a, 60);
        bool moved = !SameView(a.View(), before);

        // Act
        a.Restore(checkpoint);
        a.SetAmbient(Hours[0], Hours[1]);
        a.SetTime(Hours[0].Time);

        // Assert
        Assert.IsTrue(moved);
        Assert.IsTrue(SameView(a.View(), before));
    }

    /// <summary>
    /// What:  the view of the fast tier is a terrain-following volume of wind only, of kind diagnosed.
    /// Why:   the map would draw a temperature or a smoke that the fast tier does not have.
    /// ELI18: The quick model gives the wind and nothing more.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_FastTier_PublishesTheWindOnly()
    {
        // Arrange
        var a = Fast(Ridge());
        AtmosGrid g = a.Grid;

        // Act
        AtmosphereView v = a.View();

        // Assert
        Assert.IsGreaterThan(0, v.Nz);
        Assert.AreEqual(g.Nz, v.Nz);
        Assert.AreEqual(AirLayout.TerrainFollowing, v.Layout);
        Assert.AreEqual(AtmosphereViewKind.Diagnosed, v.Kind);
        Assert.AreEqual<double?>(g.Hp, v.TopM);
        Assert.AreEqual<double?>(g.ZMin, v.BaseM);
        Assert.HasCount(g.Nz, v.Levels);
        foreach (float[] wind in new[] { v.U, v.V, v.W }) Assert.HasCount(g.Plane * g.Nz, wind);
        Assert.IsEmpty(v.ThetaAnomaly);
        Assert.IsEmpty(v.Smoke);
        Assert.HasCount(g.Plane, v.SurfaceU);
        Assert.HasCount(g.Plane, v.TerrainHeight);
        Assert.AreEqual(0, ZeroCells(v));
    }

    /// <summary>
    /// What:  the wind of the fast tier changes between 0, 37 and 100 % of the hour.
    /// Why:   the fast tier could hold one hour of weather for the whole hour.
    /// ELI18: The wind changes slowly from one hour to the next.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_FastTierAlongTheHour_Moves()
    {
        // Arrange
        var a = Fast(Ridge());

        // Act
        AtmosphereView[] views = [ViewAt(a, 0), ViewAt(a, 0.37), ViewAt(a, 1)];

        // Assert
        Assert.IsFalse(SameBytes(views[0].U, views[1].U));
        Assert.IsFalse(SameBytes(views[1].U, views[2].U));
    }

    /// <summary>
    /// What:  after a restore the view of the fast tier has the bytes it had at the checkpoint.
    /// Why:   going back in time would show another wind than before.
    /// ELI18: Save the wind, go on, then load it. The picture is the same as at the save.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_FastTierAfterARestore_SameBytes()
    {
        // Arrange
        var a = Fast(Ridge());
        object checkpoint = a.Checkpoint();
        AtmosphereView before = a.View();
        ViewAt(a, 0.8);
        bool moved = !SameView(a.View(), before);

        // Act
        a.Restore(checkpoint);
        a.SetAmbient(Hours[0], Hours[1]);
        AtmosphereView after = ViewAt(a, 0.37);

        // Assert
        Assert.IsTrue(moved);
        Assert.IsTrue(SameView(after, before));
    }

    private static readonly Lazy<(AtmosphereView Plain0, AtmosphereView Edited0, AtmosphereView PlainHalf, AtmosphereView EditedHalf, AtmosphereView PlainFull, AtmosphereView EditedFull, int Nx, int Ny)> EditRun = new(() =>
    {
        var edit = new WindEdit { Id = "e", X = 0, Y = 0, Radius = 900, Speed = 18, Dir = 90, Time = 3600 };
        var plain = Fast(Ridge());
        var edited = Fast(Ridge(), edit);
        AtmosphereView p0 = ViewAt(plain, 0), e0 = ViewAt(edited, 0);
        AtmosphereView ph = ViewAt(plain, 0.5), eh = ViewAt(edited, 0.5);
        AtmosphereView pf = ViewAt(plain, 1), ef = ViewAt(edited, 1);
        return (p0, e0, ph, eh, pf, ef, plain.Grid.Nx, plain.Grid.Ny);
    });

    private static double LargestChange(AtmosphereView plain, AtmosphereView edited) => Enumerable.Range(0, plain.U.Length).Max(k => Math.Abs((double)edited.U[k] - plain.U[k]));

    /// <summary>
    /// What:  a wind edit that applies from the second hour changes nothing at the first hour.
    /// Why:   an edit would act before the time the instructor gave.
    /// ELI18: A wind change for later does nothing now.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_WindEditForLater_ChangesNothingAtTheFirstStamp()
    {
        // Arrange
        var run = EditRun.Value;

        // Act
        bool same = SameView(run.Plain0, run.Edited0);

        // Assert
        Assert.IsTrue(same);
    }

    /// <summary>
    /// What:  the change of a wind edit is half as large half way through the hour as at its end.
    /// Why:   the edit would jump in at once, or never arrive in full.
    /// ELI18: The new wind comes in slowly and evenly.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_WindEdit_RampsInOverTheHour()
    {
        // Arrange
        var run = EditRun.Value;

        // Act
        double half = LargestChange(run.PlainHalf, run.EditedHalf);
        double full = LargestChange(run.PlainFull, run.EditedFull);
        double worstLinear = Enumerable.Range(0, run.PlainHalf.U.Length).Max(k =>
            Math.Abs((double)run.EditedHalf.U[k] - run.PlainHalf.U[k] - 0.5 * ((double)run.EditedFull.U[k] - run.PlainFull.U[k])));

        // Assert
        Assert.IsGreaterThan(1, full);
        Assert.IsGreaterThan(0.3 * full, half);
        Assert.IsLessThan(0.7 * full, half);
        Assert.IsLessThan(1e-3 * Math.Max(1, full), worstLinear);
    }

    /// <summary>
    /// What:  far from a wind edit the change is small.
    /// Why:   a local edit would change the wind of the whole area.
    /// ELI18: A wind change at one place does not change the wind far from it.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void View_WindEdit_IsSmallFarFromIt()
    {
        // Arrange
        var run = EditRun.Value;
        int[] corners = [3 + 3 * run.Nx, run.Nx - 4 + (run.Ny - 4) * run.Nx];

        // Act
        double[] far = [.. corners.Select(c => Math.Abs((double)run.EditedFull.U[c] - run.PlainFull.U[c]))];

        // Assert
        foreach (double change in far) Assert.IsLessThan(0.1 * LargestChange(run.PlainFull, run.EditedFull), change);
    }

    /// <summary>
    /// What:  above the model top the engine gives a finite wind with no vertical part.
    /// Why:   embers above the top would rise or fall in air the model does not have.
    /// ELI18: Above the top of the model the air moves only sideways.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(QualityTier.Standard)]
    [DataRow(QualityTier.Fast)]
    public void Sample_AboveTheModelTop_HasNoVerticalWind(QualityTier tier)
    {
        // Arrange
        Terrain terrain = Cliff();
        AtmosBase a = tier == QualityTier.Standard ? Standard(terrain) : Fast(terrain);
        double top = a.Grid.ZMin + a.Grid.Hp;
        var samples = new List<float[]>();

        // Act
        foreach ((double x, double y) in new[] { (-2000.0, 0.0), (0.0, 0.0), (1800.0, -2400.0) })
            foreach (double dz in (double[])[1, 50, 500, 5000])
            {
                var o = new float[3];
                a.Sample(x, y, top + dz - Core.Grid.SampleBilinear(terrain.Grid, terrain.Elevation, x, y), o);
                samples.Add(o);
            }

        // Assert
        Assert.IsTrue(samples.All(s => s.All(float.IsFinite) && s[2] == 0));
    }

    /// <summary>The points of the two oracle tests: nodes, edges, corners, outside, every level centre and its two sides, the top and above.</summary>
    private static List<(double X, double Y, double Agl)> Points(AtmosBase a, Terrain terrain, int seed)
    {
        AtmosGrid g = a.Grid;
        double x0 = g.Grid.X0, y0 = g.Grid.Y0;
        double xe = x0 + (g.Nx - 1) * g.Dx, ye = y0 + (g.Ny - 1) * g.Dx;
        var rng = new Rng(seed);
        var result = new List<(double, double, double)>();
        var xy = new List<(double, double)>
        {
            (x0, y0), (xe, y0), (x0, ye), (xe, ye), (x0 + 1e-9, y0 + 0.5 * g.Dx), (xe - 1e-9, ye - 0.5 * g.Dx),
            (x0 - 300, y0 + 2000), (xe + 300, ye - 1000), (x0 + 2000, y0 - 500), (x0 + 3000, ye + 500),
        };
        for (int q = 0; q < 12; q++)
        {
            double i = 1 + Math.Floor(rng.Next() * (g.Nx - 2));
            double j = 1 + Math.Floor(rng.Next() * (g.Ny - 2));
            xy.Add((x0 + i * g.Dx, y0 + j * g.Dx));
            double ax = rng.Next();
            double ay = rng.Next();
            xy.Add((x0 + (i + ax) * g.Dx, y0 + (j + ay) * g.Dx));
        }
        double Ground(double x, double y) => Core.Grid.SampleBilinear(terrain.Grid, terrain.Elevation, x, y);
        foreach ((double x, double y) in xy)
        {
            double ground = Ground(x, y);
            int c = (int)(Math.Min(g.Ny - 1, Math.Max(0, Math.Floor((y - y0) / g.Dx + 0.5))) * g.Nx + Math.Min(g.Nx - 1, Math.Max(0, Math.Floor((x - x0) / g.Dx + 0.5))));
            double AglOfZeta(double zeta) => g.Zs[c] + zeta * g.J[c] - ground;
            var hs = new List<double> { 0, 0.001, 0.5, 1.9, 5, 30, 120, 800, 1999 };
            for (int k = 0; k < g.Nz; k++)
            {
                double e = AglOfZeta(g.ZetaC[k]);
                foreach (double d in (double[])[-1e-3, 0, 1e-3]) hs.Add(e + d);
            }
            hs.AddRange([AglOfZeta(g.ZetaC[0] * 0.5), AglOfZeta(g.ZetaC[0] * 0.999), AglOfZeta(g.ZetaC[0] * 1.001)]);
            hs.AddRange([AglOfZeta(g.Hp * 0.999), AglOfZeta(g.Hp * 0.9999)]);
            foreach (double agl in hs)
                if (agl >= 0 && double.IsFinite(agl)) result.Add((x, y, agl));
        }
        double top = g.ZMin + g.Hp;
        foreach ((double x, double y) in new[] { (-2000.0, 0.0), (0.0, 0.0), (1800.0, -2400.0) })
            foreach (double dz in (double[])[1, 50, 500, 5000]) result.Add((x, y, top + dz - Ground(x, y)));
        return result;
    }

    private static (AtmosBase Engine, Terrain Terrain, int Seed) Case(string name)
    {
        if (name.StartsWith("katoomba.", StringComparison.Ordinal))
        {
            var (terrain, hiRes) = Katoomba(6000, 30);
            return name == "katoomba.standard" ? (Standard(terrain, 90, hiRes), terrain, 8) : (Fast(terrain, frac: 0.61, hiRes: hiRes), terrain, 9);
        }
        Terrain t = name.StartsWith("flat.", StringComparison.Ordinal) ? FlatGround() : Cliff();
        string kind = name[(name.IndexOf('.') + 1)..];
        if (kind == "standard") return (Standard(t), t, 5);
        if (kind == "high") return (Standard(t, tier: QualityTier.High), t, 5);
        if (kind == "fast") return (Fast(t), t, 6);
        if (kind.StartsWith("edit-", StringComparison.Ordinal))
            return (Fast(t, CliffEdit, kind switch { "edit-0" => 0, "edit-half" => 0.5, _ => 0.9999 }), t, 7);
        // A 90 degree change of wind in the hour: the fast tier then works in sub-stamps.
        WeatherHour[] turning = [Hour(UtcMs(2025, 1, 5, 0), 9, 250), Hour(UtcMs(2025, 1, 5, 1), 14, 340), Hour(UtcMs(2025, 1, 5, 2), 12, 20)];
        double[] fracs = [0, 0.1666, 0.25, 0.5, 0.75, 0.8333, 1, 1.4];
        return (Fast(t, frac: fracs[int.Parse(kind["turning-".Length..])], hours: turning), t, 11);
    }

    /// <summary>
    /// What:  view and samples of the three tiers at the oracle points have the TypeScript bits.
    /// Why:   the map sampler would no longer agree with the engine at edges, level boundaries or between wind stamps.
    /// ELI18: The new program and the old program give the same wind at many hard places.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("cliff.standard")]
    [DataRow("cliff.high")]
    [DataRow("flat.standard")]
    [DataRow("cliff.fast")]
    [DataRow("flat.fast")]
    [DataRow("cliff.edit-0")]
    [DataRow("cliff.edit-half")]
    [DataRow("cliff.edit-end")]
    [DataRow("cliff.turning-0")]
    [DataRow("cliff.turning-1")]
    [DataRow("cliff.turning-2")]
    [DataRow("cliff.turning-3")]
    [DataRow("cliff.turning-4")]
    [DataRow("cliff.turning-5")]
    [DataRow("cliff.turning-6")]
    [DataRow("cliff.turning-7")]
    [DataRow("katoomba.standard")]
    [DataRow("katoomba.fast")]
    public void SampleAndView_OracleCase_SameBitsAsTypeScript(string name)
    {
        // Arrange
        Dictionary<string, string> expected = CarriedGolden.Values;
        (AtmosBase a, Terrain terrain, int seed) = Case(name);

        // Act
        var points = Points(a, terrain, seed);
        var samples = new List<double>(points.Count * 3);
        var o = new float[3];
        foreach ((double x, double y, double agl) in points)
        {
            a.Sample(x, y, agl, o);
            samples.AddRange([o[0], o[1], o[2]]);
        }
        AtmosphereView v = a.View();

        // Assert
        TestContext.WriteLine($"{name}: {points.Count} points");
        Assert.AreEqual(expected[$"{name}.points"], CarriedGolden.Hash(points.SelectMany(p => new[] { p.X, p.Y, p.Agl })), "points");
        Assert.AreEqual(expected[$"{name}.samples"], CarriedGolden.Hash(samples), "samples");
        Assert.AreEqual(expected[$"{name}.view"], CarriedGolden.ViewHash(v), "view");
    }
}

/// <summary>The hashes of make-carried-golden.ts, and the same hash in C#.</summary>
internal static class CarriedGolden
{
    public static Dictionary<string, string> Values => JsonSerializer.Deserialize<Dictionary<string, string>>(
        File.ReadAllBytes(Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Atmosphere3D", "goldens", "air-carried.json")))!;

    /// <summary>FNV-1a 32 over the values as doubles, every NaN as one value.</summary>
    public static string Hash(IEnumerable<double> values)
    {
        uint h = 0x811c9dc5;
        Span<byte> bytes = stackalloc byte[8];
        foreach (double value in values)
        {
            double v = double.IsNaN(value) ? 12345678.5 : value;
            System.Runtime.InteropServices.MemoryMarshal.Write(bytes, in v);
            foreach (byte b in bytes) h = (h ^ b) * 0x01000193;
        }
        return h.ToString("x8");
    }

    public static string Hash(float[] values) => Hash(values.Select(x => (double)x));

    public static string ViewHash(AtmosphereView v) => string.Join('.',
        new[] { v.Levels, v.TerrainHeight, v.SurfaceU, v.SurfaceV, v.U, v.V, v.W, v.ThetaAnomaly, v.Smoke }.Select(Hash)) + "." + Hash([v.Nz, v.TopM!.Value, v.BaseM!.Value]);
}
