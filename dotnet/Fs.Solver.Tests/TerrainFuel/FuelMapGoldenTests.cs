// Building, reading, copying and editing the fuel map against the TypeScript in Node 22 (map.json.gz): a synthetic
// terrain with every optional input, a map with required arrays only, brushes and a chain of edits.
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Golden;
using Node = System.Collections.Generic.OrderedDictionary<string, object?>;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class FuelMapGoldenTests
{
    static Node Root => Load("map");
    static GridSpec TheGrid => Grid(Root["grid"]);
    static double T0 => D(Root["t0"]);
    static ExactOptions Arrays => new() { Ignore = new HashSet<string>(StringComparer.Ordinal) { "grid", "buildContext" } };

    static HistoryRaster TheHistory()
    {
        ParsedFireHistory parsed = History.ParseFireHistoryWithMeta(JsonDocument.Parse(S(Root["historyText"])).RootElement);
        return History.RasteriseFireHistory(TheGrid, parsed.Records, T0, new RasteriseHistoryOptions { VerDate = parsed.VerDate });
    }

    static FuelMapExt Build(Node c)
    {
        Terrain terrain = Analysis.BuildTerrain(TheGrid, Floats(Root["elevation"]), "golden fuel");
        Node canopy = Map(Root["canopy"]);
        return (FuelMapExt)FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain,
            Derived = Analysis.TerrainDerived(terrain),
            ClassId = Bytes(Root["classId"]),
            T0 = D(c["t0"]),
            DroughtFactor = D(c["droughtFactor"]),
            Kbdi = D(c["kbdi"]),
            Month = I(c["month"]),
            History = B(c["history"]) ? TheHistory() : null,
            Canopy = B(c["canopy"]) ? new CanopyRaster { Height = Floats(canopy["height"]), Cover = Floats(canopy["cover"]), Valid = Bytes(canopy["valid"]) } : null,
            Severity = B(c["severity"]) ? Bytes(Root["severity"]) : null,
            MinorityWet = B(c["minorityWet"]) ? Bytes(Root["minorityWet"]) : null,
            Sources = c["sources"] is { } s ? [.. List(s).Select(S)] : null,
            Params = FuelGoldenTests.Changes(c["params"]),
        });
    }

    static IEnumerable<Node> Builds => Maps(Root["builds"]);

    /// <summary>
    /// What:  buildFuelMap with all inputs, with none and with changed parameters.
    /// Why:   the recorded site has no canopy severity, wet minority or changed parameter.
    /// ELI18: C# builds the fuel of every cell. All the arrays are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_AllInputs_GivesTheTypeScriptArrays()
    {
        foreach (Node c in Builds)
        {
            // Arrange
            var expected = c["map"];

            // Act
            FuelMapExt map = Build(c);

            // Assert
            Exact.Same(expected, map, S(c["name"]), Arrays);
        }
    }

    /// <summary>
    /// What:  fuelParamsAt, fuelParamsInto with other parameters and fuelSummary of the built maps.
    /// Why:   the fire reads the fuel through these; the text explains a cell to the user.
    /// ELI18: C# reads the fuel of a cell and describes it. It reads the same as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelParamsAndSummary_BuiltMaps_GivesTheTypeScriptValues()
    {
        foreach (Node c in Builds)
        {
            // Arrange
            FuelMapExt map = Build(c);
            int[] cells = [.. List(c["cells"]).Select(I)];

            // Act
            CellFuelParams[] at = [.. cells.Select(k => FuelMapExt.FuelParamsAt(map, k))];
            CellFuelParams[] overridden = [.. cells.Take(40).Select(k => FuelMapExt.FuelParamsInto(map, k, FuelMapExt.MakeCellFuelParams(), p =>
            {
                p.CuringMax = 77;
                p.LaiCoverRatioMax = 1.1;
            }))];
            string[] summaries = [.. Enumerable.Range(0, map.Type.Length).Where(k => k % 4 == 0).Select(k => FuelMapExt.FuelSummary(map, k))];

            // Assert
            for (int q = 0; q < at.Length; q++) Exact.Same(List(c["atCells"])[q], at[q], $"{c["name"]} cell {cells[q]}");
            for (int q = 0; q < overridden.Length; q++) Exact.Same(List(c["overridden"])[q], overridden[q], $"{c["name"]} cell {cells[q]} overridden");
            Exact.Same(c["summaries"], summaries, S(c["name"]));
        }
    }

    /// <summary>
    /// What:  cloneFuelMap of the built maps.
    /// Why:   an array that the copy forgets or shares changes the base map at the next edit.
    /// ELI18: A copy of the fuel map has the same values and its own arrays.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void CloneFuelMap_BuiltMaps_GivesAnIndependentCopy()
    {
        foreach (Node c in Builds)
        {
            // Arrange
            FuelMapExt map = Build(c);

            // Act
            FuelMapExt clone = FuelMapExt.CloneFuelMap(map);

            // Assert
            Exact.Same(c["clone"], clone, S(c["name"]), Arrays);
            Assert.AreNotSame(map.Type, clone.Type);
            Assert.AreNotSame(map.SurfaceLoad, clone.SurfaceLoad);
            Assert.AreNotSame(map.Flags, clone.Flags);
        }
    }

    static FuelMapExt Mock()
    {
        Node m = Map(Root["mock"]);
        Node a = Map(m["arrays"]);
        float[] F(string name) => Floats(a[name]);
        return new FuelMapExt
        {
            Grid = new GridSpec { Nx = 10, Ny = 6, CellSize = 30, X0 = -135, Y0 = -75, Origin = TheGrid.Origin },
            Type = Bytes(m["type"]), LastFireKind = Bytes(m["lastFireKind"]), Sources = [],
            SurfaceHazard = F("surfaceHazard"), NearSurfaceHazard = F("nearSurfaceHazard"), NearSurfaceHeight = F("nearSurfaceHeight"),
            ElevatedHazard = F("elevatedHazard"), ElevatedHeight = F("elevatedHeight"), BarkHazard = F("barkHazard"),
            SurfaceLoad = F("surfaceLoad"), NearSurfaceLoad = F("nearSurfaceLoad"), ElevatedLoad = F("elevatedLoad"), BarkLoad = F("barkLoad"),
            CanopyHeight = F("canopyHeight"), CanopyCover = F("canopyCover"), Curing = F("curing"), TimeSinceFire = F("timeSinceFire"),
        };
    }

    /// <summary>
    /// What:  fuelParamsAt and fuelSummary of a map with the required arrays only, with NaN holes.
    /// Why:   another producer's map must fall back to the class values, not spread NaN.
    /// ELI18: C# reads a simple map with missing values. It fills them like TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelParamsAt_MapWithRequiredArraysOnly_GivesTheTypeScriptFallbacks()
    {
        // Arrange
        FuelMapExt map = Mock();
        Node m = Map(Root["mock"]);

        // Act
        CellFuelParams[] cells = [.. Enumerable.Range(0, map.Type.Length).Select(k => FuelMapExt.FuelParamsAt(map, k))];
        string[] summaries = [.. Enumerable.Range(0, map.Type.Length).Select(k => FuelMapExt.FuelSummary(map, k))];

        // Assert
        for (int k = 0; k < cells.Length; k++) Exact.Same(List(m["params"])[k], cells[k], $"cell {k}");
        Exact.Same(m["summaries"], summaries, "summaries");
    }

    /// <summary>
    /// What:  curing, canopy height, the aspect blend weight, the grass state and the moisture offset at 200 points.
    /// Why:   these small rules set values of every cell and are not recorded one by one.
    /// ELI18: C# applies the small fuel rules. Each answer is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void CellRules_RandomInputs_GivesTheTypeScriptValues()
    {
        foreach (Node c in Maps(Root["small"]))
        {
            // Arrange
            ResolvedFuelClass cls = Catalogue.ResolveClass(I(c["classId"]));
            FuelParams p = FuelParams.ResolveFuelParams();
            double df = D(c["df"]), h = D(c["h"]);
            bool flag = B(c["flag"]);
            string what = $"class {cls.ClassId} month {c["month"]} flag {flag} df {df} h {h}";

            // Act
            double curing = FuelMapExt.CuringFor(cls, I(c["month"]), flag, df, p);
            double height = FuelMapExt.CanopyHeightEffFor(cls, flag, h, df > 5, p);
            double blend = FuelMapExt.FaBlendWeight(D(c["tpi"]), D(c["aspect"]));
            GrassState grass = FuelMapExt.GrassStateFromLoad(D(c["lg"]));
            double offset = FuelMapExt.ClassMoistureOffset(cls, h * 5);

            // Assert
            Exact.Same(c["curing"], curing, what);
            Exact.Same(c["height"], height, what);
            Exact.Same(c["blend"], blend, what);
            Exact.Same(c["grass"], grass, what);
            Exact.Same(c["offset"], offset, what);
        }
    }

    /// <summary>
    /// What:  cellsInBrush and brushContains for circles and polygons, also empty, huge and outside the grid.
    /// Why:   an edit changes exactly the cells that the brush names.
    /// ELI18: C# finds the cells under the brush. It finds the same cells as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Brush_CirclesAndPolygons_GivesTheTypeScriptCells()
    {
        foreach (Node c in Maps(Root["brushes"]))
        {
            // Arrange
            BrushShape shape = Bind<BrushShape>(c["shape"]);

            // Act
            int[] cells = Edits.CellsInBrush(TheGrid, shape);

            // Assert
            Exact.Same(c["cells"], cells, "cells");
            foreach (var t in List(c["contains"]).Select(List))
                Assert.AreEqual(B(t[2]), Edits.BrushContains(shape, D(t[0]), D(t[1])), $"({t[0]}, {t[1]})");
        }
    }

    static FuelEdit Edit(object? node)
    {
        Node e = Map(node);
        double? Value(string key) => e.GetValueOrDefault(key) is { } v ? D(v) : null;
        return new FuelEdit
        {
            Id = S(e["id"]),
            Shape = Bind<BrushShape>(e["shape"]),
            SurfaceHazardDelta = Value("surfaceHazardDelta"),
            NearSurfaceHazardDelta = Value("nearSurfaceHazardDelta"),
            ElevatedHazardDelta = Value("elevatedHazardDelta"),
            BarkHazardDelta = Value("barkHazardDelta"),
            ElevatedHeight = Value("elevatedHeight"),
            SetType = Value("setType") is { } type ? (FuelType)(int)type : null,
            SetTimeSinceFire = Value("setTimeSinceFire"),
            MoistureDelta = Value("moistureDelta"),
        };
    }

    /// <summary>
    /// What:  a chain of 14 edits on the built map: hazards, type, time since fire, moisture.
    /// Why:   each edit starts from the result of the last one; one wrong cell grows.
    /// ELI18: C# changes the fuel where the user paints. The map after each change is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_ChainOfEdits_GivesTheTypeScriptMaps()
    {
        // Arrange
        FuelMapExt baseMap = Build(Builds.First());
        FuelMapExt working = FuelMapExt.CloneFuelMap(baseMap);
        FuelHistoryCompact history = TheHistory().Compact;

        foreach (Node c in Maps(Root["edits"]))
        {
            FuelEdit edit = Edit(c["edit"]);

            // Act
            int changed = Edits.ApplyFuelEdit(working, edit, baseMap, history, T0);

            // Assert
            Assert.AreEqual(I(c["changed"]), changed, edit.Id);
            Exact.Same(c["map"], working, edit.Id, Arrays);
        }
    }

    /// <summary>
    /// What:  an edit on a map that has no hazard value and no optional array.
    /// Why:   the delta must start from the class value of the cell.
    /// ELI18: C# can edit a simple map. The result is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ApplyFuelEdit_MapWithoutCellValues_GivesTheTypeScriptMap()
    {
        // Arrange
        Node bare = Map(Root["bare"]);
        FuelMapExt map = FuelMapExt.CloneFuelMap(Mock());
        foreach (float[] a in new[] { map.SurfaceHazard, map.NearSurfaceHazard, map.ElevatedHazard, map.BarkHazard }) Array.Fill(a, BitConverter.Int32BitsToSingle(0x7FC00000));
        FuelMapExt baseMap = FuelMapExt.CloneFuelMap(map);

        // Act
        int changed = Edits.ApplyFuelEdit(map, Edit(bare["edit"]), baseMap, History.EmptyHistory(map.Grid).Compact, T0);

        // Assert
        Assert.AreEqual(I(bare["changed"]), changed);
        Exact.Same(bare["map"], map, "map after the edit", Arrays);
    }
}
