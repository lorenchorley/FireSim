// src/scenario/build.ts: builds the scenario data of a place, its weather and its layers.
// Order: terrain, canopy, vegetation, fire history, weather, drought, fuel, places. The places query runs beside them.
// Offline every layer falls back with a warning; the build fails only for an invalid request or when cancelled.
using System.Diagnostics;
using System.Globalization;
using Fs.Scenario.Data;
using Fs.Solver.Fire;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario;

public sealed class BuildCancelledError : OperationCanceledException
{
    public BuildCancelledError() : base("Build cancelled") { }
}

/// <summary>Resolved geometry of a request.</summary>
public sealed class ResolvedRequest
{
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public required double FireCellSize { get; set; }
    public string? DemoSiteId { get; set; }
    public required double Duration { get; set; }
    public required string Name { get; set; }
    public required List<string> Warnings { get; set; }
}

public static class Build
{
    /// <summary>Date.now() of the build (epoch ms). A test or a comparison run can fix it.</summary>
    public static Func<double> Clock { get; set; } = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>performance.now() (ms since an arbitrary origin), for durations only.</summary>
    public static Func<double> Stopclock { get; set; } = () => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    internal static double Now() => Clock();

    /// <summary>
    /// Normalises a request: a replay runs at its demo site, the extent is kept to 3-12 km (9 km for replays and offline
    /// demo runs) and to a multiple of the fire cell.
    /// </summary>
    public static ResolvedRequest ResolveRequest(ScenarioRequest req)
    {
        var warnings = new List<string>();
        var centre = new LatLon { Lat = req.Centre.Lat, Lon = req.Centre.Lon };
        string? demoSiteId = req.DemoSiteId;
        string? name = req.Name;
        var replay = req.Weather as WeatherMode.Replay;
        if (replay != null)
        {
            ReplayInfo? info = Replays.ReplayInfo(replay.ReplayId);
            DemoSite? at = info != null ? DemoSites.All.FirstOrDefault(s => s.Id == info.Site) : null;
            if (info == null || at == null) throw new InvalidOperationException($"Unknown replay '{replay.ReplayId}'");
            centre = at.Centre.Copy();
            demoSiteId = at.Id;
            name ??= info.Name;
        }
        if (!double.IsFinite(centre.Lat) || !double.IsFinite(centre.Lon) || Math.Abs(centre.Lat) > 90) throw new ArgumentOutOfRangeException(null, "Scenario centre is not a valid location");
        double extent = double.IsFinite(req.Extent) && req.Extent > 0 ? req.Extent : !string.IsNullOrEmpty(demoSiteId) ? ScenarioParams.DemoExtentM : 6000;
        extent = Units.Clamp(extent, ScenarioParams.MinExtentM, ScenarioParams.MaxExtentM);
        if (!string.IsNullOrEmpty(demoSiteId) && (replay != null || !req.Online) && extent > ScenarioParams.DemoExtentM)
        {
            extent = ScenarioParams.DemoExtentM;
            warnings.Add(Messages.ExtentClamped(ScenarioParams.DemoExtentM / 1000, replay != null ? "replays use the bundled 9 km demo area" : "offline: bundled 9 km demo area"));
        }
        DesktopDetailLevel? detail = req.Options?.DesktopDetail;
        if (detail != null && extent > ScenarioParams.DesktopDetailMaxExtentM)
            throw new ArgumentOutOfRangeException(null, $"The finer grids need an area of {Js.Str(ScenarioParams.DesktopDetailMaxExtentM / 1000)} km or less.");
        var cell = ScenarioParams.BuiltFireCell(extent, req.Options?.FireCellSize, req.Options?.Tier, detail);
        double fireCellSize = cell.CellM;
        if (cell.Coarsened) warnings.Add(Messages.CellCoarsened(ScenarioParams.FireCellM));
        extent = FsConv.Round(extent / fireCellSize) * fireCellSize;
        double duration = double.IsFinite(req.Duration) && req.Duration > 0 ? req.Duration : ScenarioParams.DefaultDurationS;
        DemoSite? site = !string.IsNullOrEmpty(demoSiteId) ? DemoSites.All.FirstOrDefault(s => s.Id == demoSiteId) : null;
        name ??= site?.Name ?? $"{Js.Fixed(centre.Lat, 3)}, {Js.Fixed(centre.Lon, 3)}";
        return new ResolvedRequest { Centre = centre, Extent = extent, FireCellSize = fireCellSize, Duration = duration, Name = name, Warnings = warnings, DemoSiteId = string.IsNullOrEmpty(demoSiteId) ? null : demoSiteId };
    }

