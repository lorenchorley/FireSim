// Every recorded call and raw frame of areas A2 (terrain, solar) and A3 (terrain features, fuel map), compared bit for bit.
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Fuel;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class ReplayTests
{
    static ProbeSet Open(string scenario)
    {
        var set = ProbeSet.Open(scenario);
        if (!set.Full) Assert.Inconclusive("No recordings: set FIX.");
        return set;
    }

    /// <summary>The raw frames of a probe; the test is inconclusive when there is none.</summary>
    static List<RawFrame> Frames(ProbeSet set, string probe)
    {
        var frames = set.RawFrames(probe).ToList();
        Assert.IsNotEmpty(frames, $"no raw frame of {probe}");
        return frames;
    }

    static double Num(object? v) => (double)v!;

    /// <summary>The value among <c>pool</c> that a descriptor describes.</summary>
    static T Described<T>(object? descriptor, IReadOnlyList<T> pool, string what) where T : class
    {
        foreach (T candidate in pool)
            if (Exact.Diff(descriptor, candidate) == null) return candidate;
        Assert.Fail($"{what}: no raw frame holds the argument of this record ({Exact.Diff(descriptor, pool[0])})");
        return null!;
    }

    static List<Terrain> Terrains(ProbeSet set) =>
        [.. new[] { "A2/insolation", "A2/castShadows", "A2/skyViewFactor", "A3/computeTerrainFeatures" }
            .SelectMany(p => set.RawFrames(p)).Select(f => Codec.Bind<Terrain>(f.Args[0]))];

    static T? Option<T>(IReadOnlyList<object?> args, int k) where T : class =>
        args.Count > k && args[k] is OrderedDictionary<string, object?> o && !o.ContainsKey("$undef") ? Codec.Bind<T>(o) : null;

    /// <summary>
    /// What:  buildTerrain on the recorded grid and elevation.
    /// Why:   every later field (slope, landform, fire spread) starts from these arrays.
    /// ELI18: C# builds the terrain from the same heights as TypeScript. All the arrays are the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void BuildTerrain_RecordedFrames_GivesTheTypeScriptTerrain(string scenario)
    {
        // Arrange
        var frames = Frames(Open(scenario), "A2/buildTerrain");

        foreach (RawFrame f in frames)
        {
            // Act
            Terrain terrain = Analysis.BuildTerrain(Codec.Bind<GridSpec>(f.Args[0]), (float[])f.Args[1]!, (string)f.Args[2]!, Option<BuildTerrainOptions>(f.Args, 3));

            // Assert
            Exact.Same(f.Result, terrain, f.ToString());
        }
    }

    /// <summary>
    /// What:  terrainDerived on the recorded terrain.
    /// Why:   the fire and the terrain features read the curvature, position and relief fields.
    /// ELI18: C# computes the extra terrain fields. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void TerrainDerived_RecordedFrames_GivesTheTypeScriptFields(string scenario)
    {
        // Arrange
        var frames = Frames(Open(scenario), "A2/terrainDerived");

        foreach (RawFrame f in frames)
        {
            // Act
            TerrainDerived derived = Analysis.TerrainDerived(Codec.Bind<Terrain>(f.Args[0]));

            // Assert
            Exact.Same(f.Result, derived, f.ToString());
        }
    }

    /// <summary>
    /// What:  sanitiseElevation on the recorded elevations.
    /// Why:   a hole in the elevation data would otherwise spread NaN to every terrain field.
    /// ELI18: C# repairs the heights the same way as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void SanitiseElevation_RecordedFrames_GivesTheTypeScriptHeights(string scenario)
    {
        // Arrange
        var frames = Frames(Open(scenario), "A2/sanitiseElevation");

        foreach (RawFrame f in frames)
        {
            // Act
            float[] z = Analysis.SanitiseElevation(Codec.Bind<GridSpec>(f.Args[0]), (float[])f.Args[1]!);

            // Assert
            Exact.Same(f.Result, z, f.ToString());
        }
    }

    /// <summary>
    /// What:  classifyLandforms on the recorded fields.
    /// Why:   the landform drives fuel inference, ridge exposure and the eruptive fire rules.
    /// ELI18: C# gives each cell a shape name (ridge, gully and more). The names are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void ClassifyLandforms_RecordedFrames_FillsTheTypeScriptLandforms(string scenario)
    {
        // Arrange
        var frames = Frames(Open(scenario), "A2/classifyLandforms");

        foreach (RawFrame f in frames)
        {
            var a = f.Args;
            float[] F(int k) => (float[])a[k]!;
            var landform = (byte[])a[13]!;

            // Act
            Analysis.ClassifyLandforms((int)Num(a[0]), Codec.Bind<LandformThresholds>(a[1]), F(2), F(3), F(4), F(5), F(6), F(7), F(8), F(9), F(10), F(11), F(12), landform);

            // Assert
            Exact.Same(f.ArgsAfter[13], landform, f.ToString());
        }
    }

    /// <summary>
    /// What:  every recorded sun position.
    /// Why:   the sun sets the shadows, the fuel moisture and the night rules.
    /// ELI18: C# finds the sun in the sky for a time and a place. The angles are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void SolarPosition_RecordedCalls_GivesTheTypeScriptPositions(string scenario)
    {
        // Arrange
        var set = ProbeSet.Open(scenario);
        var records = set.Calls("A2/solarPosition");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            // Act
            SolarPosition sun = Solar.SolarPosition(Num(r.Args[0]), Num(r.Args[1]), Num(r.Args[2]));

            // Assert
            Exact.Same(r.Result, sun, r.ToString());
        }
    }

    /// <summary>
    /// What:  every recorded sunrise, noon and sunset.
    /// Why:   the daily energy and the stable night layer use these times.
    /// ELI18: C# finds when the sun rises and sets. The times are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void SunTimes_RecordedCalls_GivesTheTypeScriptTimes(string scenario)
    {
        // Arrange
        var set = ProbeSet.Open(scenario);
        var records = set.Calls("A2/sunTimes");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            // Act
            SunTimes times = Solar.SunTimes(Num(r.Args[0]), Num(r.Args[1]), Num(r.Args[2]));

            // Assert
            Exact.Same(r.Result, times, r.ToString());
        }
    }

    /// <summary>
    /// What:  every recorded call of insolation, the raw frames and the hashed records.
    /// Why:   the sunlight on each slope sets the fuel temperature and moisture.
    /// ELI18: C# computes the sunlight on each cell. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void Insolation_RecordedCalls_GivesTheTypeScriptIrradiance(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var terrains = Terrains(set);
        var records = set.Calls("A2/insolation");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            Terrain terrain = Described(r.Args[0], terrains, r.ToString());

            // Act
            InsolationResult result = Solar.Insolation(terrain, Num(r.Args[1]), Option<InsolationOptions>(r.Args, 2));

            // Assert
            Exact.Same(r.RawPath != null ? set.Raw(r).Result : r.Result, result, r.ToString());
        }
    }

    /// <summary>
    /// What:  every recorded call of castShadows.
    /// Why:   a shadow in the wrong place changes which fuel is warm and dry.
    /// ELI18: C# finds the cells in the shadow of a hill. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void CastShadows_RecordedCalls_GivesTheTypeScriptShadows(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var terrains = Terrains(set);
        var records = set.Calls("A2/castShadows");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            Terrain terrain = Described(r.Args[0], terrains, r.ToString());

            // Act
            float[] shadow = Solar.CastShadows(terrain, Num(r.Args[1]), Num(r.Args[2]));

            // Assert
            Exact.Same(r.RawPath != null ? set.Raw(r).Result : r.Result, shadow, r.ToString());
        }
    }

    /// <summary>
    /// What:  every recorded call of skyViewFactor.
    /// Why:   the diffuse sunlight in a gully depends on how much sky it sees.
    /// ELI18: C# measures how much sky each cell sees. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void SkyViewFactor_RecordedCalls_GivesTheTypeScriptFactors(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var terrains = Terrains(set);
        var records = set.Calls("A2/skyViewFactor");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            Terrain terrain = Described(r.Args[0], terrains, r.ToString());

            // Act
            float[] svf = r.Args.Count > 1 && r.Args[1] is double n ? Solar.SkyViewFactor(terrain, (int)n) : Solar.SkyViewFactor(terrain);

            // Assert
            Exact.Same(r.RawPath != null ? set.Raw(r).Result : r.Result, svf, r.ToString());
        }
    }

    /// <summary>The fields of the TypeScript class that are private state, not features.</summary>
    static readonly ExactOptions FeatureState = new() { Ignore = new(["z", "hav", "sector", "cD", "cZ", "cRel", "cK", "complete"]) };

    static TerrainFeaturesExt Features(RawFrame f) =>
        TerrainFeaturesExt.ComputeTerrainFeatures(Codec.Bind<Terrain>(f.Args[0]), Codec.Bind<TerrainDerived>(f.Args[1]),
            f.Args.Count > 2 && f.Args[2] != null ? Codec.Bind<TerrainHiRes>(f.Args[2]) : null);

    /// <summary>
    /// What:  computeTerrainFeatures on the recorded terrain.
    /// Why:   gullies, saddles, ridges and cliffs drive the extreme fire behaviour rules.
    /// ELI18: C# finds the gullies and ridges of the terrain. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void ComputeTerrainFeatures_RecordedFrames_GivesTheTypeScriptFeatures(string scenario)
    {
        // Arrange
        var frames = Frames(Open(scenario), "A3/computeTerrainFeatures");

        foreach (RawFrame f in frames)
        {
            // Act
            TerrainFeaturesData data = Features(f).Data();

            // Assert
            Exact.Same(f.Result, data, f.ToString(), FeatureState);
        }
    }

    /// <summary>
    /// What:  every recorded crest search, in the order of the recording.
    /// Why:   an ember or a fire head at a crest behaves in another way; a wrong crest moves it.
    /// ELI18: C# looks upwind of a cell for the top of a hill. It finds the same top as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void CrestInto_RecordedCalls_GivesTheTypeScriptCrests(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        TerrainFeaturesExt features = Features(Frames(set, "A3/computeTerrainFeatures")[0]);
        var records = set.Calls("A3/TerrainFeaturesImpl.crestInto");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            // The TypeScript reuses one out object: it keeps the values of an earlier call when there is no crest.
            var crest = Codec.Bind<CrestInfo>(r.Args[2]);

            // Act
            bool found = features.CrestInto((int)Num(r.Args[0]), Num(r.Args[1]), crest);

            // Assert
            Exact.Same(r.Result, found, r.ToString());
            Exact.Same(r.ArgAfter(2), crest, r.ToString());
        }
    }

    static List<FuelMap> FuelMaps(ProbeSet set) => [.. set.RawFrames("A3/fuelParamsInto").Select(f => Codec.Bind<FuelMap>(f.Args[0]))];

    /// <summary>
    /// What:  every recorded call of fuelParamsInto, the raw frames and the hashed records.
    /// Why:   these numbers are the fuel that the fire burns in each cell.
    /// ELI18: C# reads the fuel of one cell. All the values are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void FuelParamsInto_RecordedCalls_GivesTheTypeScriptParameters(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var maps = FuelMaps(set);
        var records = set.Calls("A3/fuelParamsInto");
        Assert.IsNotEmpty(records);
        FuelMap? last = null;

        foreach (CallRecord r in records)
        {
            FuelMap map = last != null && Exact.Diff(r.Args[0], last) == null ? last : Described(r.Args[0], maps, r.ToString());
            last = map;

            // Act
            CellFuelParams result = FuelMapExt.FuelParamsInto(map, (int)Num(r.Args[1]), FuelMapExt.MakeCellFuelParams());

            // Assert
            Exact.Same(r.RawPath != null ? set.Raw(r).Result : r.Result, result, r.ToString());
        }
    }

    /// <summary>
    /// What:  the recorded calls of ensureFuelArrays.
    /// Why:   a map without its optional arrays must get the same defaults before a cell is written.
    /// ELI18: C# adds the missing lists to a fuel map. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void EnsureFuelArrays_RecordedCalls_GivesTheTypeScriptArrays(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var maps = FuelMaps(set);
        var records = set.Calls("A3/ensureFuelArrays");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            var map = (FuelMapExt)FuelMapExt.CloneFuelMap(Described(r.Args[0], maps, r.ToString()));

            // Act
            FuelMapExt.EnsureFuelArrays(map);

            // Assert
            Exact.Same(r.ArgAfter(0), map, r.ToString());
        }
    }

    /// <summary>
    /// What:  the recorded calls of cloneFuelMap.
    /// Why:   the worker keeps a base copy for the undo of an edit; a lost field would change the fire after it.
    /// ELI18: C# copies a fuel map. The copy has all the same values.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void CloneFuelMap_RecordedCalls_GivesTheTypeScriptCopy(string scenario)
    {
        // Arrange
        var set = Open(scenario);
        var maps = FuelMaps(set);
        var records = set.Calls("A3/cloneFuelMap");
        Assert.IsNotEmpty(records);

        foreach (CallRecord r in records)
        {
            FuelMap map = Described(r.Args[0], maps, r.ToString());

            // Act
            FuelMap copy = FuelMapExt.CloneFuelMap(map);

            // Assert
            Exact.Same(r.Result, copy, r.ToString());
        }
    }
}
