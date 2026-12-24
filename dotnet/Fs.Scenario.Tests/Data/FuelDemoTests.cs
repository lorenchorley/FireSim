// src/fuel/demo.test.ts, with its terrain helper src/fuel/testing/demoTerrain.ts.
using System.Collections.Concurrent;
using System.Diagnostics;
using Fs.Kernel;
using Fs.Scenario.Data;
using Fs.Solver;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Scenario.Tests.DataLoading;

/// <summary>A demo site's fire-grid terrain from its bundled 10 m LiDAR heights (block averages).</summary>
internal static class DemoTerrain
{
    private static readonly ConcurrentDictionary<string, Task<Fs.Solver.Core.Terrain>> cache = new();

    public static Task<Fs.Solver.Core.Terrain> Load(string siteId, double cellSize = 30) => cache.GetOrAdd($"{siteId}@{cellSize}", _ => Build(siteId, cellSize));

    private static async Task<Fs.Solver.Core.Terrain> Build(string siteId, double cellSize)
    {
        var dem = (await DemoRasters.LoadDemoDem(siteId))!;
        var src = dem.Grid;
        int b = FsConv.ToInt32(FsConv.Round(cellSize / src.CellSize));
        var grid = Grid.MakeGridSpec(src.Origin, src.Nx * src.CellSize, cellSize);
        int nx = grid.Nx, ny = grid.Ny;
        var z = new float[nx * ny];
        var p90 = new float[nx * ny];
        var cliff = new float[nx * ny];
        var slope = SlopeDegrees(src, dem.Elevation);
        var values = new float[b * b];
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                double sum = 0;
                int c = 0, steep = 0;
                for (int bj = 0; bj < b; bj++)
                    for (int bi = 0; bi < b; bi++)
                    {
                        int kk = (j * b + bj) * src.Nx + i * b + bi;
                        sum += dem.Elevation[kk];
                        float s = slope[kk];
                        values[c++] = s;
                        if (s > 60) steep++;
                    }
                int k = j * nx + i;
                z[k] = (float)(sum / (b * b));
                Array.Sort(values);
                p90[k] = values[Math.Min(b * b - 1, (int)Math.Floor(0.9 * (b * b - 1) + 0.5))];
                cliff[k] = (float)((double)steep / (b * b));
            }
        var terrain = Analysis.BuildTerrain(grid, z, $"{dem.Meta.Source} (block-averaged to {cellSize} m)");
        terrain.SlopeP90Deg = p90;
        terrain.CliffFraction = cliff;
        return terrain;
    }

    private static float[] SlopeDegrees(GridSpec g, float[] z)
    {
        int nx = g.Nx, ny = g.Ny;
        var result = new float[nx * ny];
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                int il = i > 0 ? k - 1 : k, ir = i < nx - 1 ? k + 1 : k, jd = j > 0 ? k - nx : k, ju = j < ny - 1 ? k + nx : k;
                double dx = ((double)z[ir] - z[il]) / (g.CellSize * (ir - il));
                double dy = ((double)z[ju] - z[jd]) / (g.CellSize * ((ju - jd) / nx));
                result[k] = (float)(FsMath.Atan(FsMath.Hypot(dx, dy)) * (180 / Math.PI));
            }
        return result;
    }
}

