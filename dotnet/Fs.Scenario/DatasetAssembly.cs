// src/scenario/datasetAssembly.ts: the data set records and their summary for a finished build.
using Fs.Scenario.Data;
using Fs.Solver.Fuel;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario;

public sealed class AssembleInputs
{
    public required DatasetLedger Ledger { get; set; }
    public BundleManifest? Bundle { get; set; }
    /// <summary>The build's clock (unix ms).</summary>
    public required double Now { get; set; }
    public required double StartedAt { get; set; }
    public required double BuiltAt { get; set; }
    public required ScenarioRequest Request { get; set; }
    public required ResolvedRequest Rr { get; set; }
    public required SimOptions Options { get; set; }
    public required string ScenarioId { get; set; }
    public required string ScenarioName { get; set; }
    public required double StartTime { get; set; }
    public required double DurationS { get; set; }
    public required Terrain Terrain { get; set; }
    public required HiResDem HiRes { get; set; }
    public required HiResResult Hi { get; set; }
    public float[]? LocalRelief { get; set; }
    public required double TerrainMedianElevation { get; set; }
    public ImageryInfo? Imagery { get; set; }
    public required CanopyLayer Canopy { get; set; }
    public required VectorLayer Veg { get; set; }
    public required int VegPolygons { get; set; }
    public required VectorLayer Fh { get; set; }
    public ParsedFireHistory? ParsedHistory { get; set; }
    public required IReadOnlyList<FireHistoryRecord> IncludedFires { get; set; }
    public required IReadOnlyList<FireHistoryRecord> ActiveFires { get; set; }
    public object? FuelHistory { get; set; }
    public required FuelMap Fuel { get; set; }
    public required ResolvedWeather Weather { get; set; }
    public required DroughtResult Drought { get; set; }
    public required WeatherSeries Series { get; set; }
    public required ContextResult Places { get; set; }
    public required IReadOnlyList<ScenarioEdit> Edits { get; set; }
    public required IReadOnlyList<Ignition> Ignitions { get; set; }
    public required int BeltReadings { get; set; }
    public required BuildTimings Timings { get; set; }
    public required BuildWarnings Warnings { get; set; }
    /// <summary>Every build warning, once.</summary>
    public required IReadOnlyList<string> AllWarnings { get; set; }
    public WorkingMemory? WorkingMemory { get; set; }
    /// <summary>Area packs covering the domain.</summary>
    public IReadOnlyList<AreaPackMeta>? Packs { get; set; }
}

public sealed class AssembledDatasets
{
    public required DatasetRecord[] Datasets { get; set; }
    public required DatasetSummary Summary { get; set; }
}