    /// <summary>Simulation options for the built grids (tier defaults unless the request sets them).</summary>
    public static SimOptions ResolveOptions(ScenarioRequest req, double extent, double fireCellSize)
    {
        SimOptionsPatch given = req.Options ?? new SimOptionsPatch();
        SimOptions o = SimOptions.Default();
        o.Seed = given.Seed ?? o.Seed;
        o.AtmosCellSize = given.AtmosCellSize ?? o.AtmosCellSize;
        o.AtmosLevels = given.AtmosLevels ?? o.AtmosLevels;
        o.AtmosTop = given.AtmosTop ?? o.AtmosTop;
        o.Coupling = given.Coupling ?? o.Coupling;
        o.Embers = given.Embers ?? o.Embers;
        o.MaxEmbers = given.MaxEmbers ?? o.MaxEmbers;
        o.MountainPhenomena = given.MountainPhenomena ?? o.MountainPhenomena;
        o.SnapshotInterval = given.SnapshotInterval ?? o.SnapshotInterval;
        o.MaxStepS = given.MaxStepS ?? o.MaxStepS;
        o.AtmosDz1 = given.AtmosDz1 ?? o.AtmosDz1;
        o.DesktopDetail = given.DesktopDetail ?? o.DesktopDetail;
        o.FireCellSize = fireCellSize;
        TierRequest tier = given.Tier ?? o.Tier ?? TierRequest.Auto;
        o.Tier = tier;
        if (given.AtmosCellSize == null) o.AtmosCellSize = FsConv.Round(Units.Clamp(extent / (tier == TierRequest.High ? 60 : 45), 100, 270));
        if (given.AtmosLevels == null) o.AtmosLevels = tier == TierRequest.High ? 24 : 20;
        if (given.AtmosDz1 == null) o.AtmosDz1 = tier == TierRequest.High ? 25 : 30;
        if (given.MaxEmbers == null) o.MaxEmbers = tier == TierRequest.Fast ? 2000 : 4000;
        return o;
    }

    /// <summary>
    /// Builds the scenario of a request. <paramref name="onProgress"/> receives each step with the warnings so far;
    /// cancelling throws <see cref="BuildCancelledError"/>. Missing data never fails: each fallback adds a warning.
    /// </summary>
    public static async Task<ScenarioData> BuildScenario(ScenarioRequest req, Action<BuildProgress>? onProgress = null, CancellationToken signal = default)
    {
        // The places query has its own token: it stops with the caller's, and when the build fails or finishes.
        using var background = CancellationTokenSource.CreateLinkedTokenSource(signal);
        try
        {
            return await RunBuild(req, onProgress, signal, background.Token);
        }
        catch (OperationCanceledException e) when (signal.IsCancellationRequested && e is not BuildCancelledError)
        {
            throw new BuildCancelledError();
        }
        finally
        {
            await background.CancelAsync();
        }
    }

    static void Check(CancellationToken signal)
    {
        if (signal.IsCancellationRequested) throw new BuildCancelledError();
    }