[TestClass]
[DoNotParallelize]
public class FuelDemoTests
{
    private static readonly double Now = new DateTimeOffset(2026, 9, 27, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static double At(int year, int month, int day) => new DateTimeOffset(year, month, day, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    [TestInitialize]
    public void UseTheRepositoryData() => Assets.SetNodePublicDir(Kit.Public);

    [TestCleanup]
    public void Reset() => Assets.SetNodePublicDir(null);

    private sealed record Stats(double Share, double Z, double Tpi, double Low, double High);

    private static Stats Of(Fs.Solver.Core.Terrain t, DemoFuel d, Func<FuelType, int, bool> match)
    {
        int n = 0, low = 0, high = 0;
        double z = 0, tpi = 0;
        for (int k = 0; k < t.Elevation.Length; k++)
        {
            if (!match((FuelType)d.Fuel.Type[k], d.Fuel.FuelClass![k])) continue;
            n++;
            z += t.Elevation[k];
            tpi += t.Tpi[k];
            var form = (Landform)t.Landform[k];
            if (form is Landform.Gully or Landform.ValleyFloor or Landform.LowerSlope) low++;
            if (form is Landform.Ridge or Landform.Peak or Landform.Spur or Landform.UpperSlope) high++;
        }
        return new Stats((double)n / t.Elevation.Length, z / n, tpi / n, (double)low / n, (double)high / n);
    }

    private static Func<FuelType, int, bool> Types(params FuelType[] types) => (type, _) => types.Contains(type);

    private static async Task<(Fs.Solver.Core.Terrain Terrain, DemoFuel Demo)> Build(string site, double? t0 = null, DemoFuelOptions? options = null)
    {
        var terrain = await DemoTerrain.Load(site);
        return (terrain, await FuelDemo.BuildDemoFuel(site, terrain, t0 ?? Now, options));
    }

    /// What:  Katoomba has heath on the ridges and rainforest and wet forest in the gullies.
    /// Why:   the fuel map no longer follows the ground.
    /// ELI18: Low bushes grow on the high rock. Wet forest grows in the deep places.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Katoomba_PutsHeathHighAndWetForestLow()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("katoomba");

        // Act
        var d = await FuelDemo.BuildDemoFuel("katoomba", terrain, Now);

        // Assert
        Assert.AreSame(terrain.Grid, d.Fuel.Grid);
        var heath = Of(terrain, d, Types(FuelType.Heath));
        var dry = Of(terrain, d, Types(FuelType.DryForestShrubby));
        var wet = Of(terrain, d, Types(FuelType.Rainforest, FuelType.WetForest));
        var rain = Of(terrain, d, Types(FuelType.Rainforest));
        Assert.IsTrue(heath.Share > 0.05 && heath.Tpi > 5 && heath.Tpi > dry.Tpi && heath.High > heath.Low, heath.ToString());
        Assert.IsTrue(wet.Share > 0.03 && wet.Tpi < -10 && wet.Low > 0.6, wet.ToString());
        Assert.IsLessThan(wet.Tpi, rain.Tpi);
        Assert.IsGreaterThan(200, heath.Z - wet.Z);
    }

    /// What:  Katoomba carries the time since fire of the park service, with the 2019-20 fires.
    /// Why:   all fuel is taken as old or as new.
    /// ELI18: The program knows when each place last burnt.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Katoomba_HasTheFireHistory()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("katoomba");

        // Act
        var d = await FuelDemo.BuildDemoFuel("katoomba", terrain, Now);

        // Assert
        var f = d.Fuel;
        int recorded = 0, season = 0, post = 0;
        for (int k = 0; k < f.Type.Length; k++)
        {
            float since = f.TimeSinceFire[k];
            if (!float.IsNaN(since)) recorded++;
            if (since > 6.5 && since < 7.0 && f.LastFireKind[k] == (byte)FireHistoryKind.Wildfire) season++;
            if ((f.Flags![k] & (ushort)FuelFlag.PostFire) != 0) post++;
        }
        Assert.IsGreaterThan(0.3, (double)recorded / f.Type.Length);
        Assert.IsGreaterThan(0.05, (double)season / f.Type.Length);
        Assert.IsGreaterThan(0, post);
        StringAssert.Contains(string.Join(" | ", f.Sources), "NPWS Fire History current to 2026-09-07");
        Assert.IsEmpty(d.History.ActiveFires);
    }

    /// What:  every cell gives finite fuel values for the fire model.
    /// Why:   one bad cell spreads values that are not numbers through the run.
    /// ELI18: Each square of the map has real numbers.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Katoomba_GivesFiniteCellValues()
    {
        // Arrange
        var (_, d) = await Build("katoomba");
        var values = FuelMapExt.MakeCellFuelParams();
        var numbers = typeof(CellFuelParams).GetProperties().Where(p => p.PropertyType == typeof(double) && p.Name != "TimeSinceFire").ToArray();

        // Act
        var bad = new List<string>();
        for (int k = 0; k < d.Fuel.Type.Length; k += 7)
        {
            FuelMapExt.FuelParamsInto(d.Fuel, k, values);
            foreach (var p in numbers)
                if (!double.IsFinite((double)p.GetValue(values)!)) bad.Add($"{p.Name} @{k}");
            if (values.Wrf < 1 || values.Wrf > 6 || values.HOEff < 0) bad.Add($"wrf or canopy @{k}");
        }

        // Assert
        Assert.IsNotEmpty(numbers);
        Assert.IsEmpty(bad, string.Join(", ", bad.Take(10)));
    }

    /// What:  loading and building a demo fuel map takes under 2 seconds.
    /// Why:   a scenario becomes slow to open.
    /// ELI18: The map is ready quickly.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Katoomba_IsBuiltInTwoSeconds()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("katoomba");
        var watch = Stopwatch.StartNew();

        // Act
        await FuelDemo.BuildDemoFuel("katoomba", terrain, Now);