public static class DatasetAssembly
{
    public static AssembledDatasets AssembleDatasets(AssembleInputs a)
    {
        var map = new MapInputs
        {
            Ledger = a.Ledger,
            Bundle = a.Bundle,
            Now = a.Now,
            Centre = a.Rr.Centre,
            ExtentM = a.Rr.Extent,
            FireCellM = a.Rr.FireCellSize,
            Online = a.Request.Online,
            DemoSiteId = a.Rr.DemoSiteId,
            Terrain = a.Terrain,
            HiRes = a.HiRes,
            Hi = a.Hi,
            LocalRelief = a.LocalRelief,
            Imagery = a.Imagery,
            Canopy = a.Canopy,
            Veg = a.Veg,
            VegPolygons = a.VegPolygons,
            Fh = a.Fh,
            ParsedHistory = a.ParsedHistory,
            Fuel = a.Fuel,
            IncludedFires = a.IncludedFires,
            ActiveFires = a.ActiveFires,
            FuelHistory = a.FuelHistory,
            Timings = a.Timings,
            Warnings = a.Warnings,
        };
        var wx = new WeatherInputs
        {
            Ledger = a.Ledger,
            Bundle = a.Bundle,
            Now = a.Now,
            Centre = a.Rr.Centre,
            ExtentM = a.Rr.Extent,
            Online = a.Request.Online,
            Weather = a.Weather,
            Drought = a.Drought,
            Series = a.Series,
            StartTime = a.StartTime,
            DurationS = a.DurationS,
            TerrainMedianElevation = a.TerrainMedianElevation,
            Timings = a.Timings,
            Warnings = a.Warnings,
            IsPast = a.Request.Weather.Kind == "past",
        };
        var records = new List<DatasetRecord>(DatasetRecords.MapRecords(map));
        records.Add(DatasetRecordsWeather.WeatherRecord(wx));
        records.Add(DatasetRecordsWeather.UpperAirRecord(wx));
        records.Add(DatasetRecordsWeather.DroughtRecord(wx));
        records.AddRange(DatasetRecordsPlaces.PlacesRecords(new PlacesInputs { Ledger = a.Ledger, Bundle = a.Bundle, Now = a.Now, Centre = a.Rr.Centre, ExtentM = a.Rr.Extent, Places = a.Places, TimingMs = a.Timings.Places }));
        records.Add(DatasetRecordsPlaces.FuelRecord(new FuelInputs { Now = a.Now, Centre = a.Rr.Centre, ExtentM = a.Rr.Extent, Fuel = a.Fuel, Inputs = [.. records], TimingMs = a.Timings.Fuel }));
        records.Add(DatasetRecordsPlaces.UserEditsRecord(new UserInputs { Now = a.Now, Edits = a.Edits, Ignitions = a.Ignitions, WeatherKind = Wire<WeatherSourceKind>.Name(a.Series.Kind), BeltReadings = a.BeltReadings }));
        List<string> sites = [.. new[] { a.Hi.SiteId }.Concat(a.Hi.Info.Tiles?.Sites ?? []).Concat([a.Veg.Info?.SiteId, a.Fh.Info?.SiteId, a.Canopy.Canopy?.Site, a.Imagery?.SiteId, a.Places.Info.SiteId]).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!)];
        DatasetRecord? bundle = DatasetRecordsPlaces.BundleRecord(new BundleRecordInputs
        {
            Now = a.Now,
            Centre = a.Rr.Centre,
            ExtentM = a.Rr.Extent,
            Sites = sites,
            Bundle = a.Bundle,
            Ledger = a.Ledger,
            ReplayId = a.Weather.Detail.Replay?.Id,
            ExtraReadBytes = a.Imagery?.JpgBytes,
        });
        if (bundle != null) records.Add(bundle);
        List<string> usedPacks = [.. new[] { a.Hi.Info.PackName }.Concat(a.Hi.Info.Tiles?.Packs ?? []).Concat([a.Veg.Info?.PackName, a.Fh.Info?.PackName, a.Canopy.Info.PackName, a.Weather.Detail.PackName, a.Drought.Info?.PackName, a.Places.Info.PackName]).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!)];
        DatasetRecord? pack = usedPacks.Count > 0 && a.Packs is { Count: > 0 }
            ? DatasetRecordsPlaces.PackRecord(new PackRecordInputs { Now = a.Now, Centre = a.Rr.Centre, ExtentM = a.Rr.Extent, Packs = a.Packs, Used = usedPacks, Ledger = a.Ledger })
            : null;
        if (pack != null) records.Add(pack);
        DatasetRecord[] datasets = Datasets.SortDatasets(records);
        GridSpec g = a.Terrain.Grid;
        DatasetExtent ext = RecordKit.ExtentOf(a.Rr.Centre, a.Rr.Extent);
        WeatherMode wm = a.Request.Weather;
        DatasetSummary summary = Datasets.SummariseDatasets(datasets, new SummaryInput
        {
            ScenarioId = a.ScenarioId,
            ScenarioName = a.ScenarioName,
            Seed = a.Options.Seed,
            BuiltAt = a.BuiltAt,
            BuildDurationMs = Math.Max(0, a.BuiltAt - a.StartedAt),
            Model = new DatasetModelSummary
            {
                Nx = g.Nx,
                Ny = g.Ny,
                Cells = g.Nx * g.Ny,
                CellSizeM = g.CellSize,
                ExtentM = a.Rr.Extent,
                HiResCellM = a.HiRes.Grid.CellSize,
                HiResNx = a.HiRes.Grid.Nx,
                HiResNy = a.HiRes.Grid.Ny,
                AtmosCellM = a.Options.AtmosCellSize,
                AtmosLevels = a.Options.AtmosLevels,
                Tier = a.Options.Tier is { } tier ? Wire<TierRequest>.Name(tier) : null,
                DurationS = a.DurationS,
                StartTime = a.StartTime,
            },
            Warnings = a.AllWarnings,
            Reproduce = new DatasetReproduce
            {
                ScenarioId = a.ScenarioId,
                Seed = a.Options.Seed,
                Centre = new DatasetCentre { Lat = a.Rr.Centre.Lat, Lon = a.Rr.Centre.Lon },
                Bbox = (ext.West, ext.South, ext.East, ext.North),
                ExtentM = a.Rr.Extent,
                CellSizeM = g.CellSize,
                StartTime = a.StartTime,
                DurationS = a.DurationS,
                WeatherMode = wm switch
                {
                    WeatherMode.Preset p => $"preset:{p.PresetId}",
                    WeatherMode.Replay r => $"replay:{r.ReplayId}",
                    _ => wm.Kind,
                },
                DemoSiteId = a.Rr.DemoSiteId,
                Online = a.Request.Online,
            },
            WorkingMemory = a.WorkingMemory,
        });
        return new AssembledDatasets { Datasets = datasets, Summary = summary };
    }

    /// <summary>The scenario with one record added or replaced and the summary totalled again (a shallow copy).</summary>
    public static ScenarioData WithRecord(ScenarioData s, DatasetRecord record)
    {
        DatasetRecord[] datasets = Datasets.UpsertDataset(s.Datasets, record);
        ScenarioData copy = s.Copy();
        copy.Datasets = datasets;
        if (s.DatasetSummary != null) copy.DatasetSummary = Datasets.Resummarise(s.DatasetSummary, datasets);
        return copy;
    }
}
