// The cliff rule (D46): the table of studies/cliff-effect/SPEC-FOR-CSHARP.md, the terrain it gives, and its counts at the three sites of the study.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.SimRuns;

namespace Fs.Solver.Tests.Cliffs;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class CliffRuleTests
{
    /// <summary>
    /// What:  the two answers of the rule (wall today, opens) for the thirteen cells of the specification.
    /// Why:   a limit read the wrong way round would open bare cliffs, or keep every wooded slope shut.
    /// ELI18: A steep cell with many trees opens. A cliff, a cell with few trees and a cell without tree data stay walls.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    [DataRow(20f, 0f, 28f, true, 0.9f, false, false)]
    [DataRow(45f, 0f, 50f, true, 0.9f, false, false)]
    [DataRow(48f, 0f, 54f, true, 0.9f, true, true)]
    [DataRow(48f, 0f, 54f, true, 0.7f, true, true)]
    [DataRow(48f, 0f, 54f, true, 0.69f, true, false)]
    [DataRow(48f, 0f, 54f, false, 0.9f, true, false)]
    [DataRow(48f, 0f, 54f, true, float.NaN, true, false)]
    [DataRow(62f, 0.67f, 74f, true, 0.1f, true, false)]
    [DataRow(60f, 0.22f, 63f, true, 0.8f, true, true)]
    [DataRow(60.5f, 0.22f, 63f, true, 0.8f, true, false)]
    [DataRow(38f, 0.22f, 62f, true, 0.85f, true, true)]
    [DataRow(50f, 0.33f, 66f, true, 0.85f, true, false)]
    [DataRow(50f, 0.3f, 61f, true, 0.85f, true, false)]
    public void Opens_CellOfTheSpecification_GivesItsTwoAnswers(float slope, float cliff, float p90, bool valid, float cover, bool wallToday, bool opens)
    {
        // Arrange
        (bool, bool) expected = (wallToday, opens);

        // Act
        (bool, bool) got = (CliffRule.WallToday(slope, cliff, p90), CliffRule.Opens(slope, cliff, p90, valid, cover));

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>A plain with a straight step of 48 degrees across it, and the slopes inside its cells.</summary>
    static Terrain Step()
    {
        Terrain t = SpreadKit.SyntheticTerrain(1200, 30, (x, _) => 500 + Math.Clamp(x, 0, 150) * Math.Tan(48 * SpreadKit.Deg));
        int n = t.Elevation.Length;
        t.CliffFraction = new float[n];
        t.SlopeP90Deg = [.. t.SlopeDeg.Select(s => s + 4)];
        return t;
    }

    static float[] Everywhere(Terrain t, float v)
    {
        var a = new float[t.Elevation.Length];
        Array.Fill(a, v);
        return a;
    }

    static byte[] Known(Terrain t) => [.. t.Elevation.Select(_ => (byte)1)];

    static byte[] Walls(Terrain t) => TerrainFeaturesExt.ComputeTerrainFeatures(t, Analysis.TerrainDerived(t)).Cliff;

    /// <summary>
    /// What:  the walls of the spread model on a wooded step of 48 degrees, after the rule.
    /// Why:   the terrain would change but the fire would still stop, because the model finds its walls again from the terrain.
    /// ELI18: After the rule, fire can climb the wooded step.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void OpenWalls_WoodedStep_LeavesNoWallForTheSpreadModel()
    {
        // Arrange
        Terrain t = Step();
        int before = Walls(t).Count(w => w != 0);

        // Act
        OpenedWalls o = CliffRule.OpenWalls(t, Everywhere(t, 0.9f), Known(t));

        // Assert
        Assert.IsGreaterThan(0, before);
        Assert.AreEqual(before, o.Count);
        Assert.AreEqual(0, Walls(o.Terrain).Count(w => w != 0));
    }

    /// <summary>
    /// What:  the heights and the slopes after the rule, and the terrain that was given.
    /// Why:   the fire would climb a slope that is not there, or a second build would start from a changed terrain.
    /// ELI18: The rule changes only the label "cliff". The shape of the ground stays.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void OpenWalls_WoodedStep_KeepsTheShapeOfTheGround()
    {
        // Arrange
        Terrain t = Step();
        byte[] landform = [.. t.Landform];

        // Act
        OpenedWalls o = CliffRule.OpenWalls(t, Everywhere(t, 0.9f), Known(t));

        // Assert
        Assert.AreSame(t.Elevation, o.Terrain.Elevation);
        Assert.AreSame(t.SlopeDeg, o.Terrain.SlopeDeg);
        CollectionAssert.AreEqual(landform, t.Landform);
    }

    /// <summary>
    /// What:  the terrain that the rule gives when there is no canopy map.
    /// Why:   without tree data the app would open cliffs, or a build without the map would no longer give the bits of the TypeScript.
    /// ELI18: No tree data: no cliff opens.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void OpenWalls_NoCanopy_ReturnsTheSameTerrain()
    {
        // Arrange
        Terrain t = Step();

        // Act
        OpenedWalls o = CliffRule.OpenWalls(t, null, null);

        // Assert
        Assert.AreSame(t, o.Terrain);
    }

    internal sealed record SiteCount(int Walls, int Opened, int Left, int Added, int StillBare);

    /// <summary>The site of the study: 6 km, 30 m cells, and the counts of the rule on it.</summary>
    internal static SiteCount Count(string site, CliffOpeningParams? p = null)
    {
        ScenarioData sc = DemoScenarios.Demo(site, extent: 6000, tier: TierRequest.Fast, duration: 4 * 3600, options: new SimOptionsPatch { FireCellSize = 30 });
        Terrain t = sc.Terrain;
        GridSpec g = t.Grid;
        CanopyLayer canopy = Layers.LoadCanopyLayer(g, new LayerContext { Centre = sc.Origin, Extent = 6000, DemoSiteId = site, Online = false }).GetAwaiter().GetResult();
        OpenedWalls o = CliffRule.OpenWalls(t, canopy.Canopy!.Cover, canopy.Canopy.Valid, sc.TerrainHiRes, p);
        byte[] before = Walls(t), after = Walls(o.Terrain);
        // The fuel of an opened cell with the opened terrain: the classes the vegetation map gives, and those worked out where it has none.
        var fuel = (FuelMapExt)sc.Fuel;
        FuelMap rebuilt = Rebuild(sc, o.Terrain, canopy);
        int opened = 0, added = 0, bare = 0;
        for (int k = 0; k < before.Length; k++)
        {
            if (before[k] == 0 && after[k] != 0) added++;
            if (before[k] == 0 || after[k] != 0) continue;
            opened++;
            if (rebuilt.Type[k] is (byte)FuelType.NonFuel or (byte)FuelType.Water) bare++;
        }
        Assert.HasCount(fuel.Type.Length, rebuilt.Type);
        return new SiteCount(before.Count(w => w != 0), opened, after.Count(w => w != 0), added, bare);
    }

    static FuelMap Rebuild(ScenarioData sc, Terrain terrain, CanopyLayer canopy)
    {
        var ctx = new LayerContext { Centre = sc.Origin, Extent = 6000, DemoSiteId = canopy.Info.SiteId, Online = false };
        VectorLayer veg = Layers.LoadVegetationLayer(ctx).GetAwaiter().GetResult();
        VegetationRaster raster = Svtm.RasteriseVegetation(terrain.Grid, Svtm.ParseVegetation(veg.Geojson!.Value), terrain);
        VectorLayer past = Layers.LoadFireHistoryLayer(ctx).GetAwaiter().GetResult();
        ParsedFireHistory parsed = History.ParseFireHistoryWithMeta(past.Geojson!.Value);
        HistoryRaster history = History.RasteriseFireHistory(terrain.Grid, parsed.Records, sc.StartTime, new RasteriseHistoryOptions { VerDate = parsed.VerDate, ClassId = raster.ClassId });
        FuelBuildContext b = ((FuelMapExt)sc.Fuel).BuildContext!;
        return FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain, Derived = Analysis.TerrainDerived(sc.Terrain), ClassId = raster.ClassId, MinorityWet = raster.MinorityWet, History = history,
            Canopy = new CanopyRaster { Height = canopy.Canopy!.Height, Cover = canopy.Canopy.Cover, Valid = canopy.Canopy.Valid },
            T0 = b.T0, DroughtFactor = b.DroughtFactor, Kbdi = b.Kbdi, Month = b.Month,
        });
    }

    /// <summary>
    /// What:  walls, opened cells, walls left, new walls and opened cells without fuel at the three sites of the study.
    /// Why:   the C# would open other cells than those that the evidence was collected for.
    /// ELI18: At three real places we count the cells that open. The counts are those of the study.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    [DataRow("katoomba", 1811, 433, 1378, 2)]
    [DataRow("kanangra", 2951, 1112, 1839, 1)]
    [DataRow("grose", 1791, 359, 1432, 4)]
    public void OpenWalls_SiteOfTheStudy_OpensTheCountedCells(string site, int walls, int opened, int left, int bare)
    {
        // Arrange
        var expected = new SiteCount(walls, opened, left, 0, bare);

        // Act
        SiteCount got = Count(site);

        // Assert
        Assert.AreEqual(expected, got);
    }
}
