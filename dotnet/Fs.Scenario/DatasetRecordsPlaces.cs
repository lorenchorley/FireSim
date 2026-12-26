// src/scenario/datasetRecordsPlaces.ts: the data set records of the places layers, the fuel map, the user's input,
// the bundled files, the area packs and the fuel moisture at the start.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class PlacesInputs
{
    public required DatasetLedger Ledger { get; set; }
    public BundleManifest? Bundle { get; set; }
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required ContextResult Places { get; set; }
    public double? TimingMs { get; set; }
}

public sealed class FuelInputs
{
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required FuelMap Fuel { get; set; }
    /// <summary>The records of the input data sets, for the "worked out from" list and the status.</summary>
    public required IReadOnlyList<DatasetRecord> Inputs { get; set; }
    public double? TimingMs { get; set; }
}

public sealed class UserInputs
{
    public required double Now { get; set; }
    public required IReadOnlyList<ScenarioEdit> Edits { get; set; }
    public required IReadOnlyList<Ignition> Ignitions { get; set; }
    public required string WeatherKind { get; set; }
    /// <summary>Belt-kit readings entered in Setup.</summary>
    public required int BeltReadings { get; set; }
}

public sealed class BundleRecordInputs
{
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required IReadOnlyList<string> Sites { get; set; }
    public BundleManifest? Bundle { get; set; }
    public required DatasetLedger Ledger { get; set; }
    public string? ReplayId { get; set; }
    public double? ExtraReadBytes { get; set; }
}

public sealed class PackRecordInputs
{
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required IReadOnlyList<AreaPackMeta> Packs { get; set; }
    public required IReadOnlyList<string> Used { get; set; }
    public required DatasetLedger Ledger { get; set; }
}

public sealed class StartMoistureInputs
{
    public required float[] Moisture { get; set; }
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public double? Kbdi { get; set; }
    public double? DroughtFactor { get; set; }
    public required double CellSizeM { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
}

public static partial class DatasetRecordsPlaces
{
    static string N(double v) => Js.Str(v);

    enum LayerKey { Roads, FireTrails, Homes, Zones, Places }

    sealed record Layer(string Id, LayerKey Key, string Title, string What, string Why, string LayerId, string? Overlay, string Format, DatasetKind Kind, string[] Limits);

    static readonly Layer[] ContextLayerList =
    [
        new("roads", LayerKey.Roads, "Roads and tracks",
            "Road and track centre lines, each with a hierarchy class (highway to path) and a surface (sealed or unsealed).",
            "Drawn on the map so you can find your way, see where the fire could be reached or crossed, and worked into the \"distance to a road\" heat map. Display only: roads are not fire breaks in the fire model yet.",
            "roads", "roadAccess", "ArcGIS REST features, packed as delta-coded JSON (coordinates in 1e-5 degrees)", DatasetKind.Vector,
            ["Map data can be out of date: new roads and closed tracks may be missing or wrong.", "Being on the map does not mean a vehicle can use it: check trail classification and conditions locally."]),
        new("fire-trails", LayerKey.FireTrails, "Fire trails",
            "Access tracks the NSW Rural Fire Service classifies as fire trails.",
            "Highlighted so crews can see the routes the RFS maintains for firefighting access. Display only.",
            "fireTrails", null, "ArcGIS REST features, packed as delta-coded JSON", DatasetKind.Vector,
            ["Only trails the RFS has classified; other tracks are under roads.", "Trail condition, gates and closures are not in the data."]),
        new("homes", LayerKey.Homes, "Homes (address points)",
            "One point for every registered address, standing in for a home.",
            "Shows where people live relative to the fire and feeds the \"homes per hectare\" heat map. Display only: homes do not change the fire.",
            "homes", "homeDensity", "ArcGIS REST points, packed as delta-coded JSON", DatasetKind.Points,
            ["An address is not necessarily a building: sheds, vacant lots and holiday sites can be included, and a block of units shares one point.", "The data are a snapshot and do not show new houses or ones lost since."]),
        new("zones", LayerKey.Zones, "Residential and built-up zones",
            "Planning zones for residential, village, rural-residential, commercial, industrial and tourist land.",
            "Shaded on the map to show built-up land and where people are likely to be. Display only.",
            "zones", null, "ArcGIS REST polygons, packed as delta-coded JSON", DatasetKind.Vector,
            ["A planning zone says what land may be used for, not what is built on it.", "Only built-up zone types are kept; national park and rural zones are left out."]),
        new("place-names", LayerKey.Places, "Place names",
            "Suburb, town, village and locality names, and named features such as regions.",
            "Labels on the map so you can name where you are. Display only.",
            "placeNames", null, "ArcGIS REST points, packed as delta-coded JSON", DatasetKind.Points,
            ["Names are official gazetted names, which may differ from local usage."]),
    ];

