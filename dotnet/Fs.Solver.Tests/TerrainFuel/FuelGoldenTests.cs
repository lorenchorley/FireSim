// The fuel catalogue, the hazard tables, the fuel build-up and the inferred vegetation against the TypeScript in
// Node 22 (fuel.json.gz).
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Golden;
using Node = System.Collections.Generic.OrderedDictionary<string, object?>;

[TestClass]
public sealed class FuelGoldenTests
{
    static Node Section(string name) => Map(Load("fuel")[name]);

    /// <summary>
    /// What:  the 13 fuel types and the class rows of the catalogue.
    /// Why:   the catalogue is written by hand in C#; one wrong load changes the fire of that fuel.
    /// ELI18: The list of fuel kinds has the same values as the TypeScript list.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Catalogue_AllRows_EqualsTheTypeScriptCatalogue()
    {
        // Arrange
        Node catalogue = Section("catalogue");
        var types = List(catalogue["types"]);
        var classes = List(catalogue["classes"]);

        // Act
        int typeCount = Catalogue.FuelTypes.Count;
        int classCount = Catalogue.FuelClasses.Count;

        // Assert
        Assert.AreEqual(types.Count, typeCount);
        Assert.AreEqual(classes.Count, classCount);
        for (int i = 0; i < typeCount; i++) Exact.Same(types[i], Catalogue.FuelTypes[i], $"type {i}");
        for (int i = 0; i < classCount; i++) Exact.Same(classes[i], Catalogue.FuelClasses[i], $"class {i}");
    }

    /// <summary>
    /// What:  resolveClass for class ids below, inside and above the catalogue.
    /// Why:   the merge of a class over its type gives every load of a cell.
    /// ELI18: C# builds the full row of each fuel class. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ResolveClass_EveryId_GivesTheTypeScriptRow()
    {
        // Arrange
        var expected = List(Section("catalogue")["resolved"]);

        for (int i = 0; i < expected.Count; i++)
        {
            // Act
            ResolvedFuelClass row = Catalogue.ResolveClass(i - 4);

            // Assert
            Exact.Same(expected[i], row, $"class id {i - 4}");
        }
    }

    /// <summary>
    /// What:  the legend colour and the minimum fire interval of each class.
    /// Why:   the legend and the fire count use them.
    /// ELI18: Each fuel has the same colour and the same safe fire gap as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelColourAndTfi_EveryClass_GivesTheTypeScriptValues()
    {
        // Arrange
        Node catalogue = Section("catalogue");
        var colours = List(catalogue["colours"]);
        var tfi = List(catalogue["tfi"]);

        // Act
        var actualColours = Enumerable.Range(-1, colours.Count).Select(i => Catalogue.FuelColour((FuelType)i)).ToArray();
        var actualTfi = Enumerable.Range(0, tfi.Count).Select(i => new[]
        {
            Catalogue.TfiMinYears(Catalogue.ResolveClass(i), TfiThreshold.MinSfaz, 12),
            Catalogue.TfiMinYears(Catalogue.ResolveClass(i), TfiThreshold.MinLmz, 7.5),
        }).ToArray();

        // Assert
        Exact.Same(colours, actualColours, "colours");
        for (int i = 0; i < tfi.Count; i++) Exact.Same(tfi[i], actualTfi[i].ToList<double>(), $"class {i}");
    }

    static readonly Dictionary<string, HazardLayer> Layers = new()
    {
        ["surface"] = HazardLayer.Surface, ["nearSurface"] = HazardLayer.NearSurface, ["elevated"] = HazardLayer.Elevated, ["bark"] = HazardLayer.Bark,
    };
    static readonly string[] Ratings = ["Low", "Moderate", "High", "Very High", "Extreme"];

    /// <summary>
    /// What:  the hazard score of each rating and the load, score and rating conversions at 300 points.
    /// Why:   these tables turn a field rating into tonnes per hectare.
    /// ELI18: C# converts hazard scores and fuel weights. The results are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void HazardConversions_RandomPoints_GivesTheTypeScriptValues()
    {
        // Arrange
        Node hazard = Map(Load("fuel")["hazard"]);

        foreach (Node r in Maps(hazard["ratings"]))
        {
            // Act
            double score = Hazard.FhsFromRating(Layers[S(r["layer"])], (OfhagRating)Array.IndexOf(Ratings, S(r["rating"])));

            // Assert
            Exact.Same(r["fhs"], score, $"{r["layer"]} {r["rating"]}");
        }
        foreach (Node p in Maps(hazard["points"]))
        {
            HazardLayer layer = Layers[S(p["layer"])];
            double fhs = D(p["fhs"]), load = D(p["load"]);
            string what = $"{p["layer"]} fhs={fhs} load={load}";

            // Act
            double fromFhs = Hazard.LoadFromFhs(layer, fhs);
            double fromLoad = Hazard.FhsFromLoad(layer, load);
            double bark = Hazard.BarkHazardFromLoad(load);
            double litter = Hazard.LoadFromLitterDepthMm(fhs);
            OfhagRating? rating = Hazard.RatingFromFhs(layer, fhs);

            // Assert
            Exact.Same(p["loadFromFhs"], fromFhs, what);
            Exact.Same(p["fhsFromLoad"], fromLoad, what);
            Exact.Same(p["bark"], bark, what);
            Exact.Same(p["litter"], litter, what);
            Assert.AreEqual((string?)p["rating"], rating is { } x ? Ratings[(int)x] : null, what);
        }
    }

