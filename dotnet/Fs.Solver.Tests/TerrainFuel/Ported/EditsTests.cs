// src/fuel/edits.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using static Fs.Solver.Tests.TerrainFuel.FuelFixtures;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class EditsTests
{
    static readonly GridSpec G = Grid.MakeGridSpec(Synthetic.Origin, 1500, 30);
    static readonly Terrain Ground = Analysis.BuildTerrain(G, Synthetic.Plane(G, 0, 0, 800), "flat");
    static readonly TerrainDerived Derived = Analysis.TerrainDerived(Ground);
    static readonly int N = G.Nx * G.Ny;

    static int At(double x, double y) => Grid.CellAt(G, x, y);

    static (double, double) LonLat(double x, double y)
    {
        LatLon p = new LocalProjection(G.Origin).ToLatLon(x, y);
        return (p.Lon, p.Lat);
    }

    /// <summary>Sydney montane dry forest, a 2019-20 wildfire over the west half, canopy 18 m and 0.6 everywhere.</summary>
    static (FuelMapExt Fuel, HistoryRaster History) Base()
    {
        HistoryRaster history = History.RasteriseFireHistory(G,
        [
            new FireHistoryRecord
            {
                Kind = FireHistoryKind.Wildfire, Label = "wf", Name = "wf", StartTime = History.AestTime("2019-12-01", 0),
                EndTime = History.AestTime("2020-01-20", 12), DatesKnown = true, StartDate = "2019-12-01", EndDate = "2020-01-20", Season = 2019,
                Rings = [[LonLat(-800, -800), LonLat(0, -800), LonLat(0, 800), LonLat(-800, 800), LonLat(-800, -800)]],
            },
        ], T0);
        FuelMapExt fuel = Build(Ground, Derived, Filled(N, (byte)13), history, Canopy(N, 18, 0.6f), month: 9);
        return (fuel, history);
    }

    static BrushShape Circle(double x, double y, double radius) => new BrushShape.Circle { X = x, Y = y, Radius = radius };
    static BrushShape Shape(params (double, double)[] points) => new BrushShape.Polygon { Points = points };

    static FuelEdit Edit(string id, double x, double y, double radius, Action<FuelEdit>? set = null)
    {
        var e = new FuelEdit { Id = id, Shape = Circle(x, y, radius) };
        set?.Invoke(e);
        return e;
    }

    static int Apply(FuelMapExt fuel, FuelEdit edit, FuelMapExt from, FuelHistoryCompact history) => Edits.ApplyFuelEdit(fuel, edit, from, history, T0);
    static bool Has(FuelMapExt f, int k, FuelFlag flag) => (f.Flags![k] & (int)flag) != 0;

    /// <summary>
    /// What:  the cells of a circle and of polygons, and the point test of a brush.
    /// Why:   an edit changes exactly these cells.
    /// ELI18: The brush picks the cells whose centre is inside it.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void CellsInBrush_CircleAndPolygon_SelectsTheCentresInside()
    {
        // Arrange
        BrushShape circle = Circle(0, 0, 100), square = Shape((-150, -150), (150, -150), (150, 150), (-150, 150)), line = Shape((0, 0), (1, 1));

        // Act
        int[] c = Edits.CellsInBrush(G, circle), p = Edits.CellsInBrush(G, square), none = Edits.CellsInBrush(G, line);
        bool inCircle = Edits.BrushContains(Circle(0, 0, 10), 5, 5), inSquare = Edits.BrushContains(Shape((-1, -1), (1, -1), (1, 1), (-1, 1)), 0, 0);

        // Assert
        Greater(c.Length, 30);
        Less(c.Length, 40);
        Assert.HasCount(100, p);
        Assert.HasCount(0, none);
        Assert.IsTrue(inCircle);
        Assert.IsTrue(inSquare);
    }

    /// <summary>
    /// What:  setType over a half-burnt area.
    /// Why:   the new fuel must keep the fire history of each cell.
    /// ELI18: When we change the plants, the burnt side stays burnt.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetType_RecomputesFromTheKeptHistory()
    {
        // Arrange
        var (fuel, history) = Base();
        FuelMapExt b = FuelMapExt.CloneFuelMap(fuel);
        int west = At(-300, 0), east = At(300, 0), far = At(700, 700);
        double tsf = (T0 - History.AestTime("2020-01-20", 12)) / (365.25 * 86400e3);

        // Act
        int count = Apply(fuel, Edit("e1", 0, 0, 400, e => e.SetType = FuelType.Heath), b, history.Compact);

        // Assert
        Greater(count, 400);
        foreach (int k in new[] { west, east })
        {
            Assert.AreEqual((int)FuelType.Heath, fuel.Type[k]);
            Assert.AreEqual((int)FuelType.Heath, fuel.FuelClass![k]);
            Assert.IsTrue(Has(fuel, k, FuelFlag.UserEdited));
        }
        Close(fuel.SurfaceLoad[west], 5 * (1 - Math.Exp(-0.2 * tsf)), 4);
        Close(fuel.TimeSinceFire[west], tsf, 4);
        Close(fuel.SurfaceLoad[east], 5, 4);
        Close(fuel.Wrf![east], 1.5, 6);
        Assert.AreEqual(18, fuel.CanopyHeight[east]);
        Assert.AreEqual((int)FuelType.DryForestShrubby, fuel.Type[far]);
        Assert.IsFalse(Has(fuel, far, FuelFlag.UserEdited));
    }

    /// <summary>
    /// What:  setType to non-fuel.
    /// Why:   it is how the user draws a fire break.
    /// ELI18: A road made of bare ground has no fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetTypeNonFuel_MakesAFireBreak()
    {
        // Arrange
        var (fuel, history) = Base();

        // Act
        Apply(fuel, Edit("road", 300, 0, 50, e => e.SetType = FuelType.NonFuel), FuelMapExt.CloneFuelMap(fuel), history.Compact);
        CellFuelParams p = FuelMapExt.FuelParamsAt(fuel, At(300, 0));

        // Assert
        Assert.AreEqual(FuelFamily.None, p.Family);
        Assert.AreEqual(0, p.SurfaceLoad + p.NearSurfaceLoad + p.ElevatedLoad);
        Assert.AreEqual(0, p.HOEff);
    }

    /// <summary>
    /// What:  setTimeSinceFire of 0 and of 3 years.
    /// Why:   it stands for a burn that the user draws.
    /// ELI18: A new burn removes the ground fuel. After three years some is back.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetTimeSinceFire_AddsAFullBurn()
    {
        // Arrange
        var (fuel, history) = Base();
        var (later, _) = Base();
        int k = At(300, 0);

        // Act
        Apply(fuel, Edit("bb", 300, 0, 60, e => e.SetTimeSinceFire = 0), FuelMapExt.CloneFuelMap(fuel), history.Compact);
        Apply(later, Edit("bb", 300, 0, 60, e => e.SetTimeSinceFire = 3), FuelMapExt.CloneFuelMap(later), history.Compact);

        // Assert
        Close(fuel.SurfaceLoad[k], 0, 6);
        Close(fuel.NearSurfaceLoad[k], 0, 6);
        Close(fuel.ElevatedLoad[k], 4.9 / 2, 5);
        Close(fuel.BarkLoad[k], 2.67 / 2, 5);
        Close(fuel.CanopyLoad![k], 3.5, 5);
        Close(fuel.TimeSinceFire[k], 0, 6);
        Assert.AreEqual((int)FireHistoryKind.PrescribedBurn, fuel.LastFireKind[k]);
        Assert.IsFalse(Has(fuel, k, FuelFlag.NoFireRecord));
        Close(later.SurfaceLoad[k], 14.5 * (1 - Math.Exp(-0.17 * 3)), 4);
        Close(later.TimeSinceFire[k], 3, 5);
    }

    /// <summary>
    /// What:  setType after setTimeSinceFire on the same cells.
    /// Why:   the drawn burn must not be lost.
    /// ELI18: A change of plants keeps the burn that we drew before.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetTypeAfterABurn_KeepsTheBurn()
    {
        // Arrange
        var (fuel, history) = Base();
        FuelMapExt b = FuelMapExt.CloneFuelMap(fuel);
        int k = At(300, 0);
        Apply(fuel, Edit("bb", 300, 0, 60, e => e.SetTimeSinceFire = 2), b, history.Compact);

        // Act
        Apply(fuel, Edit("ty", 300, 0, 60, e => e.SetType = FuelType.Heath), b, history.Compact);

        // Assert
        Close(fuel.TimeSinceFire[k], 2, 5);
        Close(fuel.SurfaceLoad[k], 5 * (1 - Math.Exp(-0.2 * 2)), 4);
    }

    /// <summary>
    /// What:  hazard changes beyond the range 0 to 4.
    /// Why:   the load comes from the hazard score.
    /// ELI18: A hazard score stays between 0 and 4, and the fuel amount follows it.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_HazardDeltas_ClampAndSetTheLoads()
    {
        // Arrange
        var (fuel, history) = Base();
        int k = At(300, 0);
        double before = fuel.SurfaceHazard[k];
        FuelEdit edit = Edit("h", 300, 0, 60, e =>
        {
            e.SurfaceHazardDelta = -0.15;
            e.NearSurfaceHazardDelta = 5;
            e.ElevatedHazardDelta = -9;
            e.BarkHazardDelta = 1;
        });

        // Act
        Apply(fuel, edit, FuelMapExt.CloneFuelMap(fuel), history.Compact);

        // Assert
        Close(fuel.SurfaceHazard[k], before - 0.15, 5);
        Close(fuel.SurfaceLoad[k], Hazard.LoadFromFhs(HazardLayer.Surface, before - 0.15), 5);
        Assert.AreEqual(4, fuel.NearSurfaceHazard[k]);
        Assert.AreEqual(4, fuel.NearSurfaceLoad[k]);
        Assert.AreEqual(0, fuel.ElevatedHazard[k]);
        Assert.AreEqual(0, fuel.ElevatedLoad[k]);
        Assert.AreEqual(4, fuel.BarkHazard[k]);
        Assert.AreEqual(7, fuel.BarkLoad[k]);
        Assert.IsTrue(Has(fuel, k, FuelFlag.HeavyFuel));
    }

    /// <summary>
    /// What:  a set elevated height and repeated moisture changes.
    /// Why:   the offset has limits.
    /// ELI18: Extra moisture stays between minus 10 and plus 40 points.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_HeightAndMoisture_SetAndClamp()
    {
        // Arrange
        var (fuel, history) = Base();
        int k = At(0, 0);
        FuelMapExt b = FuelMapExt.CloneFuelMap(fuel);

        // Act
        Apply(fuel, Edit("m", 0, 0, 40, e => { e.ElevatedHeight = 3.5; e.MoistureDelta = 25; }), b, history.Compact);
        (float Height, float Moisture) first = (fuel.ElevatedHeight[k], fuel.MoistureOffset![k]);
        Apply(fuel, Edit("m2", 0, 0, 40, e => e.MoistureDelta = 25), b, history.Compact);
        float second = fuel.MoistureOffset![k];
        Apply(fuel, Edit("m3", 0, 0, 40, e => e.MoistureDelta = -100), b, history.Compact);

        // Assert
        Assert.AreEqual((3.5f, 25f), first);
        Assert.AreEqual(40, second);
        Assert.AreEqual(-10, fuel.MoistureOffset![k]);
    }

    /// <summary>
    /// What:  setType on a class that has its own moisture offset.
    /// Why:   the old class offset must leave with the old class.
    /// ELI18: A change of plants also changes their natural wetness.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetType_SwapsTheClassMoistureOffset()
    {
        // Arrange
        FuelMapExt fuel = Build(Ground, Derived, Filled(N, (byte)34), month: 9);
        int k = At(0, 0);
        FuelHistoryCompact empty = History.RasteriseFireHistory(G, [], T0).Compact;
        float built = fuel.MoistureOffset![k];

        // Act
        Apply(fuel, Edit("d", 0, 0, 40, e => e.MoistureDelta = 2), FuelMapExt.CloneFuelMap(fuel), empty);
        float raised = fuel.MoistureOffset![k];
        Apply(fuel, Edit("t", 0, 0, 40, e => e.SetType = FuelType.Heath), FuelMapExt.CloneFuelMap(fuel), empty);

        // Assert
        Assert.AreEqual(3, built);
        Assert.AreEqual(5, raised);
        Assert.AreEqual(2, fuel.MoistureOffset![k]);
        Assert.AreEqual((int)FuelType.Heath, Catalogue.ResolveClass(fuel.FuelClass![k]).ClassId);
    }

    /// <summary>
    /// What:  edits that have nothing to change.
    /// Why:   the count tells the caller if the map changed.
    /// ELI18: An edit that does nothing is counted as zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_NothingToChange_CountsNoCell()
    {
        // Arrange
        var (fuel, history) = Base();
        Apply(fuel, Edit("road", 300, 0, 50, e => e.SetType = FuelType.NonFuel), FuelMapExt.CloneFuelMap(fuel), history.Compact);
        int road = At(300, 0), k = At(-300, 0);
        FuelMapExt b = FuelMapExt.CloneFuelMap(fuel);
        int flags = fuel.Flags![road];
        float load = fuel.SurfaceLoad[k];

        // Act
        int nonFuel = Apply(fuel, Edit("h", 300, 0, 40, e => { e.SurfaceHazardDelta = 1; e.ElevatedHeight = 2; }), b, history.Compact);
        float roadLoad = fuel.SurfaceLoad[road];
        int roadFlags = fuel.Flags![road];
        int none = Apply(fuel, Edit("none", -300, 0, 60), b, history.Compact);
        int nan = Apply(fuel, Edit("nan", -300, 0, 60, e => { e.SurfaceHazardDelta = double.NaN; e.MoistureDelta = double.NaN; }), b, history.Compact);
        bool edited = Has(fuel, k, FuelFlag.UserEdited);
        int moisture = Apply(fuel, Edit("m", 300, 0, 40, e => e.MoistureDelta = 3), b, history.Compact);

        // Assert
        Assert.AreEqual(0, nonFuel);
        Assert.AreEqual(0, roadLoad);
        Assert.AreEqual(flags, roadFlags);
        Assert.AreEqual(0, none);
        Assert.AreEqual(0, nan);
        Assert.AreEqual(load, fuel.SurfaceLoad[k]);
        Assert.IsFalse(edited);
        Greater(moisture, 0);
    }

    /// <summary>
    /// What:  the inferred-vegetation flag after a burn edit and after a type edit.
    /// Why:   a type that the user sets is no longer a guess.
    /// ELI18: When the user names the plants, the map no longer says "guessed".
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_SetTypeOnAnInferredCell_ClearsTheInferredFlag()
    {
        // Arrange
        HistoryRaster history = History.RasteriseFireHistory(G, [], T0);
        FuelMapExt fuel = Build(Ground, Derived, Filled(N, (byte)Catalogue.ClassInfer), history, month: 9);
        int k = At(0, 0);
        bool built = Has(fuel, k, FuelFlag.InferredVegetation);
        FuelMapExt b = FuelMapExt.CloneFuelMap(fuel);

        // Act
        Apply(fuel, Edit("t", 0, 0, 40, e => e.SetTimeSinceFire = 2), b, history.Compact);
        bool afterBurn = Has(fuel, k, FuelFlag.InferredVegetation);
        Apply(fuel, Edit("s", 0, 0, 40, e => e.SetType = (FuelType)fuel.Type[k]), b, history.Compact);

        // Assert
        Assert.IsTrue(built);
        Assert.IsTrue(afterBurn);
        Assert.IsFalse(Has(fuel, k, FuelFlag.InferredVegetation));
        Close(fuel.TimeSinceFire[k], 2, 5);
    }

    /// <summary>
    /// What:  the same edits applied twice to copies of the base, and with one removed.
    /// Why:   undo works by replaying the other edits on the base.
    /// ELI18: The same edits give the same map. Without one edit, its effect is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_ReplayOnTheBase_IsRepeatable()
    {
        // Arrange
        var (b, history) = Base();
        FuelEdit[] edits =
        [
            Edit("a", 0, 0, 300, e => e.SetType = FuelType.WetForest),
            Edit("b", 100, 0, 200, e => e.SetTimeSinceFire = 1),
            Edit("c", -100, 0, 200, e => e.SurfaceHazardDelta = 0.5),
        ];
        FuelMapExt Run(params FuelEdit[] list)
        {
            FuelMapExt w = FuelMapExt.CloneFuelMap(b);
            foreach (FuelEdit e in list) Apply(w, e, b, history.Compact);
            return w;
        }
        int k = At(150, 0);

        // Act
        FuelMapExt all = Run(edits), again = Run(edits), without = Run(edits[0], edits[2]);

        // Assert
        CollectionAssert.AreEqual(all.SurfaceLoad, again.SurfaceLoad);
        Close(all.TimeSinceFire[k], 1, 5);
        Assert.IsTrue(float.IsNaN(without.TimeSinceFire[k]));
        Assert.AreEqual((int)FuelType.WetForest, without.Type[k]);
        Close(without.SurfaceLoad[k], 17, 4);
        Assert.AreEqual((int)FuelType.DryForestShrubby, b.Type[k]);
        Assert.IsNull(b.SyntheticBurnTime);
    }

    /// <summary>
    /// What:  a hazard change on a map that has no value per cell.
    /// Why:   it set the litter to zero.
    /// ELI18: A change on an empty value starts from the usual value of the fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_MapWithoutCellValues_StartsFromTheTypeRow()
    {
        // Arrange
        float[] Nan() => Filled(N, float.NaN);
        var fuel = new FuelMapExt
        {
            Grid = G, Type = Filled(N, (byte)FuelType.DryForestShrubby), SurfaceHazard = Nan(), NearSurfaceHazard = Nan(), NearSurfaceHeight = Nan(),
            ElevatedHazard = Nan(), ElevatedHeight = Nan(), BarkHazard = Nan(), SurfaceLoad = Nan(), NearSurfaceLoad = Nan(), ElevatedLoad = Nan(),
            BarkLoad = Nan(), CanopyHeight = Nan(), CanopyCover = Nan(), Curing = Nan(), TimeSinceFire = Nan(), LastFireKind = new byte[N], Sources = ["test"],
        };
        FuelMapExt baseMap = FuelMapExt.CloneFuelMap(fuel), work = FuelMapExt.CloneFuelMap(baseMap);
        int k = At(0, 0);
        CellFuelParams before = FuelMapExt.FuelParamsAt(work, k);
        var empty = new FuelHistoryCompact { RecStart = new uint[N + 1], RecIndex = [], Tb = [], Kind = [] };
        FuelEdit edit = Edit("litter", 0, 0, 100, e => { e.SurfaceHazardDelta = 0.5; e.BarkHazardDelta = 1; });

        // Act
        int changed = Apply(work, edit, baseMap, empty);
        CellFuelParams after = FuelMapExt.FuelParamsAt(work, k);

        // Assert
        Greater(changed, 0);
        Close(after.FhsS, Math.Min(4, before.FhsS + 0.5), 6);
        Close(after.SurfaceLoad, Hazard.LoadFromFhs(HazardLayer.Surface, Math.Min(4, before.FhsS + 0.5)), 4);
        Greater(after.SurfaceLoad, before.SurfaceLoad);
        Close(after.BarkHazard, Math.Min(4, before.BarkHazard + 1), 6);
        Close(after.NearSurfaceLoad, before.NearSurfaceLoad, 6);
        Close(after.ElevatedLoad, before.ElevatedLoad, 6);
    }
}