        // Assert
        Assert.IsLessThan(2000, watch.ElapsedMilliseconds);
    }

    /// What:  Grose has wet forest down in the gorge, heath on the plateau, and much of it burnt in 2019-20.
    /// Why:   the gorge case gives a wrong fire.
    /// ELI18: Wet forest is at the bottom of the gorge. Much of the area burnt some years ago.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Grose_HasWetGorgeAndBurntPlateau()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("grose");

        // Act
        var d = await FuelDemo.BuildDemoFuel("grose", terrain, Now);

        // Assert
        var heath = Of(terrain, d, Types(FuelType.Heath));
        var wet = Of(terrain, d, Types(FuelType.Rainforest, FuelType.WetForest));
        Assert.IsTrue(wet.Share > 0.05 && wet.Tpi < -10 && heath.Z - wet.Z > 200 && heath.Tpi > 5, $"{wet} {heath}");
        Assert.IsGreaterThan(0.4, (double)d.Fuel.TimeSinceFire.Count(t => t < 7.5) / d.Fuel.Type.Length);
    }

    /// What:  a replay of 19 December 2019 has Gospers Mountain active, no later fire and older fuel.
    /// Why:   a replay burns fuel that the real fire had not yet burnt.
    /// ELI18: When we go back in time, later fires are not in the map.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_GroseReplay_ExcludesLaterFires()
    {
        // Arrange
        var (_, now) = await Build("grose");

        // Act
        var (_, replay) = await Build("grose", At(2019, 12, 19));

        // Assert
        Assert.IsTrue(replay.History.ActiveFires.Any(r => r.Name == "Gospers Mountain"));
        StringAssert.Contains(string.Join(" ", replay.Warnings), "Gospers Mountain");
        Assert.IsTrue(replay.History.Included.All(r => r.StartDate == null || string.CompareOrdinal(r.StartDate, "2019-12-19") <= 0));
        int older = 0, n = 0;
        for (int k = 0; k < now.Fuel.Type.Length; k++)
        {
            if (!(now.Fuel.TimeSinceFire[k] < 7.5)) continue;
            n++;
            if (!(replay.Fuel.TimeSinceFire[k] < 0.5)) older++;
        }
        Assert.IsGreaterThan(0.95, (double)older / n);
    }

    /// What:  Thredbo has the alpine classes above the snow gums, and wet forest lowest.
    /// Why:   the mountain case has its vegetation in the wrong order.
    /// ELI18: Small plants are highest, then small trees, then tall forest.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_Thredbo_OrdersVegetationByHeight()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("thredbo");

        // Act
        var d = await FuelDemo.BuildDemoFuel("thredbo", terrain, Now);

        // Assert
        var alpine = Of(terrain, d, (_, c) => c is 35 or 37 or 38 or 39);
        var snowGum = Of(terrain, d, Types(FuelType.SnowGumWoodland));
        var wet = Of(terrain, d, Types(FuelType.WetForest));
        Assert.IsTrue(alpine.Share > 0.2 && snowGum.Share > 0.3, $"{alpine} {snowGum}");
        Assert.IsTrue(alpine.Z > snowGum.Z + 150 && snowGum.Z > wet.Z && alpine.Z > 1800, $"{alpine.Z} {snowGum.Z} {wet.Z}");
    }

    /// What:  alpine herbfields and bogs use the grass model, alpine heaths and feldmark the heath model.
    /// Why:   alpine fire spreads with the wrong equation.
    /// ELI18: Each kind of plant cover uses its own fire rule.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_ThredboAlpineClasses_UseTheirFamily()
    {
        // Arrange
        var (_, d) = await Build("thredbo");

        // Act
        var classes = d.Fuel.FuelClass!.Distinct().Select(c => (int)c).Where(c => c is 35 or 37 or 38 or 39).ToList();

        // Assert
        Assert.IsNotEmpty(classes);
        foreach (int c in classes) Assert.AreEqual(c is 39 or 35 ? FuelFamily.Grass : FuelFamily.Heath, Catalogue.ResolveClass(c).Family, $"class {c}");
    }

    /// What:  a replay of 2 January 2020 has Pilot Lookout active, the 2003 fire and the undated 1938 fire.
    /// Why:   old or running fires are lost from the history.
    /// ELI18: The program keeps old fires, also when their day is not known.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_ThredboReplay_KeepsOldAndActiveFires()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("thredbo");

        // Act
        var replay = await FuelDemo.BuildDemoFuel("thredbo", terrain, At(2020, 1, 2));

        // Assert
        Assert.IsTrue(replay.History.ActiveFires.Any(r => r.Name == "Pilot Lookout"));
        Assert.IsTrue(replay.History.Included.Any(r => r.Name == "Kosciuszko"));
        Assert.IsTrue(replay.History.Included.Any(r => r.Season == 1938 && r.DatesKnown == false));
    }

    /// What:  without the vegetation map, terrain and canopy still give a plausible map, flagged as inferred.
    /// Why:   a place without vegetation data gets no fuel or does not say it is a guess.
    /// ELI18: The program makes a careful guess and says that it is a guess.
    [TestMethod]
    [TestCategory("Fuel")]
    public async Task BuildDemoFuel_NoVegetation_InfersAndFlags()
    {
        // Arrange
        var terrain = await DemoTerrain.Load("katoomba");

        // Act
        var d = await FuelDemo.BuildDemoFuel("katoomba", terrain, Now, new DemoFuelOptions { NoVegetation = true });

        // Assert
        Assert.IsTrue(d.Fuel.Flags!.All(f => (f & (ushort)FuelFlag.InferredVegetation) != 0));
        StringAssert.Contains(string.Join(" ", d.Warnings), "inferred");
        Assert.IsGreaterThan(0.5, Of(terrain, d, Types(FuelType.DryForestShrubby, FuelType.WetForest)).Share);
        Assert.IsGreaterThan(0.02, Of(terrain, d, Types(FuelType.Grassland)).Share);
        Assert.IsGreaterThan(0.9, Of(terrain, d, Types(FuelType.WetForest)).Low);
    }
}