    static async Task<ScenarioData> RunBuild(ScenarioRequest req, Action<BuildProgress>? onProgress, CancellationToken signal, CancellationToken backgroundSignal)
    {
        var warnings = new List<string>();
        void AddWarnings(IEnumerable<string> ws)
        {
            foreach (string w in ws)
                if (!warnings.Contains(w)) warnings.Add(w);
        }
        double now = req.Now ?? Now();
        IKV kv = Data.Cache.OpenCache();
        // The request ledger counts the bytes, requests and times of every read of this build, per data set.
        var ledger = new DatasetLedger(new LedgerOptions { Clock = Now });
        double startedAt = Now();
        var timings = new BuildTimings();
        double stepStart = ledger.Now();
        double Lap()
        {
            double t = ledger.Now();
            double took = t - stepStart;
            stepStart = t;
            return took;
        }
        void Report(BuildStep step, double fraction, string message)
        {
            try
            {
                onProgress?.Invoke(new BuildProgress { Step = step, Fraction = Units.Clamp(fraction, 0, 1), Message = message, Warnings = [.. warnings], Datasets = DatasetProgress(ledger) });
            }
            catch (Exception e) when (e is not NotImplementedException)
            {
                // A failing progress callback must not break the build.
            }
        }
        ResolvedRequest rr = ResolveRequest(req);
        AddWarnings(rr.Warnings);
        LayerContext Layer(CancellationToken token) => new() { Centre = rr.Centre, Extent = rr.Extent, Online = req.Online, Kv = kv, Ledger = ledger, DemoSiteId = rr.DemoSiteId, Signal = token };
        LayerContext layerCtx = Layer(signal);
        Check(signal);

        // Places (roads, homes, place names): started now, collected after the fuel step.
        bool placesActive = false;
        string placesNote = "Roads, homes and place names…";
        double placesStart = ledger.Now();
        Task<ContextResult> placesTask = Context.LoadContext(new ContextRequest
        {
            Centre = rr.Centre,
            Extent = rr.Extent,
            Online = req.Online,
            Kv = kv,
            Ledger = ledger,
            DemoSiteId = rr.DemoSiteId,
            Signal = backgroundSignal,
            Now = now,
            OnProgress = (f, m) =>
            {
                placesNote = m;
                if (placesActive) Report(BuildStep.Places, 0.9 + 0.08 * f, m);
            },
        });

        // Terrain.
        Report(BuildStep.Terrain, 0.02, "Loading terrain…");
        stepStart = ledger.Now();
        HiResResult hi = await HiResTerrain.LoadHiResDem(new HiResRequest
        {
            Centre = rr.Centre,
            Extent = rr.Extent,
            Online = req.Online,
            Kv = kv,
            Ledger = ledger,
            DemoSiteId = rr.DemoSiteId,
            Signal = signal,
            OnProgress = (f, m) => Report(BuildStep.Terrain, 0.02 + 0.1 * f, m),
        });
        Check(signal);
        AddWarnings(hi.Warnings);
        Report(BuildStep.Terrain, 0.13, "Analysing slopes, aspects and landforms…");
        Terrain terrain = HiResTerrain.FireTerrainFromHiRes(hi.Dem, rr.FireCellSize);
        TerrainDerived derived = Analysis.TerrainDerived(terrain);
        double zMedian = HiResTerrain.MedianOf(terrain.Elevation);
        double zCentre = HiResTerrain.ElevationAtLocal(terrain, 0, 0);
        timings.Terrain = Lap();
        Check(signal);

        // Canopy.
        Report(BuildStep.Canopy, 0.2, "Canopy height…");
        CanopyLayer canopy = await Layers.LoadCanopyLayer(terrain.Grid, layerCtx);
        AddWarnings(canopy.Warnings);
        timings.Canopy = Lap();
        Check(signal);
        // Not in the TypeScript: cliffs under trees do not stop the fire. Heights and slopes stay, so the derived terrain does too.
        if (req.OpenWoodedWalls && canopy.Canopy is { } trees)
            terrain = CliffRule.OpenWalls(terrain, trees.Cover, trees.Valid, new TerrainHiRes { Grid = hi.Dem.Grid, Elevation = hi.Dem.Elevation }).Terrain;

        // Vegetation.
        Report(BuildStep.Vegetation, 0.3, "Vegetation map…");
        VectorLayer veg = await Layers.LoadVegetationLayer(layerCtx);
        AddWarnings(veg.Warnings);
        int n = terrain.Grid.Nx * terrain.Grid.Ny;
        byte[] classId;
        byte[] minorityWet;
        List<VegetationRecord> vegRecs = veg.Geojson is { } vegJson ? Svtm.ParseVegetation(vegJson) : [];
        if (vegRecs.Count > 0)
        {
            Report(BuildStep.Vegetation, 0.35, $"Mapping {Js.Str(vegRecs.Count)} vegetation polygons…");
            VegetationRaster raster = Svtm.RasteriseVegetation(terrain.Grid, vegRecs, terrain);
            classId = raster.ClassId;
            minorityWet = raster.MinorityWet;
            if (veg.Partial) AddWarnings([Messages.VegetationPartial]);
        }
        else
        {
            classId = new byte[n];
            Array.Fill(classId, (byte)Catalogue.ClassInfer);
            minorityWet = new byte[n];
            AddWarnings([Messages.VegetationInferred]);
        }
        timings.Vegetation = Lap();
        Check(signal);

        // Fire history (parsed now, rasterised at the final start time in the fuel step).
        Report(BuildStep.FireHistory, 0.45, "Fire history…");
        VectorLayer fh = await Layers.LoadFireHistoryLayer(layerCtx);
        AddWarnings(fh.Warnings);
        ParsedFireHistory? parsedHistory = fh.Geojson is { } fireJson ? History.ParseFireHistoryWithMeta(fireJson) : null;
        if (parsedHistory == null) AddWarnings([Messages.FireHistoryUnavailable]);
        else if (fh.Partial) AddWarnings([Messages.FireHistoryPartial]);
        timings.FireHistory = Lap();
        Check(signal);

        // Weather.
        Report(BuildStep.Weather, 0.55, "Weather…");
        // Belt-kit readings: the station is at the centre unless given. A reading that cannot be converted is skipped.
        List<BeltKitReading>? belt = null;
        if (req.BeltKit is { Length: > 0 })
        {
            belt = [];
            foreach (BeltKitInput b in req.BeltKit)
            {
                try
                {
                    BeltKitInput at = b.Copy();
                    at.Elevation = b.Elevation ?? zCentre;
                    belt.Add(global::Fs.Scenario.BeltKit.BeltKitReading(at));
                }
                catch (Exception e) when (e is not NotImplementedException)
                {
                    AddWarnings([Messages.BeltKitRejected(e.Message)]);
                }
            }
            if (belt.Count == 0) belt = null;
        }
        var wctx = new WeatherContext
        {
            Centre = rr.Centre,
            Online = req.Online,
            Kv = kv,
            Now = now,
            Duration = rr.Duration,
            MedianElevation = zMedian,
            CentreElevation = zCentre,
            Relief = terrain.MaxElevation - terrain.MinElevation,
            Ledger = ledger,
            OnStatus = m => Report(BuildStep.Weather, 0.6, m),
            SiteId = rr.DemoSiteId,
            Signal = signal,
            BeltKit = belt,
        };
        ResolvedWeather weather = await WeatherSources.ResolveWeather(req.Weather, wctx);
        AddWarnings(weather.Warnings);
        timings.Weather = Lap();
        Check(signal);
        double t0 = weather.T0;
        double duration = rr.Duration;
        if (weather.MaxDuration < duration)
        {
            duration = Math.Max(ScenarioParams.MinWeatherAfterStartH * 3600, Math.Floor(weather.MaxDuration / 600) * 600);
            AddWarnings([Messages.DurationClamped(duration / 3600)]);
        }

        // Drought.
        Report(BuildStep.Drought, 0.7, "Drought (KBDI, drought factor)…");
        DroughtResult drought = await WeatherSources.ResolveDrought(weather, wctx);
        WeatherSources.ApplyDrought(weather.Series, drought);
        AddWarnings(drought.Warnings);
        timings.Drought = Lap();
        Check(signal);

        // Fuel.
        Report(BuildStep.Fuel, 0.8, "Fuel map…");
        HistoryRaster history = parsedHistory != null
            ? History.RasteriseFireHistory(terrain.Grid, parsedHistory.Records, t0, new RasteriseHistoryOptions { VerDate = parsedHistory.VerDate, ClassId = classId })
            : History.EmptyHistory(terrain.Grid);
        AddWarnings(history.Warnings);
        string[] sources = [hi.Dem.Source, veg.Source, fh.Source, canopy.Canopy?.Source ?? "Canopy: type defaults"];
        FuelMap fuel = FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain,
            Derived = derived,
            ClassId = classId,
            MinorityWet = minorityWet,
            History = history,
            Canopy = canopy.Canopy is { } c ? new CanopyRaster { Height = c.Height, Cover = c.Cover, Valid = c.Valid } : null,
            T0 = t0,
            DroughtFactor = drought.Df,
            Kbdi = drought.Kbdi,
            Month = int.Parse(Physics.LocalDate(t0).AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture),
            Sources = sources,
        });
        timings.Fuel = Lap();
        Check(signal);

        // Places.
        Report(BuildStep.Places, 0.9, placesNote);
        placesActive = true;
        ContextResult places = await placesTask;
        timings.Places = ledger.Now() - placesStart;
        Check(signal);
        AddWarnings(places.Warnings);

        // Imagery (which photo the view will show) and the manifest of the bundled data.
        double tImagery = ledger.Now();
        ImageryInfo? imagery = null;
        try { imagery = await Imagery.DescribeImagery(terrain.Grid, layerCtx); }
        catch (Exception e) when (e is not NotImplementedException) { }
        timings.Imagery = ledger.Now() - tImagery;
        BundleManifest? bundle = null;
        try { bundle = await BundleManifestExt.LoadBundleManifest(signal); }
        catch (Exception e) when (e is not NotImplementedException) { }
        List<AreaPackMeta> packs = [];
        try { packs = await Data.Cache.FindAreaPacks(rr.Centre, rr.Extent, kv); }
        catch (Exception e) when (e is not NotImplementedException) { }
        Check(signal);

        // Options and assembly.
        SimOptions options = ResolveOptions(req, rr.Extent, rr.FireCellSize);
        WeatherSeries series = weather.Series;
        // Every build warning travels with the scenario on weather.warnings.
        AddWarnings(weather.Warnings);
        AddWarnings(drought.Warnings);
        series.Warnings = [.. (series.Warnings ?? []).Concat(warnings).Distinct(StringComparer.Ordinal)];
        string idPlace = rr.DemoSiteId ?? $"{Js.Fixed(rr.Centre.Lat, 3)},{Js.Fixed(rr.Centre.Lon, 3)}";
        var scenario = new ScenarioData
        {
            Id = $"{idPlace}-{Js.Iso(t0)[..16].Replace("-", "", StringComparison.Ordinal).Replace(":", "", StringComparison.Ordinal)}Z-{req.Weather.Kind}",
            Name = rr.Name,
            Origin = rr.Centre.Copy(),
            Extent = rr.Extent,
            Terrain = terrain,
            Fuel = fuel,
            Weather = series,
            StartTime = t0,
            Duration = duration,
            Ignitions = [],
            Edits = [.. weather.Edits],
            Options = options,
            TerrainHiRes = new TerrainHiRes { Grid = hi.Dem.Grid, Elevation = hi.Dem.Elevation },
            FuelHistory = history.Compact,
            ActiveFires = [.. history.ActiveFires],
            Context = places.Context,
        };
        // The data-set inventory: what went into the scenario, with sizes, origins, dates and licences.
        try
        {
            AssembledDatasets assembled = DatasetAssembly.AssembleDatasets(new AssembleInputs
            {
                Ledger = ledger,
                Bundle = bundle,
                Now = now,
                StartedAt = startedAt,
                BuiltAt = Now(),
                Request = req,
                Rr = rr,
                Options = options,
                ScenarioId = scenario.Id,
                ScenarioName = scenario.Name,
                StartTime = t0,
                DurationS = duration,
                Terrain = terrain,
                HiRes = hi.Dem,
                Hi = hi,
                LocalRelief = derived.LocalRelief,
                TerrainMedianElevation = zMedian,
                Imagery = imagery,
                Canopy = canopy,
                Veg = veg,
                VegPolygons = vegRecs.Count,
                Fh = fh,
                ParsedHistory = parsedHistory,
                IncludedFires = history.Included,
                ActiveFires = history.ActiveFires,
                FuelHistory = history.Compact,
                Fuel = fuel,
                Weather = weather,
                Drought = drought,
                Series = series,
                Places = places,
                Edits = scenario.Edits,
                Ignitions = scenario.Ignitions,
                BeltReadings = belt?.Count ?? 0,
                Timings = timings,
                Warnings = new BuildWarnings
                {
                    Terrain = hi.Warnings,
                    Canopy = canopy.Warnings,
                    Vegetation = veg.Warnings,
                    FireHistory = [.. fh.Warnings, .. history.Warnings],
                    Weather = weather.Warnings,
                    Drought = drought.Warnings,
                },
                AllWarnings = series.Warnings,
                // What the run will hold in memory: the scenario measured, the engine modelled from these grids.
                WorkingMemory = MemoryModel.WorkingMemoryForScenario(scenario, imagery != null ? new WorkingMemoryOptions { Imagery = new MemoryImagery { Width = imagery.DrawnPx.W, Height = imagery.DrawnPx.H } } : null),
                Packs = packs,
            });
            scenario.Datasets = assembled.Datasets;
            scenario.DatasetSummary = assembled.Summary;
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            // The inventory is documentation: a fault in it must never cost the user the scenario.
            Trace.TraceWarning($"[scenario] data-set inventory failed: {e}");
        }
        Report(BuildStep.Done, 1, "Scenario ready");
        return scenario;
    }

    /// <summary>Warnings a built scenario carries.</summary>
    public static string[] ScenarioWarnings(ScenarioData s) => s.Weather.Warnings ?? [];

    /// <summary>The ledger's totals per data set so far, for the progress events.</summary>
    static BuildDatasetProgress[] DatasetProgress(DatasetLedger ledger) =>
    [
        .. ledger.Tags().Select(id =>
        {
            LedgerTotals t = ledger.Totals(id);
            return new BuildDatasetProgress { Id = id, Requests = t.Requests, Failures = t.Failures, Bytes = t.Bytes, NetworkBytes = t.NetworkBytes, NetworkUnmeasuredBytes = t.NetworkUnmeasuredBytes, CacheBytes = t.CacheBytes, PackBytes = t.PackBytes, BundledBytes = t.BundledBytes };
        }),
    ];
}
