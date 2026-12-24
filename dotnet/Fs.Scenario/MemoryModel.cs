// src/scenario/memoryModel.ts: how much memory a run holds, from the real grid sizes of the scenario.
using Fs.Solver.Atmosphere;
using Fs.Solver.Sim;

namespace Fs.Scenario;

/// <summary>Bytes per fire cell, per atmosphere column, per ember of the budget, and fixed.</summary>
public readonly record struct PartCoeffs(double PerCell, double PerColumn, double PerEmber, double Fixed);

public enum MemoryPart { Fire, Explain, Moisture, Fuel, Rasters, Atmosphere, Embers, Checkpoint }

public enum RenderQuality
{
    [Wire("low")] Low,
    [Wire("medium")] Medium,
    [Wire("high")] High,
}

public sealed class MemoryImagery
{
    public required double Width { get; set; }
    public required double Height { get; set; }
}

public sealed class MemoryMeasured
{
    public double? CheckpointBytes { get; set; }
    public double? SnapshotStoreBytes { get; set; }
}

public sealed class MemoryModelInput
{
    /// <summary>Auto is modelled as Standard.</summary>
    public required TierRequest Tier { get; set; }
    public required double FireNx { get; set; }
    public required double FireNy { get; set; }
    public required double ExtentM { get; set; }
    /// <summary>Fire grid cell size (m); default ExtentM / FireNx.</summary>
    public double? FireCellM { get; set; }
    /// <summary>Ember budget; default the tier default.</summary>
    public double? MaxEmbers { get; set; }
    /// <summary>Simulated duration (s).</summary>
    public required double DurationS { get; set; }
    /// <summary>Display step (s); default 60.</summary>
    public double? SnapshotIntervalS { get; set; }
    /// <summary>Measured typed-array bytes of the scenario; modelled from the grids when absent.</summary>
    public double? ScenarioBytes { get; set; }
    /// <summary>Measured bytes of the copy the worker receives; default ScenarioBytes.</summary>
    public double? WorkerScenarioBytes { get; set; }
    /// <summary>Measured typed-array bytes of the fuel map.</summary>
    public double? FuelMapBytes { get; set; }
    public double? HiResNx { get; set; }
    public double? HiResNy { get; set; }
    public MemoryImagery? Imagery { get; set; }
    public RenderQuality? RenderQuality { get; set; }
    public double? SnapshotBudgetBytes { get; set; }
    public MemoryMeasured? Measured { get; set; }
}

public sealed class WorkingMemoryOptions
{
    public TierRequest? Tier { get; set; }
    public RenderQuality? RenderQuality { get; set; }
    public double? SnapshotBudgetBytes { get; set; }
    public MemoryMeasured? Measured { get; set; }
    public MemoryImagery? Imagery { get; set; }
}

public sealed record AtmosphereGridSize(double CellM, double Nx, double Ny, int Nz, double Columns);

/// <summary>Chromium's performance.memory, when a web view gives it to the application.</summary>
public sealed class PerfMemory
{
    public double? UsedJSHeapSize { get; set; }
    public double? TotalJSHeapSize { get; set; }
    public double? JsHeapSizeLimit { get; set; }
}

public static class MemoryModel
{
    static PartCoeffs C(double perCell, double perColumn = 0, double fix = 0, double perEmber = 0) => new(perCell, perColumn, perEmber, fix);

    static Dictionary<MemoryPart, PartCoeffs> Parts(PartCoeffs atmosphere, PartCoeffs embers, PartCoeffs checkpoint) => new()
    {
        [MemoryPart.Fire] = C(548.4, 0, 57_000),
        [MemoryPart.Explain] = C(105.4, 60),
        [MemoryPart.Moisture] = C(121, 0, 8016),
        [MemoryPart.Fuel] = C(158),
        [MemoryPart.Rasters] = C(35.1, 0, 33),
        [MemoryPart.Atmosphere] = atmosphere,
        [MemoryPart.Embers] = embers,
        [MemoryPart.Checkpoint] = checkpoint,
    };