    static ContextSource? SourceOf(ContextLayers? ctx, LayerKey key)
    {
        ContextSourceId id = key switch
        {
            LayerKey.Roads => ContextSourceId.Roads,
            LayerKey.FireTrails => ContextSourceId.FireTrails,
            LayerKey.Homes => ContextSourceId.Homes,
            LayerKey.Zones => ContextSourceId.Zones,
            _ => ContextSourceId.Places,
        };
        return ctx?.Sources.FirstOrDefault(s => s.Id == id);
    }

    static DatasetEndpoint UrlEndpoint(string url, string? note)
    {
        string? kept = string.IsNullOrEmpty(note) ? null : note;
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? u)
            ? new DatasetEndpoint { Host = u.Authority, Path = u.AbsolutePath, Note = kept }
            : new DatasetEndpoint { Host = "", Path = url, Note = kept };
    }

    static DatasetOrigin OriginOfContext(ContextOrigin? o) => o switch
    {
        ContextOrigin.Bundled => DatasetOrigin.Bundled,
        ContextOrigin.Live => DatasetOrigin.Live,
        ContextOrigin.Cache => DatasetOrigin.Cache,
        ContextOrigin.AreaPack => DatasetOrigin.AreaPack,
        _ => DatasetOrigin.None,
    };

    /// <summary>Share of each layer in the shared file, by the length of its JSON; in layer order.</summary>
    public static double[]? LayerShares(ContextFileV1? file)
    {
        if (file == null) return null;
        using JsonDocument doc = JsonDocument.Parse(ContextLayersExt.ToJson(file));
        JsonElement root = doc.RootElement;
        double Size(string name) => root.GetProperty(name).GetRawText().Length;
        double[] parts = [Size("roads"), Size("fireTrails"), Size("homes"), Size("zones"), Size("places")];
        double total = parts.Aggregate(0.0, (a, b) => a + b);
        if (total == 0) total = 1;
        return [.. parts.Select(p => p / total)];
    }

