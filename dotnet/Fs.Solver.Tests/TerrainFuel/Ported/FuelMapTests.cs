// src/fuel/fuelMap.test.ts carried over.
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using static Fs.Solver.Tests.TerrainFuel.FuelFixtures;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class FuelMapTests
{
    const int Infer = Catalogue.ClassInfer;
    const int W = (int)FireHistoryKind.Wildfire, Pb = (int)FireHistoryKind.PrescribedBurn;

    sealed record Scene(GridSpec Grid, Terrain Terrain, TerrainDerived Derived, int N);

    /// <summary>A flat square at 800 m with no aspect and no small-scale position, changed per test.</summary>
    static Scene Flat(int cells = 10)
    {
        GridSpec grid = Grid.MakeGridSpec(Synthetic.Origin, cells * 30, 30);
        Terrain terrain = Analysis.BuildTerrain(grid, Synthetic.Plane(grid, 0, 0, 800), "flat");
        int n = grid.Nx * grid.Ny;
        TerrainDerived d = Analysis.TerrainDerived(terrain);
        var derived = new TerrainDerived
        {
            TpiSmall = new float[n], PlanCurvature = d.PlanCurvature, ProfileCurvature = d.ProfileCurvature, Hxx = d.Hxx, Hyy = d.Hyy, Hxy = d.Hxy,
            RelPos = d.RelPos, LocalRelief = d.LocalRelief, HeightAboveValley = d.HeightAboveValley, Thresholds = d.Thresholds,
        };
        terrain.Landform = Filled(n, (byte)Landform.Flat);
        terrain.AspectDeg = Filled(n, float.NaN);
        terrain.Elevation = Filled(n, 800f);
        terrain.CliffFraction = new float[n];
        return new Scene(grid, terrain, derived, n);
    }

    /// <summary>A history raster with the given records per cell (years before T0, kind).</summary>
    static HistoryRaster HistoryOf(GridSpec grid, Dictionary<int, (double Years, int Kind)[]> perCell)
    {
        HistoryRaster h = History.EmptyHistory(grid);
        int n = grid.Nx * grid.Ny;
        var tb = new List<double>();
        var kind = new List<byte>();
        var index = new List<uint>();
        var start = new uint[n + 1];
        for (int k = 0; k < n; k++)
        {
            start[k] = (uint)index.Count;
            foreach (var (years, kd) in perCell.GetValueOrDefault(k, []).OrderByDescending(r => r.Years))
            {
                index.Add((uint)tb.Count);
                tb.Add(T0 - years * FuelParams.YearMs);
                kind.Add((byte)kd);
            }
        }
        start[n] = (uint)index.Count;
        h.Compact = new FuelHistoryCompact { RecStart = start, RecIndex = [.. index], Tb = [.. tb], Kind = [.. kind] };
        h.Source = "test history";
        return h;
    }

    static HistoryRaster OneCell(Scene s, params (double, int)[] records) => HistoryOf(s.Grid, new() { [0] = records });

    static FuelMapExt Map(Scene s, int cls, HistoryRaster? history = null, CanopyRaster? canopy = null, double droughtFactor = 7, double kbdi = 60,
        int month = 1, byte[]? minorityWet = null, Action<FuelParams>? parameters = null) =>
        Build(s.Terrain, s.Derived, Filled(s.N, (byte)cls), history, canopy, droughtFactor, kbdi, month, minorityWet, parameters);

    static CellFuelParams Cell(FuelMap f, int k = 0) => FuelMapExt.FuelParamsAt(f, k);
    static bool Has(FuelMapExt f, int k, FuelFlag flag) => (f.Flags![k] & (int)flag) != 0;

    /// <summary>
    /// What:  a map of one forest class with no history: loads, hazards, heights, flags and sources.
    /// Why:   this is the base state of every run.
    /// ELI18: An unburnt forest has its full fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_SteadyState_GivesTheClassValues()
    {
        // Arrange
        Scene s = Flat();
        const int k = 12;

        // Act
        FuelMapExt f = Map(s, 13);

        // Assert
        Assert.AreSame(s.Terrain.Grid, f.Grid);
        foreach (Array a in new Array[] { f.Type, f.SurfaceLoad, f.Wrf!, f.Flags!, f.FuelClass!, f.CanopyHeightEff!, f.FaBlendW! }) Assert.AreEqual(s.N, a.Length);
        Assert.AreEqual((int)FuelType.DryForestShrubby, f.Type[k]);
        Assert.AreEqual(13, f.FuelClass![k]);
        Close(f.SurfaceLoad[k], 14.5, 5);
        Close(f.NearSurfaceLoad[k], 1.9, 5);
        Close(f.ElevatedLoad[k], 4.9, 5);
        Close(f.CanopyLoad![k], 3.5, 5);
        Close(f.SurfaceHazard[k], 3.4, 5);
        Assert.AreEqual(3, f.BarkHazard[k]);
        Close(f.Wrf![k], 3.5, 6);
        Assert.AreEqual(20, f.CanopyHeight[k]);
        Assert.AreEqual(20, f.CanopyHeightEff![k]);
        Assert.IsTrue(float.IsNaN(f.TimeSinceFire[k]));
        Assert.IsTrue(Has(f, k, FuelFlag.NoFireRecord));
        Assert.IsTrue(Has(f, k, FuelFlag.Stringybark));
        Assert.IsTrue(Has(f, k, FuelFlag.HeavyFuel));
        Assert.IsFalse(Has(f, k, FuelFlag.WetSubmodel));
        StringAssert.Contains(f.Sources[0], "SVTM");
    }

    /// <summary>
    /// What:  canopy height and cover from the canopy height model, with the floor on the effective height.
    /// Why:   the wind below the trees depends on them.
    /// ELI18: The measured trees are used, but never much lower than usual.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_CanopyRaster_SetsTheEffectiveHeight()
    {
        // Arrange
        Scene s = Flat();

        // Act
        FuelMapExt low = Map(s, 13, canopy: Canopy(s.N, 13, 0.7f)), tall = Map(s, 13, canopy: Canopy(s.N, 25, 0.7f));
        FuelMapExt grass = Map(s, (int)FuelType.Grassland, canopy: Canopy(s.N, 2, 0.05f)), heath = Map(s, 32, canopy: Canopy(s.N, 2, 0.3f));
        FuelMapExt under = Map(s, 32, canopy: Canopy(s.N, 10, 0.2f));

        // Assert
        Assert.AreEqual(13, low.CanopyHeight[0]);
        Close(low.CanopyCover[0], 0.7, 6);
        Assert.AreEqual(16, low.CanopyHeightEff![0]);
        Assert.AreEqual(25, tall.CanopyHeightEff![0]);
        Assert.AreEqual(0, grass.CanopyHeightEff![0]);
        Assert.AreEqual(0, heath.CanopyHeightEff![0]);
        Assert.IsFalse(Has(heath, 0, FuelFlag.UnderWoodland));
        Assert.IsTrue(Has(under, 0, FuelFlag.UnderWoodland));
        Assert.AreEqual(10, under.CanopyHeightEff![0]);
        Assert.IsTrue(Cell(under).UnderWoodland);
    }

    /// <summary>
    /// What:  the wind reduction factor on a ridge, under open canopy and after a fire.
    /// Why:   it sets the wind that reaches the flames.
    /// ELI18: Ridges, thin trees and recent fires let more wind through.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_RidgeCoverAndFire_AdjustTheWindReduction()
    {
        // Arrange
        Scene s = Flat();
        Array.Fill(s.Terrain.Landform, (byte)Landform.Ridge);

        // Act
        float ridge = Map(s, 13, canopy: Canopy(s.N, 10, 0.7f)).Wrf![0];
        float sheltered = Map(s, 13, canopy: Canopy(s.N, 14, 0.7f)).Wrf![0];
        float wet = Map(s, (int)FuelType.WetForest, canopy: Canopy(s.N, 10, 0.7f)).Wrf![0];
        float open = Map(s, 13, canopy: Canopy(s.N, 10, 0.2f)).Wrf![0];
        float clamped = Map(s, (int)FuelType.Heath, canopy: Canopy(s.N, 2, 0.2f)).Wrf![0];
        float grass = Map(s, (int)FuelType.Grassland).Wrf![0];
        Array.Fill(s.Terrain.Landform, (byte)Landform.MidSlope);
        FuelMapExt burnt = Map(s, 13, OneCell(s, (5, W)));

        // Assert
        Close(ridge, 3.0, 6);
        Close(sheltered, 3.5, 6);
        Close(wet, 4.5, 6);
        Close(open, 2.0, 6);
        Close(clamped, 1.5, 6);
        Close(grass, 1.2, 6);
        Assert.IsTrue(Has(burnt, 0, FuelFlag.PostFire));
        Close(burnt.Wrf![0], 3.0, 6);
        Close(burnt.ElevatedHeight[0], 2.0 * 1.125, 6);
        Assert.IsFalse(Has(burnt, 1, FuelFlag.PostFire));
    }

    /// <summary>
    /// What:  grass curing by month, height, class and drought factor.
    /// Why:   cured grass burns fast; green grass barely.
    /// ELI18: Grass is drier in summer and in drought, and greener high up.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow((int)FuelType.Grassland, 1, 7.0, 0, 96.0)]
    [DataRow((int)FuelType.Grassland, 1, 7.0, 1, 81.0)]
    [DataRow(39, 1, 7.0, 1, 66.0)]
    [DataRow((int)FuelType.Grassland, 10, 5.0, 0, 60.0)]
    [DataRow((int)FuelType.Grassland, 2, 10.0, 0, 100.0)]
    [DataRow((int)FuelType.Grassland, 7, 0.0, 0, 30.0)]
    [DataRow((int)FuelType.NonFuel, 7, 0.0, 0, 0.0)]
    public void BuildFuelMap_MonthHeightAndDrought_SetTheCuring(int cls, int month, double df, int cell, double curing)
    {
        // Arrange
        Scene s = Flat();
        s.Terrain.Elevation[1] = 1500;

        // Act
        FuelMapExt f = Map(s, cls, month: month, droughtFactor: df);

        // Assert
        Assert.AreEqual((float)curing, f.Curing[cell]);
    }

    /// <summary>
    /// What:  the grass state at its load limits and per class.
    /// Why:   grazed grass spreads slower than natural grass.
    /// ELI18: More grass means a more natural state.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void GrassState_LoadsAndClasses_FollowTheLimits()
    {
        // Arrange
        Scene s = Flat();

        // Act
        GrassState[] byLoad = [.. new[] { 6, 5.9, 3, 2.9 }.Select(FuelMapExt.GrassStateFromLoad)];
        GrassState Of(int cls, HistoryRaster? h = null) => Cell(Map(s, cls, h)).GrassState;
        GrassState burnt = Of((int)FuelType.Grassland, OneCell(s, (0.5, W)));

        // Assert
        CollectionAssert.AreEqual(new[] { GrassState.Natural, GrassState.Grazed, GrassState.Grazed, GrassState.EatenOut }, byLoad);
        Assert.AreEqual(GrassState.Grazed, Of((int)FuelType.Grassland));
        Assert.AreEqual(GrassState.Natural, Of((int)FuelType.GrassyWoodland));
        Assert.AreEqual(GrassState.EatenOut, Of((int)FuelType.Urban));
        Assert.AreEqual(GrassState.EatenOut, Of(35));
        Assert.AreEqual(GrassState.EatenOut, Of(48));
        Assert.AreEqual(GrassState.Grazed, Of(39));
        Assert.AreEqual(GrassState.EatenOut, burnt);
    }

    /// <summary>
    /// What:  the grass wind adjustment factor by class and canopy cover.
    /// Why:   it turns the forecast wind into the wind on the grass.
    /// ELI18: Under more trees the grass gets less wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_CanopyCover_SetsTheGrassWindFactor()
    {
        // Arrange
        Scene s = Flat();

        // Act
        double open = Cell(Map(s, (int)FuelType.GrassyWoodland, canopy: Canopy(s.N, 12, 0.2f))).GrassWaf;
        double closed = Cell(Map(s, (int)FuelType.GrassyWoodland, canopy: Canopy(s.N, 12, 0.5f))).GrassWaf;
        double grass = Cell(Map(s, (int)FuelType.Grassland)).GrassWaf, urban = Cell(Map(s, (int)FuelType.Urban)).GrassWaf;

        // Assert
        Assert.AreEqual(0.5, open);
        Assert.AreEqual(0.3, closed);
        Assert.AreEqual(1.0, grass);
        Assert.AreEqual(0.3, urban);
    }

    /// <summary>
    /// What:  the extra moisture of class 34 below a KBDI of 100.
    /// Why:   swampy heath stays damp until the drought is strong.
    /// ELI18: This class is wetter, except in a strong drought.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(34, 60.0, 3)]
    [DataRow(34, 120.0, 0)]
    [DataRow(32, 60.0, 0)]
    public void BuildFuelMap_Kbdi_SetsTheMoistureOffset(int cls, double kbdi, int offset)
    {
        // Arrange
        Scene s = Flat();

        // Act
        FuelMapExt f = Map(s, cls, kbdi: kbdi);

        // Assert
        Assert.AreEqual(offset, f.MoistureOffset![0]);
    }

    /// <summary>
    /// What:  the topographic blend weight by small-scale position and aspect.
    /// Why:   sheltered wet gullies stay damp.
    /// ELI18: Low, south-facing wet forest gets the most shelter from drying.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FaBlendWeight_PositionAndAspect_AppliesToWetForestOnly()
    {
        // Arrange
        Scene s = Flat();
        Array.Fill(s.Derived.TpiSmall, 30f);

        // Act
        double flat = FuelMapExt.FaBlendWeight(30, double.NaN), south = FuelMapExt.FaBlendWeight(30, 315), north = FuelMapExt.FaBlendWeight(30, 135);
        double below = FuelMapExt.FaBlendWeight(-5, 315), half = FuelMapExt.FaBlendWeight(15, 315);
        double wet = Cell(Map(s, (int)FuelType.WetForest)).FaBlendW, rain = Cell(Map(s, (int)FuelType.Rainforest)).FaBlendW, dry = Cell(Map(s, 13)).FaBlendW;

        // Assert
        Close(flat, 0.5, 9);
        Close(south, 1, 9);
        Close(north, 0, 9);
        Assert.AreEqual(0, below);
        Close(half, 0.5, 9);
        Close(wet, 0.5, 6);
        Close(rain, 0.5, 6);
        Assert.AreEqual(0, dry);
    }

    /// <summary>
    /// What:  the Cliff, inferred, wet minority, wet and ribbon bark flags.
    /// Why:   later modules change the fire by these flags.
    /// ELI18: Each special cell has its mark.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_SpecialCells_SetsTheirFlags()
    {
        // Arrange
        Scene s = Flat();
        s.Terrain.CliffFraction![3] = 0.4f;
        var minorityWet = new byte[s.N];
        minorityWet[4] = 1;
        minorityWet[6] = 1;
        byte[] cls = Filled(s.N, (byte)30);
        cls[4] = 13;
        cls[5] = Infer;

        // Act
        FuelMapExt f = Build(s.Terrain, s.Derived, cls, minorityWet: minorityWet);

        // Assert
        Assert.IsTrue(Has(f, 3, FuelFlag.Cliff));
        Assert.IsTrue(Has(f, 4, FuelFlag.WetGullyMinority));
        Assert.IsFalse(Has(f, 6, FuelFlag.WetGullyMinority));
        Assert.IsTrue(Has(f, 0, FuelFlag.WetSubmodel));
        Assert.IsTrue(Has(f, 0, FuelFlag.RibbonBark));
        Assert.IsTrue(Has(f, 5, FuelFlag.InferredVegetation));
        Assert.AreEqual((int)FuelType.DryForestShrubby, f.Type[5]);
        Assert.AreEqual((int)FuelType.DryForestShrubby, f.FuelClass![5]);
        Assert.IsFalse(Has(f, 0, FuelFlag.InferredVegetation));
        StringAssert.Contains(string.Join(" ", f.Sources), "inferred");
    }

    /// <summary>
    /// What:  time since fire and the fire counts from a history.
    /// Why:   short intervals are counted against the limit of the class.
    /// ELI18: The map remembers when and how often each cell burned.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_History_CountsFiresWithTheClassInterval()
    {
        // Arrange
        Scene s = Flat();
        HistoryRaster h = OneCell(s, (20, W), (12, W), (6.8, W));

        // Act
        FuelMapExt f = Map(s, 13, h), g = Map(s, 25, h);

        // Assert
        Close(f.TimeSinceFire[0], 6.8, 5);
        Assert.AreEqual(W, f.LastFireKind[0]);
        Assert.AreEqual(3, f.FireCount30![0]);
        Assert.AreEqual(1, f.FireCountTfi![0]);
        Assert.AreEqual(2, g.FireCountTfi![0]);
        Assert.IsFalse(Has(f, 0, FuelFlag.NoFireRecord));
        CollectionAssert.Contains(f.Sources, "test history");
    }

    /// <summary>
    /// What:  every number of fuelParamsAt on a flat cell, for 21 classes.
    /// Why:   one NaN stops the fire model.
    /// ELI18: No cell value is missing.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelParamsAt_FlatCell_HasFiniteValues()
    {
        // Arrange
        Scene s = Flat();
        HistoryRaster h = OneCell(s, (3, Pb));
        var numbers = typeof(CellFuelParams).GetProperties().Where(p => p.PropertyType == typeof(double)).ToArray();

        foreach (int cls in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 30, 31, 32, 34, 35, 39, 48 })
        {
            FuelMapExt f = Map(s, cls, h, Canopy(s.N, 15, 0.6f));

            // Act
            CellFuelParams burnt = Cell(f, 0), unburnt = Cell(f, 1);

            // Assert
            foreach (var p in numbers)
            {
                Assert.IsTrue(double.IsFinite((double)p.GetValue(burnt)!), $"class {cls} {p.Name}");
                if (p.Name != nameof(CellFuelParams.TimeSinceFire)) Assert.IsTrue(double.IsFinite((double)p.GetValue(unburnt)!), $"class {cls} {p.Name}");
            }
        }
    }

    /// <summary>
    /// What:  fuelParamsAt on a map with the required arrays only.
    /// Why:   another producer's map has no class, wind factor or flags.
    /// ELI18: A simple map takes the usual values of its fuel kind.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelParamsAt_MapWithoutOptionalFields_FallsBackToTheTypeRow()
    {
        // Arrange
        Scene s = Flat(4);
        FuelMapExt full = Map(s, (int)FuelType.WetForest);
        var bare = new FuelMap
        {
            Grid = full.Grid, Type = full.Type, SurfaceHazard = full.SurfaceHazard, NearSurfaceHazard = full.NearSurfaceHazard,
            NearSurfaceHeight = full.NearSurfaceHeight, ElevatedHazard = full.ElevatedHazard, ElevatedHeight = full.ElevatedHeight,
            BarkHazard = full.BarkHazard, SurfaceLoad = full.SurfaceLoad, NearSurfaceLoad = full.NearSurfaceLoad, ElevatedLoad = full.ElevatedLoad,
            BarkLoad = full.BarkLoad, CanopyHeight = full.CanopyHeight, CanopyCover = full.CanopyCover, Curing = full.Curing,
            TimeSinceFire = full.TimeSinceFire, LastFireKind = full.LastFireKind, Sources = [],
        };

        // Act
        CellFuelParams p = Cell(bare);

        // Assert
        Assert.AreEqual((int)FuelType.WetForest, p.FuelClass);
        Assert.AreEqual(4.5, p.Wrf);
        Assert.AreEqual(6.9, p.CanopyLoad);
        Assert.AreEqual(35, p.HOEff);
        Assert.AreEqual(MoistureFamily.WetForest, p.MoistureFamily);
        Assert.AreEqual(0, p.FaBlendW);
        Assert.AreEqual(60, p.TauF);
        Assert.AreEqual(0.8, p.CRef);
    }

    /// <summary>
    /// What:  the sentence that describes a cell.
    /// Why:   the user reads it in the cell information.
    /// ELI18: The text names the fuel, its age and its amount.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelSummary_Cells_ReadsAsSpecified()
    {
        // Arrange
        Scene s = Flat();
        FuelMapExt f = Map(s, 13, OneCell(s, (6.8, W)), parameters: p => p.PostFireWeightUnknownSeverity = 0);

        // Act
        string burnt = FuelMapExt.FuelSummary(f, 0), unburnt = FuelMapExt.FuelSummary(f, 1);
        string heath = FuelMapExt.FuelSummary(Map(s, 32), 0), grass = FuelMapExt.FuelSummary(Map(s, (int)FuelType.Grassland), 0);

        // Assert
        Assert.IsTrue(Regex.IsMatch(burnt, @"^Dry forest \(shrubby\) — Sydney Montane DSF · wildfire 6\.8 yr ago · litter 9\.9 t/ha \(69 % of max\) · shrubs 2\.0 m · bark stringy"), burnt);
        StringAssert.Contains(unburnt, "no recorded fire");
        Assert.IsTrue(Regex.IsMatch(heath, @"Heath — Sydney Montane Heaths · .*shrub fuel 11\.8 t/ha"), heath);
        Assert.IsTrue(Regex.IsMatch(grass, @"grass 5\.1 t/ha \(grazed\)"), grass);
    }

    /// <summary>
    /// What:  the time to build a map of 300 x 300 cells with history.
    /// Why:   the user waits for this at the start of a scenario.
    /// ELI18: A large fuel map is built quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_LargeGrid_TakesLessThan400Ms()
    {
        // Arrange
        Scene s = Flat(300);
        var perCell = new Dictionary<int, (double, int)[]>();
        for (int k = 0; k < s.N; k += 2) perCell[k] = [(30, W), (12, Pb), (6.8, W)];
        HistoryRaster h = HistoryOf(s.Grid, perCell);
        int[] mix = [13, 25, 31, 32, 41, Infer];
        byte[] cls = [.. Enumerable.Range(0, s.N).Select(k => (byte)mix[k % 6])];
        Build(s.Terrain, s.Derived, cls, h);

        // Act
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Build(s.Terrain, s.Derived, cls, h, Canopy(s.N, 15, 0.6f));
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

        // Assert
        Less(ms, 400);
    }
}