    /// <summary>Engine bytes per part and tier, measured from the engine's allocations (see the TypeScript header).</summary>
    public static readonly IReadOnlyDictionary<QualityTier, IReadOnlyDictionary<MemoryPart, PartCoeffs>> EngineBytes =
        new Dictionary<QualityTier, IReadOnlyDictionary<MemoryPart, PartCoeffs>>
        {
            [QualityTier.Fast] = Parts(C(218.3, 4515.6, 16_200), C(37, 20.7, 37_600, 107), C(105.1, 328, 3300)),
            [QualityTier.Standard] = Parts(C(260.5, 11_928.3, 31_700), C(37, 20.7, 37_600, 107), C(95.1, 918.6, 5800)),
            [QualityTier.High] = Parts(C(259.7, 14_230.5, 70_100), C(37, 20.6, 37_800, 107), C(95.1, 1094.6, 6800)),
        };

    /// <summary>Extra bytes of a ring checkpoint over the t0 one.</summary>
    public const double RingCheckpointGrowthBytes = 400_000;
    public const double SnapshotFireBytesPerCell = 23;
    public const double KeyframeBytesPerCell = 20;

    /// <summary>Keyframe air view per column.</summary>
    public static class KeyframeColumnBytes
    {
        public const double Surface = 12;
        public const double PerLevel = 20;
        public const double PerLevelWindOnly = 12;
        public const double PackedPerLevel = 3 * AirPack.WindPackBytesPerValue;
    }

    /// <summary>Bytes of a snapshot's keyframe part.</summary>
    public static double KeyframeBytesModel(QualityTier tier, double cells, double columns, double nz, double fireWindBytes = 0)
    {
        double perLevel = tier == QualityTier.Fast ? KeyframeColumnBytes.PerLevelWindOnly : KeyframeColumnBytes.PerLevel;
        return 256 + KeyframeBytesPerCell * cells + columns * (KeyframeColumnBytes.Surface + nz * perLevel) + 4 * nz + fireWindBytes;
    }

    /// <summary>Bytes of the wind volume kept beside a fast-tier keyframe (0 for the 3-D tiers).</summary>
    public static double WindVolumeBytesModel(QualityTier tier, double columns, double nz) =>
        tier == QualityTier.Fast ? columns * nz * KeyframeColumnBytes.PackedPerLevel + AirPack.WindPackFixedBytes : 0;

    /// <summary>Bytes of a keyframe as the store keeps it.</summary>
    public static double KeptKeyframeBytesModel(QualityTier tier, double cells, double columns, double nz, double fireWindBytes = 0)
    {
        double volume = tier == QualityTier.Fast ? columns * nz * KeyframeColumnBytes.PerLevelWindOnly : 0;
        return KeyframeBytesModel(tier, cells, columns, nz, fireWindBytes) - volume;
    }

    public static double SliceRecorderBudgetBytes(double historyBytes) => SliceRecording.SliceRecorderBudgetBytes(historyBytes);

    /// <summary>Bytes of one recorded sample of a line.</summary>
    public static double SliceSampleBytesModel(int columns, int rows, QualityTier tier) =>
        SliceRecording.SliceSampleBytes(columns * rows, tier == QualityTier.Fast ? RecordedKind.Diagnosed : RecordedKind.Prognostic);

    public const double FrameBytes = 1024;
    public const double EmberFrameBytes = 8_000;

    public static double RenderMeshN(RenderQuality q) => q == RenderQuality.Low ? 224 : q == RenderQuality.Medium ? 320 : 400;
    public static long RenderTreeInstances(RenderQuality q) => q == RenderQuality.Low ? 16_000 : q == RenderQuality.Medium ? 32_000 : 48_000;
    const double TreeInstanceBytes = 80;

    /// <summary>The cliff drawing, only for a scenario with a 10 m terrain.</summary>
    public static class CliffBytes
    {
        public const double RockCopyPerCell = 1;
        public const double TextureCopyPerCell = 8;
        public const double MeshSlopeCopyPerVertex = 4;
        public const double GradientPerCell = 4;
        public const double MaskPerCell = 4;
        public const double MeshSlopePerVertex = 4;
        public const double SetupPerCell = 16;
    }