    public static DatasetRecord[] PlacesRecords(PlacesInputs i)
    {
        ContextResult places = i.Places;
        DatasetLedger ledger = i.Ledger;
        ContextLayers? ctx = places.Context;
        DatasetOrigin origin = OriginOfContext(places.Origin);
        // Figures for the model area only: the loaded map reaches a margin beyond it.
        ContextStatsResult? cs = ctx != null ? DatasetStats.ContextStats(ctx, i.ExtentM / 2) : null;
        double[]? shares = origin == DatasetOrigin.Live ? null : LayerShares(places.File);
        // What this build stored of the shared place file, split the same way.
        double[]? storeShares = LayerShares(places.File);
        LedgerTotals fileTotals = RecordKit.SumTotals(ledger, [Context.ContextFileTag]);
        ContextInfo info = places.Info;
        var failedIds = new HashSet<string>((info.Failed ?? []).Select(f => NswContext.ContextDatasetId[f]), StringComparer.Ordinal);
        var o = new List<DatasetRecord>();
        foreach (Layer layer in ContextLayerList)
        {
            int key = (int)layer.Key;
            ContextSource? src = SourceOf(ctx, layer.Key);
            LedgerTotals own = RecordKit.SumTotals(ledger, [layer.Id]);
            double share = shares?[key] ?? 0;
            // Bundled, pack or stored: the shared file is split by each layer's share; live: the layer's own requests.
            double bytes = origin == DatasetOrigin.Live ? own.Bytes : FsConv.Round(fileTotals.Bytes * share);
            // The layer's own network requests crossed the network whatever was used in the end.
            double net = own.NetworkBytes;
            double cached = origin is DatasetOrigin.Live or DatasetOrigin.Bundled ? 0 : FsConv.Round((fileTotals.CacheBytes + fileTotals.PackBytes) * share);
            bool missing = ctx == null || failedIds.Contains(layer.Id);
            List<DatasetStat> sourceStats = cs == null ? [] : layer.Key switch
            {
                LayerKey.Roads => cs.Roads,
                LayerKey.FireTrails => cs.FireTrails,
                LayerKey.Homes => cs.Homes,
                LayerKey.Zones => cs.Zones,
                _ => cs.Places,
            };
            // As loaded (the whole file) and inside the model area.
            int count = ctx == null ? 0 : layer.Key switch
            {
                LayerKey.Roads => ctx.Roads.Length,
                LayerKey.FireTrails => ctx.FireTrails.Length,
                LayerKey.Homes => ctx.Homes.Length >> 1,
                LayerKey.Zones => ctx.Zones.Length,
                _ => ctx.Places.Length,
            };
            int inside = cs == null ? 0 : layer.Key switch
            {
                LayerKey.Roads => cs.Facts.RoadCount,
                LayerKey.FireTrails => cs.Facts.FireTrailCount,
                LayerKey.Homes => cs.Facts.Homes,
                LayerKey.Zones => cs.Facts.ZoneCount,
                _ => cs.Facts.Places,
            };
            double memory = ctx == null ? 0 : layer.Key switch
            {
                LayerKey.Roads => ctx.Roads.Aggregate(0.0, (s, r) => s + r.Xy.Length * 4),
                LayerKey.FireTrails => ctx.FireTrails.Aggregate(0.0, (s, r) => s + r.Xy.Length * 4),
                LayerKey.Homes => ctx.Homes.Length * 4,
                LayerKey.Zones => ctx.Zones.Aggregate(0.0, (s, z) => s + z.Rings.Aggregate(0.0, (a, r) => a + r.Length * 4)),
                _ => 0,
            };
            // Zoning is published by NSW Planning, the other layers by Spatial Services.
            DatasetLink publisher = layer.Key == LayerKey.Zones ? Providers.Planning : Providers.Spatial;
            var record = new DatasetRecord
            {
                Id = layer.Id,
                Role = DatasetRole.Context,
                Title = layer.Title,
                What = layer.What,
                Why = layer.Why,
                Provider = src != null ? new DatasetLink { Name = src.Provider, Url = publisher.Url } : publisher,
                Licence = src != null ? new DatasetLink { Name = src.Licence, Url = Licences.CcBy.Url } : Licences.CcBy,
                Attribution = src?.Attribution ?? (layer.Key == LayerKey.Zones ? Attribution.Planning : Attribution.Spatial),
                Format = layer.Format,
                Kind = layer.Kind,
                Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
                Layer = new DatasetLayerLink { LayerId = layer.LayerId, Overlay = layer.Overlay },
                SourceServices = src != null ? [UrlEndpoint(src.Url, src.Layer)] : [],
                Endpoints = [],
                Status = DatasetStatus.Used,
                Origin = origin,
                Vintage = new DatasetVintage { RetrievedAt = 0, RetrievedBasis = RetrievedBasis.Unknown },
                Coverage = new DatasetCoverage { Fraction = 0 },
                Sizes = new DatasetSizes { TransferredBytes = 0, NetworkBytes = 0, CachedBytes = 0, Requests = 0 },
                Stats = [],
                Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "" },
                Warnings = [.. places.Warnings],
                Limitations = [.. layer.Limits],
            };
            o.Add(record);
            if (missing)
            {
                record.Status = DatasetStatus.Unavailable;
                record.Origin = DatasetOrigin.None;
                record.FallbackReason = places.Warnings.Count > 0 ? places.Warnings[0] : "This layer could not be loaded.";
                record.Vintage = RecordKit.VintageFor(DatasetOrigin.None, own, i.Now);
                record.Sizes = RecordKit.SizesOf(own, s => s.DurationMs = i.TimingMs);
                record.Endpoints = [.. RecordKit.EndpointsOf(ledger, [layer.Id])];
                record.Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Not loaded in this scenario." };
                continue;
            }
            string? fetched = src?.Fetched ?? ctx!.Fetched;
            bool partial = info.Partial == true;
            double? stored = info.CachedAt;
            record.Status = partial ? DatasetStatus.Partial : DatasetStatus.Used;
            record.OriginDetail = origin == DatasetOrigin.Bundled ? $"Bundled demo site '{info.SiteId ?? ""}'{(partial ? " (part of the area)" : "")}"
                : origin == DatasetOrigin.AreaPack ? $"Area pack '{info.PackName ?? ""}'"
                : origin == DatasetOrigin.Cache ? $"Stored copy from {RecordKit.Day(stored ?? 0)}"
                : "Live query of the NSW map services";
            record.FallbackReason = partial ? "The bundled map of the demo site ends before the edge of the area." : null;
            record.Vintage = RecordKit.VintageFor(origin, own, i.Now, new VintageOptions
            {
                CapturedOn = fetched,
                BundleCapturedOn = fetched,
                PackCreatedAt = origin == DatasetOrigin.Cache && stored is { } at && at != 0 ? at : null,
                CapturedNote = origin == DatasetOrigin.Live ? "Read from the live service; the services do not publish an update date." : $"Fetched from the service on {fetched ?? "an unknown date"}; not refreshed since.",
            });
            record.Crs = new DatasetCrs { Native = "EPSG:4326 (longitude and latitude), coordinates rounded to 1e-5 degrees (about 1 m)", ToModel = "Projected to metres east and north of the site centre (equirectangular)." };
            DatasetExtent e = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            record.Coverage = new DatasetCoverage
            {
                // The share of the model area inside the loaded box.
                Fraction = places.File != null ? RecordKit.BoxShare((e.West, e.South, e.East, e.North), places.File.Bbox) : partial ? 0.5 : 1,
                FilledBy = partial ? "nothing (the layer is left off the map there)" : null,
                Note = "Complete for the queried box unless flagged partial; an empty layer means the service has nothing there.",
            };
            bool points = layer.Kind == DatasetKind.Points;
            record.Native = new DatasetGridInfo
            {
                Points = points ? count : null,
                Features = points ? null : count,
                Note = inside != count ? $"{Datasets.FormatCount(count)} in the loaded map, which reaches a little beyond the model area." : null,
            };
            record.Model = new DatasetModelInfo
            {
                Resampling = DatasetResampling.None,
                Points = points ? inside : null,
                Features = points ? null : inside,
                Note = "Only what lies inside the model area; drawn as vectors, and the heat maps derived from them are on the fire grid.",
            };
            record.Sizes = RecordKit.SizesOf(own, s =>
            {
                s.TransferredBytes = bytes;
                s.NetworkBytes = net;
                s.CachedBytes = cached;
                // The shared file is one read: it is counted once, under the first layer.
                s.Requests = own.Requests + (origin != DatasetOrigin.Live && layer.Key == LayerKey.Roads ? fileTotals.Requests : 0);
                if (fileTotals.StoredBytes > 0 && storeShares != null) s.StoredOnDeviceBytes = FsConv.Round(fileTotals.StoredBytes * storeShares[key]);
                // Place names are plain objects, so their memory is not measured: left out, not 0.
                if (layer.Key != LayerKey.Places) s.MemoryBytes = memory;
                s.Features = count;
                if (i.TimingMs is { } took) s.DurationMs = took;
            });
            record.Endpoints = origin == DatasetOrigin.Live
                ? [.. RecordKit.EndpointsOf(ledger, [layer.Id])]
                : [origin == DatasetOrigin.Bundled
                    ? RecordKit.Endpoint("bundled", $"/demo/{info.SiteId ?? ""}/context.json", "shared place file")
                    : RecordKit.Endpoint(origin == DatasetOrigin.AreaPack ? "area-pack" : "cache", "/context", "shared place file (stored copy)")];
            record.Stats = count == 0 && layer.Key == LayerKey.Zones
                ? [.. sourceStats, DatasetStats.TextStat("Note", "No built-up zones here", "Only residential, village, rural-residential, commercial, industrial and tourist zones are kept; the service’s other zone types (rural, parks, water) are left out.")]
                : [.. sourceStats];
            record.Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Official NSW government map data, a snapshot as of the fetch date.", SpecRef = "docs/research/00-synthesis.md §11.7" };
            if (origin != DatasetOrigin.Live && fileTotals.Bytes != 0)
                record.Parts = [new DatasetPart { Label = $"Share of the shared place file ({Datasets.FormatBytes(fileTotals.Bytes)})", Bytes = bytes, Origin = origin, Note = "The five place data sets are read from one file; its size is split by each layer’s share of the content." }];
        }
        return [.. o];
    }

    // ---- Derived fuel map

    static string? StatusWord(DatasetStatus s) => s switch
    {
        DatasetStatus.Fallback => "substitute",
        DatasetStatus.Unavailable => "not available",
        DatasetStatus.Partial => "partly real",
        _ => null,
    };

    /// <summary>What to say about an input of the fuel map: only data that were obtained are "real data".</summary>
    static string PartNote(DatasetRecord r)
    {
        if (r.Status == DatasetStatus.Used)
            return r.Origin is DatasetOrigin.Preset or DatasetOrigin.Synthetic ? "designed by the app, not real data" : r.Origin == DatasetOrigin.User ? "your values" : "real data";
        if (r.Status == DatasetStatus.User) return "your values";
        return r.FallbackReason ?? StatusWord(r.Status) ?? Wire<DatasetStatus>.Name(r.Status);
    }

    static DatasetSizes NoBytes() => new() { TransferredBytes = 0, NetworkBytes = 0, CachedBytes = 0, Requests = 0 };

    public static DatasetRecord FuelRecord(FuelInputs i)
    {
        StatsResult<FuelFacts> fs = DatasetStats.FuelStats(i.Fuel);
        GridSpec g = i.Fuel.Grid;
        string[] ids = ["terrain", "vegetation-svtm", "canopy-height", "fire-history", "drought-history"];
        List<DatasetRecord> ins = [.. i.Inputs.Where(r => ids.Contains(r.Id))];
        DatasetPart[] parts = [.. ins.Select(r => new DatasetPart { Label = r.Title, Origin = r.Origin, Note = PartNote(r) })];
        List<DatasetRecord> bad = [.. ins.Where(r => r.Status is DatasetStatus.Fallback or DatasetStatus.Unavailable or DatasetStatus.Partial)];
        // Only substitutes among the map inputs: the fuel is a substitute too.
        bool realMap = ins.Any(r => r.Id != "drought-history" && r.Status is DatasetStatus.Used or DatasetStatus.Partial);
        DatasetStatus status = bad.Count == 0 ? DatasetStatus.Used : realMap ? DatasetStatus.Partial : DatasetStatus.Fallback;
        double memory = RecordKit.OwnArrayBytes(i.Fuel) * RecordKit.Copies;
        DatasetSizes sizes = NoBytes();
        sizes.MemoryBytes = memory;
        sizes.DurationMs = i.TimingMs;
        return new DatasetRecord
        {
            Id = "fuel-derived",
            Role = DatasetRole.Fuel,
            Title = "Fuel map",
            What = "The fuel in every cell (fuel type and class, litter, near-surface, shrub and bark loads and hazard scores, canopy, grass curing), worked out by the app from the data sets above.",
            Why = "The direct input of the fire spread, fuel moisture and ember models.",
            Provider = Providers.App,
            Licence = new DatasetLink { Name = "Derived from the data sets it is built from (their licences apply)" },
            Attribution = $"FireSim, worked out from: {string.Join(", ", ins.Select(r => r.Title.ToLowerInvariant()))}",
            Endpoints = [],
            SourceServices = [],
            Format = "Typed arrays on the fire grid (about 20 Float32 and 6 Uint8 arrays plus flags)",
            Kind = DatasetKind.Derived,
            Status = status,
            Origin = DatasetOrigin.Derived,
            OriginDetail = "Computed on this device from the data sets it lists",
            FallbackReason = bad.Count > 0
                ? $"Built {(status == DatasetStatus.Fallback ? "only" : "partly")} from substitutes: {string.Join(", ", bad.Select(r => $"{r.Title.ToLowerInvariant()} ({StatusWord(r.Status) ?? Wire<DatasetStatus>.Name(r.Status)})"))}."
                : null,
            Vintage = new DatasetVintage { RetrievedAt = i.Now, RetrievedBasis = RetrievedBasis.Generated, VersionNote = "Fuel class and accumulation tables are compiled into the app (Olson curves per class, OFHAG hazard scores, Vesta Mk2 inputs)." },
            Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
            Coverage = new DatasetCoverage { Fraction = 1, Note = "Every cell has a value. How much of it comes from real data is shown for each data set it is worked out from, below." },
            Model = new DatasetModelInfo { ResolutionM = g.CellSize, Width = g.Nx, Height = g.Ny, Cells = (double)g.Nx * g.Ny, Resampling = DatasetResampling.None },
            Sizes = sizes,
            Stats = [.. fs.Stats, .. i.Fuel.Sources.Select(s => DatasetStats.TextStat("Source line", s))],
            Distribution = fs.Distribution,
            Layer = new DatasetLayerLink { Overlay = "fuelLoad", LayerId = "fuelLoad" },
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "Fuel loads and hazard scores come from published fuel tables and accumulation curves applied to the mapped vegetation and fire history; many class values are FireSim design choices marked [H] in the spec.", SpecRef = "docs/research/00-synthesis.md §4.5, §4.7" },
            Warnings = [],
            Limitations =
            [
                "Every error in the vegetation map, canopy height, fire history and drought state flows into the fuel map.",
                "Grass curing comes from a monthly table adjusted for height and drought, not from satellite curing.",
                "Fuel is a cell average: a fuel break or wet gully narrower than a cell is only flagged.",
                "Your fuel edits are applied to a copy during the run and listed under Your input.",
            ],
            Parts = parts,
        };
    }

    // ---- The user's own input

    /// <summary>What the user typed, marked or painted. Call it again after an edit to refresh the record.</summary>
    public static DatasetRecord UserEditsRecord(UserInputs u)
    {
        int fuel = u.Edits.Count(e => e is FuelEdit);
        int wind = u.Edits.Count(e => e is WindEdit);
        bool manual = u.WeatherKind is "manual" or "belt-kit";
        bool any = fuel + wind + u.Ignitions.Count > 0 || manual || u.BeltReadings > 0;
        DatasetSizes sizes = NoBytes();
        sizes.Records = u.Edits.Count + u.Ignitions.Count;
        return new DatasetRecord
        {
            Id = "user-edits",
            Role = DatasetRole.User,
            Title = "Your input",
            What = "Everything you typed, marked or painted: weather readings, ignitions, fuel and wind edits.",
            Why = "Your changes override the data: they are applied on top of the fuel map, the wind and the weather, and recorded so a run can be reproduced.",
            Provider = Providers.User,
            Licence = Licences.User,
            Attribution = "Entered by the user",
            Endpoints = [],
            SourceServices = [],
            Format = "Scenario edits (JSON)",
            Kind = DatasetKind.Table,
            Status = any ? DatasetStatus.User : DatasetStatus.Skipped,
            Origin = any ? DatasetOrigin.User : DatasetOrigin.None,
            Vintage = new DatasetVintage { RetrievedAt = u.Now, RetrievedBasis = RetrievedBasis.Generated },
            Coverage = new DatasetCoverage { Fraction = any ? 1 : 0 },
            Sizes = sizes,
            Stats =
            [
                DatasetStats.Stat("Fuel edits (paint, time since fire, hazard)", fuel, ""),
                DatasetStats.Stat("Wind edits (including from belt kit readings)", wind, ""),
                DatasetStats.Stat("Ignitions and spot fires you marked", u.Ignitions.Count, ""),
                DatasetStats.Stat("Belt weather kit readings", u.BeltReadings, ""),
                DatasetStats.TextStat("Weather", manual ? "typed or from a belt kit" : "not typed"),
            ],
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = "Whatever you entered is taken as true." },
            Warnings = [],
            Limitations = ["Edits are not checked against the data: a painted road or a typed drought factor is used as given."],
        };
    }

    // ---- Bundled package

    [GeneratedRegex(@"captured ([0-9]{4}-[0-9]{2}-[0-9]{2})")]
    private static partial Regex CapturedNote();

    /// <summary>The bundled demo-site files this scenario read, as one record.</summary>
    public static DatasetRecord? BundleRecord(BundleRecordInputs i)
    {
        List<string> sites = [.. i.Sites.Distinct(StringComparer.Ordinal).Where(s => i.Bundle != null && i.Bundle.Sites.ContainsKey(s))];
        if (sites.Count == 0 && string.IsNullOrEmpty(i.ReplayId)) return null;
        var parts = new List<DatasetPart>();
        double total = 0;
        string latest = "";
        foreach (string s in sites)
        {
            foreach (var (name, f) in i.Bundle!.Sites[s].Files)
            {
                parts.Add(new DatasetPart
                {
                    Label = $"{s}/{name}",
                    Bytes = f.Bytes,
                    Origin = DatasetOrigin.Bundled,
                    Note = string.IsNullOrEmpty(f.CapturedOn) ? null : $"captured {f.CapturedOn}",
                    Count = f.Count is { } c && c != 0 ? c : null,
                });
                total += f.Bytes;
                if (!string.IsNullOrEmpty(f.CapturedOn) && string.CompareOrdinal(f.CapturedOn, latest) > 0) latest = f.CapturedOn;
            }
        }
        // Demo-site files read for this scenario; the replay's weather files are listed on their own line.
        double read = Math.Max(0, FsConv.Round(i.ExtraReadBytes ?? 0));
        double replayRead = 0;
        foreach (LedgerEntry e in i.Ledger.Entries())
        {
            if (e.Source != LedgerSource.Bundled || !e.Ok) continue;
            if (e.Path.StartsWith("/demo/", StringComparison.Ordinal) && !e.Path.StartsWith("/demo/replays/", StringComparison.Ordinal)) read += e.Bytes;
            else if (e.Path.Contains("/replays/", StringComparison.Ordinal)) replayRead += e.Bytes;
        }
        double files = parts.Aggregate(0.0, (a, p) => a + (p.Count ?? 1));
        string earliest = parts.Aggregate("", (m, p) =>
        {
            Match match = CapturedNote().Match(p.Note ?? "");
            if (!match.Success) return m;
            string d = match.Groups[1].Value;
            return m.Length == 0 || string.CompareOrdinal(d, m) < 0 ? d : m;
        });
        var stats = new List<DatasetStat>
        {
            DatasetStats.TextStat("Whole bundle for the site" + (sites.Count > 1 ? "s" : ""), Datasets.FormatBytes(total)),
            DatasetStats.TextStat("Read for this scenario", Datasets.FormatBytes(read), "The sizes are counted under the data sets that read them, so they are not added again here."),
        };
        if (replayRead != 0) stats.Add(DatasetStats.TextStat("Replay weather files read", Datasets.FormatBytes(replayRead), "Counted under Weather and Rainfall history."));
        stats.Add(DatasetStats.Stat("Files", files, "", 0, files != parts.Count ? $"{parts.Count} entries; the terrain tiles are one entry" : null));
        return new DatasetRecord
        {
            Id = "bundled-site",
            Role = DatasetRole.Bundle,
            Title = $"Bundled demo site{(sites.Count > 1 ? "s" : "")}: {string.Join(", ", sites)}",
            What = "Terrain, aerial photo, canopy, vegetation, fire history and roads captured from the NSW services and shipped inside the app, so demo sites work with no signal.",
            Why = "Lets you train offline. The files were captured from the services before the app was built and are shipped as they were: they are never refreshed while you use the app.",
            Provider = Providers.App,
            Licence = new DatasetLink { Name = "Each file keeps the licence of the service it came from (CC BY 4.0, see the data sets)" },
            Attribution = Attribution.App,
            Endpoints = [],
            SourceServices = [],
            Format = "Files under public/demo (PNG, JPEG, GeoJSON, JSON)",
            Kind = DatasetKind.Table,
            Status = DatasetStatus.Used,
            Origin = DatasetOrigin.Bundled,
            OriginDetail = earliest.Length > 0 && latest.Length > 0 ? $"Files captured {(earliest == latest ? earliest : $"{earliest} to {latest}")} and shipped inside the app" : "Shipped inside the app",
            Vintage = new DatasetVintage
            {
                RetrievedAt = RecordKit.DateMs(latest),
                RetrievedBasis = latest.Length > 0 ? RetrievedBasis.BundleCapture : RetrievedBasis.Unknown,
                CapturedOn = latest.Length > 0 ? latest : null,
                CapturedNote = earliest.Length > 0 && earliest != latest ? $"Files were fetched on different days, from {earliest} to {latest}." : "The day the files were fetched from their services.",
            },
            Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
            Coverage = new DatasetCoverage { Fraction = 1 },
            Sizes = NoBytes(),
            Stats = [.. stats],
            // A package of data sets of different kinds: it takes the lower level of trust.
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "The files are copies of the services’ data at the capture date. How far to trust each one is shown on its own data set: the vegetation and canopy maps are predictions, the heights, photo, fire outlines and roads are records." },
            Warnings = [],
            Limitations = ["Bundled data are a snapshot: fires, roads and buildings since the capture date are not in them.", "The elevation model is a 5 m grid from a service whose copyright notice reads “DFSI 2019”, resampled to 10 m; the aerial photo is a mosaic of several years."],
            Parts = [.. parts],
        };
    }

    // ---- Saved area packs

    static readonly Dictionary<string, string> PackItemTitles = new(StringComparer.Ordinal)
    {
        ["dem10"] = "ground height (10 m)", ["canopy"] = "tree canopy", ["vegetation"] = "vegetation map", ["fireHistory"] = "fire history",
        ["weather"] = "weather forecast", ["daily"] = "rainfall history", ["context"] = "roads, homes and places",
    };

    /// <summary>The area pack(s) this scenario read, as one record; null when none was used.</summary>
    public static DatasetRecord? PackRecord(PackRecordInputs i)
    {
        List<AreaPackMeta> packs = [.. i.Packs.Where(p => i.Used.Contains(p.Name))];
        if (packs.Count == 0) return null;
        var parts = new List<DatasetPart>();
        var stats = new List<DatasetStat>();
        foreach (AreaPackMeta p in packs)
        {
            List<string> tiles = [.. p.ItemNames.Where(n => n.StartsWith("terrarium/", StringComparison.Ordinal))];
            List<string> other = [.. p.ItemNames.Where(n => !n.StartsWith("terrarium/", StringComparison.Ordinal))];
            foreach (string n in other)
                parts.Add(new DatasetPart { Label = $"{p.Name}: {PackItemTitles.GetValueOrDefault(n) ?? n}", Bytes = p.ItemBytes != null && p.ItemBytes.TryGetValue(n, out double size) ? size : null, Origin = DatasetOrigin.AreaPack });
            if (tiles.Count > 0)
                parts.Add(new DatasetPart { Label = $"{p.Name}: terrain tiles", Count = tiles.Count, Bytes = tiles.Aggregate(0.0, (a, n) => a + (p.ItemBytes?.GetValueOrDefault(n) ?? 0)), Origin = DatasetOrigin.AreaPack });
            stats.Add(DatasetStats.TextStat($"Pack '{p.Name}'", $"{Datasets.FormatBytes(p.Bytes)}, saved {RecordKit.Day(p.CreatedAt)}, {Js.Fixed(p.Extent / 1000, p.Extent % 1000 != 0 ? 1 : 0)} km square"));
            List<string> holds = [.. other.Select(n => PackItemTitles.GetValueOrDefault(n) ?? n)];
            if (tiles.Count > 0) holds.Add($"{tiles.Count} terrain tiles");
            string held = string.Join(", ", holds);
            stats.Add(DatasetStats.TextStat($"Pack '{p.Name}' holds", held.Length > 0 ? held : "nothing"));
        }
        double oldest = packs.Select(p => p.CreatedAt).Aggregate(Math.Min);
        LedgerTotals t = i.Ledger.Totals();
        stats.Add(DatasetStats.Stat("Read from packs for this scenario", t.PackBytes / 1000, "kB", 0));
        DatasetSizes sizes = NoBytes();
        sizes.StoredOnDeviceBytes = packs.Aggregate(0.0, (a, p) => a + p.Bytes);
        return new DatasetRecord
        {
            Id = "area-pack",
            Role = DatasetRole.Pack,
            Title = $"Saved area pack{(packs.Count > 1 ? "s" : "")}: {string.Join(", ", packs.Select(p => p.Name))}",
            What = "Data you downloaded earlier and saved on this device for use with no signal.",
            Why = "Lets the scenario be built offline from real data instead of substitutes.",
            Provider = Providers.App,
            Licence = new DatasetLink { Name = "Each item keeps the licence of the service it came from (see the data sets)" },
            Attribution = Attribution.App,
            Format = "Items stored in the app database (IndexedDB)",
            Kind = DatasetKind.Table,
            Status = DatasetStatus.Used,
            Origin = DatasetOrigin.AreaPack,
            OriginDetail = $"Saved {RecordKit.Day(oldest)}",
            Vintage = new DatasetVintage { RetrievedAt = oldest, RetrievedBasis = RetrievedBasis.StoredCopy, CapturedNote = "Each item is a copy of its service as it was on the day the pack was saved; it is not refreshed until you save the pack again." },
            Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
            Coverage = new DatasetCoverage { Fraction = 1 },
            Sizes = sizes,
            Stats = [.. stats],
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "Copies of the services’ data on the day the pack was saved. How far to trust each item is shown on its own data set (a forecast, a vegetation map and a canopy map are predictions, not records)." },
            Limitations = ["A saved pack ages: a forecast in it is stale after 6 hours, and fires, roads and homes since the save are not in it."],
            Parts = [.. parts],
            Endpoints = [],
            SourceServices = [],
            Warnings = [],
        };
    }

    // ---- Fuel moisture at the start

    /// <summary>Litter moisture at the start, from the first snapshot: the record is added after the build.</summary>
    public static DatasetRecord DescribeStartMoisture(StartMoistureInputs o)
    {
        StatsResult<MoistureFacts> ms = DatasetStats.MoistureStats(o.Moisture);
        var stats = new List<DatasetStat>(ms.Stats);
        if (o.Kbdi is { } kbdi) stats.Add(DatasetStats.Stat("Drought index used (KBDI)", kbdi, "", 0));
        if (o.DroughtFactor is { } df) stats.Add(DatasetStats.Stat("Drought factor used", df, "", 1));
        stats.Add(DatasetStats.TextStat("Median litter moisture", $"{DatasetStats.Num(ms.Facts.Median, 1)} %"));
        DatasetSizes sizes = NoBytes();
        sizes.MemoryBytes = (double)o.Nx * o.Ny * 4;
        return new DatasetRecord
        {
            Id = "fuel-moisture",
            Role = DatasetRole.Derived,
            Title = "Fuel moisture at the start",
            What = "How wet the dead leaf litter is in every cell at the start, spun up from a week of weather before it.",
            Why = "Wetter litter burns slowly or not at all; drier litter catches embers easily. It changes hour by hour with sun, shade, humidity and rain.",
            Provider = Providers.App,
            Licence = Licences.App,
            Attribution = Attribution.App,
            Endpoints = [],
            SourceServices = [],
            Format = "Float32 grid on the fire grid (percent of dry weight)",
            Kind = DatasetKind.Derived,
            Status = DatasetStatus.Used,
            Origin = DatasetOrigin.Derived,
            OriginDetail = "Computed in the simulation worker from the weather, terrain and fuel",
            Vintage = new DatasetVintage { RetrievedAt = o.Now, RetrievedBasis = RetrievedBasis.Generated },
            Extent = RecordKit.ExtentOf(o.Centre, o.ExtentM),
            Coverage = new DatasetCoverage { Fraction = 1 },
            Model = new DatasetModelInfo { ResolutionM = o.CellSizeM, Width = o.Nx, Height = o.Ny, Cells = (double)o.Nx * o.Ny, Resampling = DatasetResampling.None },
            Sizes = sizes,
            Stats = [.. stats],
            Layer = new DatasetLayerLink { Overlay = "moisture", LayerId = "moisture" },
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Calibrated, Note = "A dead-fuel moisture model with time lags, tuned to published Australian fuel-moisture studies.", SpecRef = "docs/research/04-fuel-moisture.md" },
            Warnings = [],
            Limitations = ["The model knows the weather at one point and the terrain: it cannot see a spring or a shaded patch it has no map of."],
        };
    }
}