    /// <summary>The <c>Partial&lt;FuelParams&gt;</c> of a golden as changes of the defaults.</summary>
    internal static Action<FuelParams>? Changes(object? node) => node is not Node n ? null : p =>
    {
        foreach (var (key, value) in n)
        {
            double v = D(value);
            switch (key)
            {
                case "patchiness": p.Patchiness = v; break;
                case "editBurnPatchiness": p.EditBurnPatchiness = v; break;
                case "postFireTsfMin": p.PostFireTsfMin = v; break;
                case "postFireTsfMax": p.PostFireTsfMax = v; break;
                case "postFireWeightUnknownSeverity": p.PostFireWeightUnknownSeverity = v; break;
                case "wrfMin": p.WrfMin = v; break;
                case "curingHighElevM": p.CuringHighElevM = v; break;
                case "curingMax": p.CuringMax = v; break;
                case "heavyFuelFhsS": p.HeavyFuelFhsS = v; break;
                case "laiCoverRatioMax": p.LaiCoverRatioMax = v; break;
                default: throw new InvalidOperationException($"unknown parameter {key}");
            }
        }
    };

    /// <summary>
    /// What:  accumulate for 400 classes and fire histories, with severity and changed parameters.
    /// Why:   the recorded site has one history; repeated and recent fires use other branches.
    /// ELI18: C# grows the fuel back after fires. The weights are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_RandomHistories_GivesTheTypeScriptState()
    {
        // Arrange
        var paramSets = List(Load("fuel")["paramSets"]);

        foreach (Node c in Maps(Load("fuel")["accumulation"]))
        {
            double[] tb = Doubles(c["tb"]);
            CellHistory h = Accumulation.MakeCellHistory(Math.Max(1, tb.Length));
            h.N = tb.Length;
            tb.CopyTo(h.Tb, 0);
            Bytes(c["kind"]).CopyTo(h.Kind, 0);
            FuelParams p = FuelParams.ResolveFuelParams(Changes(paramSets[I(c["paramSet"])]));
            ResolvedFuelClass cls = Catalogue.ResolveClass(I(c["classId"]));
            double[] olson = Doubles(c["olsonIn"]);
            string what = $"class {c["classId"]}, {tb.Length} fires, severity {c["severity"]}";

            // Act
            FuelState state = Accumulation.Accumulate(cls, h, D(c["t0"]), p, D(c["severity"]), Accumulation.MakeFuelState());
            bool eligible = Accumulation.PostFireEligible(cls);
            double weight = Accumulation.PostFireWeight(D(c["severity"]), p);
            double grown = Accumulation.Olson(olson[0], olson[1], olson[2], olson[3]);

            // Assert
            Exact.Same(c["state"], state, what);
            Assert.AreEqual(B(c["eligible"]), eligible, what);
            Exact.Same(c["weight"], weight, what);
            Exact.Same(c["olson"], grown, what);
        }
    }

    /// <summary>
    /// What:  inferCell on 600 cells around its limits.
    /// Why:   a limit that moves changes the vegetation of unmapped cells.
    /// ELI18: C# guesses the plants of a cell from the land. It guesses the same as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void InferCell_RandomCells_GivesTheTypeScriptFuelType()
    {
        foreach (var row in List(Load("fuel")["infer"]).Select(List))
        {
            // Arrange
            double z = D(row[0]), slope = D(row[1]), aspect = D(row[2]), cliff = D(row[4]), h = D(row[5]), c = D(row[6]);
            int landform = I(row[3]);

            // Act
            FuelType type = Infer.InferCell(z, slope, aspect, landform, cliff, h, c, FuelParams.ResolveFuelParams());

            // Assert
            Assert.AreEqual(I(row[7]), (int)type, $"z={z} slope={slope} aspect={aspect} landform={landform} cliff={cliff} h={h} c={c}");
        }
    }
}