    const double DefaultSnapshotBudget = 150 * 1024 * 1024;

    /// <summary>Atmosphere grid of a tier.</summary>
    public static AtmosphereGridSize AtmosphereGrid(double extentM, QualityTier tier)
    {
        AtmosTierSettings ts = tier == QualityTier.Fast ? AtmosTiers.Fast : tier == QualityTier.Standard ? AtmosTiers.Standard : AtmosTiers.High;
        double cellM = Math.Min(AtmosParams.MaxCellSize, Math.Max(AtmosParams.MinCellSize, extentM / ts.NTier));
        double n = Math.Max(1, FsConv.Round(extentM / cellM));
        return new AtmosphereGridSize(cellM, n, n, ts.Levels, n * n);
    }

    // The number[] lists of the TypeScript are arrays here and must not be counted: the rain history and the records' distributions.
    private static List<object> PlainLists(ScenarioData s)
    {
        List<object> skip = [];
        if (s.Weather.RainLast20 != null) skip.Add(s.Weather.RainLast20);
        if (s.Datasets != null) skip.Add(s.Datasets);
        return skip;
    }

    /// <summary>Typed-array bytes of a scenario.</summary>
    public static double ScenarioArrayBytes(ScenarioData s) => Datasets.TypedArrayFootprint(s, new TypedArrayFootprintOptions { Skip = PlainLists(s) }).Bytes;

    /// <summary>Typed-array bytes of the worker's copy: the scenario without its places.</summary>
    public static double WorkerScenarioArrayBytes(ScenarioData s)
    {
        List<object> skip = PlainLists(s);
        if (s.Context != null) skip.Add(s.Context);
        return Datasets.TypedArrayFootprint(s, new TypedArrayFootprintOptions { Skip = skip }).Bytes;
    }

    /// <summary>Checkpoints of a run of this length.</summary>
    public static double CheckpointCount(double durationS) => 1 + Math.Min(SimParams.CheckpointRing, Math.Max(0, Math.Floor(durationS / SimParams.CheckpointIntervalS)));

    static double Part(PartCoeffs c, double cells, double columns, double embers) => FsConv.Round(c.PerCell * cells + c.PerColumn * columns + c.PerEmber * embers + c.Fixed);

    static string Kb(double b) => Datasets.FormatBytes(b);

    // Number.prototype.toLocaleString('en-AU') of a whole number.
    static string Grouped(double v) => Js.Grouped(FsConv.ToInt32(v));

    static string S(double v) => Js.Str(v);

    /// <summary>Working memory of a run.</summary>
    public static WorkingMemory WorkingMemory(MemoryModelInput i)
    {
        QualityTier tier = i.Tier == TierRequest.Fast ? QualityTier.Fast : i.Tier == TierRequest.High ? QualityTier.High : QualityTier.Standard;
        IReadOnlyDictionary<MemoryPart, PartCoeffs> E = EngineBytes[tier];
        double cells = Math.Max(0, FsConv.Round(i.FireNx) * FsConv.Round(i.FireNy));
        AtmosphereGridSize atm = AtmosphereGrid(i.ExtentM, tier);
        double embers = Math.Max(1, Math.Floor(i.MaxEmbers ?? SimParams.MaxEmbersByTier(tier)));
        double step = i.SnapshotIntervalS is { } interval && interval > 0 ? interval : 60;
        var items = new List<WorkingMemoryItem>();
        void Add(string id, string label, MemoryWhere where, double bytes, string formula, double? perCellBytes = null, string? note = null) =>
            items.Add(new WorkingMemoryItem
            {
                Id = id,
                Label = label,
                Where = where,
                Bytes = Math.Max(0, FsConv.Round(bytes)),
                Formula = formula,
                PerCellBytes = perCellBytes is { } per ? FsConv.Round(per * 10) / 10 : null,
                Note = string.IsNullOrEmpty(note) ? null : note,
            });
        string cellsText = $"{Grouped(cells)} cells";
        string colsOnly = $"{Grouped(atm.Columns)} columns";
        string colsText = $"{colsOnly} x {S(atm.Nz)} levels";

        // The scenario (measured when given): the screens and the worker's copy.
        double scenarioBytes = i.ScenarioBytes ?? FsConv.Round(cells * 135 + (i.HiResNx ?? 0) * (i.HiResNy ?? 0) * 4);
        bool measuredScenario = i.ScenarioBytes != null;
        Add("scenario-main", "Scenario data (terrain, fuel, 10 m ground, fire history, places)", MemoryWhere.Main, scenarioBytes,
            measuredScenario ? $"measured: every typed array of the scenario, {Kb(scenarioBytes)}" : $"estimated: {cellsText} x about 135 B + the 10 m grid x 4 B",
            perCellBytes: cells != 0 ? scenarioBytes / cells : 0);
        double workerScenario = i.WorkerScenarioBytes ?? scenarioBytes;
        Add("scenario-worker", "The simulation worker's copy of the scenario", MemoryWhere.Worker, workerScenario,
            workerScenario < scenarioBytes
                ? $"measured: {Kb(workerScenario)}, the scenario is copied (not moved) to the worker, without the roads, homes and place names that only the map uses"
                : "the same bytes again: the scenario is copied (not moved) to the worker so the screen keeps its own");

        // Engine (worker).
        double fire = Part(E[MemoryPart.Fire], cells, atm.Columns, embers);
        Add("fire", "Fire spread state", MemoryWhere.Worker, fire, $"{cellsText} x {S(E[MemoryPart.Fire].PerCell)} B + {Kb(E[MemoryPart.Fire].Fixed)} front bookkeeping",
            perCellBytes: E[MemoryPart.Fire].PerCell, note: "Grows a little with the burning front.");
        double explain = Part(E[MemoryPart.Explain], cells, atm.Columns, embers);
        Add("explain", "Insight engine (why the fire does what it does)", MemoryWhere.Worker, explain,
            $"{cellsText} x {S(E[MemoryPart.Explain].PerCell)} B + {colsOnly} x {S(E[MemoryPart.Explain].PerColumn)} B", perCellBytes: E[MemoryPart.Explain].PerCell);
        double moisture = Part(E[MemoryPart.Moisture], cells, atm.Columns, embers);
        Add("moisture", "Fuel moisture model", MemoryWhere.Worker, moisture, $"{cellsText} x {S(E[MemoryPart.Moisture].PerCell)} B", perCellBytes: E[MemoryPart.Moisture].PerCell);
        // Two copies of the fuel map: the base and the edited one.
        bool fuelMeasured = i.FuelMapBytes is > 0;
        double fuel = fuelMeasured ? 2 * i.FuelMapBytes!.Value : Part(E[MemoryPart.Fuel], cells, atm.Columns, embers);
        Add("fuel", "Working copies of the fuel map (edits apply to them)", MemoryWhere.Worker, fuel,
            fuelMeasured ? $"measured: 2 copies of the {Kb(i.FuelMapBytes!.Value)} fuel map (the base and the edited one)" : $"{cellsText} x {S(E[MemoryPart.Fuel].PerCell)} B",
            perCellBytes: fuelMeasured ? (cells != 0 ? fuel / cells : 0) : E[MemoryPart.Fuel].PerCell);
        double rasters = Part(E[MemoryPart.Rasters], cells, atm.Columns, embers);
        Add("rasters", "Wind, sun and environment rasters on the fire grid", MemoryWhere.Worker, rasters, $"{cellsText} x {S(E[MemoryPart.Rasters].PerCell)} B", perCellBytes: E[MemoryPart.Rasters].PerCell);
        double atmosphere = Part(E[MemoryPart.Atmosphere], cells, atm.Columns, embers);
        Add("atmosphere",
            tier == QualityTier.Fast ? "Wind model of the fast mode (the forecast wind fitted to the terrain)" : $"Atmosphere model (3-D, {S(atm.Nz)} terrain-following levels)",
            MemoryWhere.Worker, atmosphere,
            $"{colsText} of {S(FsConv.Round(atm.CellM))} m: {Kb(E[MemoryPart.Atmosphere].PerColumn)} per column + {cellsText} x {S(E[MemoryPart.Atmosphere].PerCell)} B",
            perCellBytes: cells != 0 ? atmosphere / cells : 0);
        double emberBytes = Part(E[MemoryPart.Embers], cells, atm.Columns, embers);
        Add("embers", "Ember particles and landing maps", MemoryWhere.Worker, emberBytes,
            $"{Grouped(embers)} embers x {S(E[MemoryPart.Embers].PerEmber)} B + {cellsText} x {S(E[MemoryPart.Embers].PerCell)} B",
            note: "Grows with the burning front (its lists of burning cells).");
        double nCp = CheckpointCount(i.DurationS);
        double cp0 = Part(E[MemoryPart.Checkpoint], cells, atm.Columns, embers);
        double ring = Math.Min(SimParams.CheckpointMaxBytes, (nCp - 1) * (cp0 + RingCheckpointGrowthBytes));
        double cpModel = cp0 + ring;
        double? cpMeasured = i.Measured?.CheckpointBytes;
        Add("checkpoints", $"Checkpoints for rewind ({S(nCp)}: the start and every 30 min)", MemoryWhere.Worker, cpMeasured ?? cpModel,
            cpMeasured is { } cp
                ? $"measured: {Kb(cp)}"
                : $"{S(nCp)} x about {Kb(cp0)} ({cellsText} x {S(E[MemoryPart.Checkpoint].PerCell)} B + {Grouped(atm.Columns)} columns x {S(E[MemoryPart.Checkpoint].PerColumn)} B), ring capped at {Kb(SimParams.CheckpointMaxBytes)}",
            note: "Checkpoints taken while a large fire burns are bigger.");

        // Snapshot history (screens).
        double fireNx = Math.Max(0, FsConv.Round(i.FireNx));
        double fireWind = fireNx > 0
            ? FireWind.FireWindBytesModel(FsConv.ToInt32(fireNx), FsConv.ToInt32(Math.Max(0, FsConv.Round(i.FireNy))), i.FireCellM ?? i.ExtentM / fireNx)
            : 0;
        double kfBytes = KeyframeBytesModel(tier, cells, atm.Columns, atm.Nz, fireWind);
        double keptBytes = KeptKeyframeBytesModel(tier, cells, atm.Columns, atm.Nz, fireWind);
        double windBytes = WindVolumeBytesModel(tier, atm.Columns, atm.Nz);
        double keyEvery = Math.Max(300, step);
        double nKeys = Math.Floor(i.DurationS / keyEvery) + 1;
        double nFrames = Math.Floor(i.DurationS / step) + 1;
        double fireArrays = SnapshotFireBytesPerCell * cells;
        double head = 2048 + fireArrays + kfBytes;
        double history = head + fireArrays * 3 + 4 * cells + nKeys * (keptBytes + windBytes) + nFrames * (FrameBytes + EmberFrameBytes);
        double budget = i.SnapshotBudgetBytes is { } b && b > 0 ? b : DefaultSnapshotBudget;
        double? snapMeasured = i.Measured?.SnapshotStoreBytes;
        Add("snapshots", "Time-scrubber history (fire front, keyframes every 5 min, one frame per step)", MemoryWhere.Main,
            snapMeasured ?? Math.Min(budget, history),
            snapMeasured is { } snap
                ? $"measured: {Kb(snap)} of a {Kb(budget)} budget"
                : $"{S(nKeys)} keyframes x {Kb(keptBytes)}{(windBytes > 0 ? $" + up to {S(nKeys)} copies of the 3-D wind x {Kb(windBytes)}" : "")} + {S(nFrames)} frames x {Kb(FrameBytes + EmberFrameBytes)} + fire arrays; kept under {Kb(budget)} (older history is thinned)");

        // Graphics memory (estimates).
        RenderQuality q = i.RenderQuality ?? Fs.Scenario.RenderQuality.Medium;
        double hn = Math.Max(i.HiResNx ?? 0, i.HiResNy ?? 0);
        double meshN = hn > 0 ? Math.Min(hn, RenderMeshN(q)) : RenderMeshN(q);
        double meshBytes = meshN * meshN * 12 + (meshN - 1) * (meshN - 1) * 6 * (meshN * meshN > 65535 ? 4 : 2) + meshN * meshN * 4;
        Add("gpu-terrain", "Ground mesh and shading texture", MemoryWhere.Gpu, meshBytes, $"{S(meshN)} x {S(meshN)} samples: positions 12 B + triangle indices + a 4 B shade texel each (estimate)");
        if (hn > 0)
        {
            double hiCells = Math.Max(i.HiResNx ?? 0, 0) * Math.Max(i.HiResNy ?? 0, 0);
            string hiText = $"{Grouped(hiCells)} ground cells of 10 m";
            double cliffKept = hiCells * (CliffBytes.RockCopyPerCell + CliffBytes.TextureCopyPerCell) + meshN * meshN * CliffBytes.MeshSlopeCopyPerVertex;
            Add("cliff-main", "Cliff drawing: rock copy that keeps trees off bare faces, and the copies of its textures", MemoryWhere.Main, cliffKept,
                $"{hiText} x ({S(CliffBytes.RockCopyPerCell)} B rock copy + {S(CliffBytes.TextureCopyPerCell)} B for the copies kept of the two textures) + {S(meshN)} x {S(meshN)} mesh vertices x {S(CliffBytes.MeshSlopeCopyPerVertex)} B",
                note: $"While the scenario is set up about {Kb(hiCells * CliffBytes.SetupPerCell)} more is held (the sharpened ground and the lighting arrays), and released once the picture is built.");
            Add("gpu-cliff-light", "Cliff drawing: lighting gradient of the 10 m ground", MemoryWhere.Gpu, hiCells * CliffBytes.GradientPerCell + meshN * meshN * CliffBytes.MeshSlopePerVertex,
                $"{hiText} x {S(CliffBytes.GradientPerCell)} B + {S(meshN)} x {S(meshN)} mesh vertices x {S(CliffBytes.MeshSlopePerVertex)} B for the mesh's own slope (estimate)");
            Add("gpu-cliff-rock", "Cliff drawing: rock mask (rock, scree, lip pavement)", MemoryWhere.Gpu, hiCells * CliffBytes.MaskPerCell, $"{hiText} x {S(CliffBytes.MaskPerCell)} B (estimate)");
        }
        double dataTex = cells * 16;
        Add("gpu-data", "Fire and heat-map textures on the fire grid", MemoryWhere.Gpu, dataTex, $"{cellsText} x about 16 B (about four float textures; estimate)");
        if (i.Imagery is { } imagery && imagery.Width > 0 && imagery.Height > 0)
        {
            double img = FsConv.Round(imagery.Width * imagery.Height * 4 * (4.0 / 3.0));
            Add("gpu-imagery", "Aerial photo texture", MemoryWhere.Gpu, img, $"{S(imagery.Width)} x {S(imagery.Height)} pixels x 4 B, plus a third for mipmaps (estimate)");
        }
        double trees = RenderTreeInstances(q) * TreeInstanceBytes;
        Add("gpu-trees", "Trees drawn in 3-D", MemoryWhere.Gpu, trees, $"up to {Js.Grouped(RenderTreeInstances(q))} tree instances x about {S(TreeInstanceBytes)} B (estimate)");

        double Sum(MemoryWhere w) => items.Where(x => x.Where == w).Aggregate(0.0, (a, x) => a + x.Bytes);
        double mainBytes = Sum(MemoryWhere.Main);
        double workerBytes = Sum(MemoryWhere.Worker);
        double gpuBytes = Sum(MemoryWhere.Gpu);
        var notes = new List<string>
        {
            measuredScenario ? $"The scenario data{(fuelMeasured ? " and the fuel copies" : "")} are measured; the rest of the engine, the scrubber history and the GPU are modelled from the grid sizes." : "Every figure is modelled from the grid sizes.",
            "Engine figures reproduce measured runs within a few per cent (coefficients measured 2026-09-30 from the engine's own arrays).",
            "GPU figures are estimates: WebGL does not report how much memory it uses.",
            "JavaScript objects (feature lists, labels, closures) are not counted: typed arrays hold nearly all the data.",
        };
        notes.Add($"An Air slices recording adds up to {Kb(SliceRecorderBudgetBytes(budget))} while a line is recorded; it is not in the figures above.");
        if (i.Tier == TierRequest.Auto) notes.Insert(0, "Auto tier: shown for Standard, the usual result; on a phone far too slow for the 3-D air, Auto picks Fast at the start, which uses less.");
        return new WorkingMemory { Tier = tier, Items = [.. items], TotalBytes = mainBytes + workerBytes + gpuBytes, MainBytes = mainBytes, WorkerBytes = workerBytes, GpuBytes = gpuBytes, Cells = FsConv.ToInt32(cells), Notes = [.. notes] };
    }

    /// <summary>The working memory of a built scenario.</summary>
    public static WorkingMemory WorkingMemoryForScenario(ScenarioData s, WorkingMemoryOptions? o = null)
    {
        o ??= new WorkingMemoryOptions();
        GridSpec g = s.Terrain.Grid;
        TierRequest tier = o.Tier ?? s.Options.Tier ?? TierRequest.Auto;
        QualityTier concrete = tier == TierRequest.Fast ? QualityTier.Fast : tier == TierRequest.High ? QualityTier.High : QualityTier.Standard;
        // The engine uses the scenario's ember budget when it differs from the tier default.
        double maxEmbers = s.Options.MaxEmbers;
        return WorkingMemory(new MemoryModelInput
        {
            Tier = tier,
            FireNx = g.Nx,
            FireNy = g.Ny,
            ExtentM = s.Extent,
            FireCellM = g.CellSize,
            MaxEmbers = maxEmbers,
            DurationS = s.Duration,
            SnapshotIntervalS = s.Options.SnapshotInterval,
            ScenarioBytes = ScenarioArrayBytes(s),
            WorkerScenarioBytes = WorkerScenarioArrayBytes(s),
            FuelMapBytes = Datasets.TypedArrayFootprint(s.Fuel).Bytes,
            HiResNx = s.TerrainHiRes?.Grid.Nx,
            HiResNy = s.TerrainHiRes?.Grid.Ny,
            Imagery = o.Imagery,
            RenderQuality = o.RenderQuality,
            SnapshotBudgetBytes = o.SnapshotBudgetBytes,
            Measured = o.Measured,
        });
    }

    /// <summary>The JavaScript heap of a web view, when the application has it; a plain note when it does not.</summary>
    public static LiveMemory LiveMemory(PerfMemory? m = null, double? nowMs = null)
    {
        static bool Ok(double? v) => v is { } x && double.IsFinite(x) && x > 0;
        if (m == null || !Ok(m.UsedJSHeapSize))
            return new LiveMemory { Available = false, Note = "Not available on this device: its browser engine does not report memory use." };
        var live = new LiveMemory
        {
            Available = true,
            UsedJSHeapBytes = m.UsedJSHeapSize,
            Note = "JavaScript heap of the screen thread only (the simulation worker and the graphics memory are not included); the browser rounds it.",
            MeasuredAt = nowMs ?? Build.Now(),
        };
        if (Ok(m.TotalJSHeapSize)) live.TotalJSHeapBytes = m.TotalJSHeapSize;
        if (Ok(m.JsHeapSizeLimit)) live.LimitBytes = m.JsHeapSizeLimit;
        return live;
    }
}
