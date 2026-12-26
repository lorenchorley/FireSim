// src/scenario/estimate.ts: the data a scenario is planned to use, before anything is downloaded (for the Setup screen).
// Sizes are never invented: bundled and packed items are exact, the rest are measured typical sizes with their basis.
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed record TypicalSize(double Low, double Mid, double High, string Basis);

/// <summary>Measured typical sizes (bytes) of the downloads whose size depends on the place.</summary>
public static class Typical
{
    public static readonly TypicalSize TerrariumTile = new(40_000, 112_000, 150_000, "zoom-14 tiles measured on a live build at Bilpin on 2026-09-30 (16 tiles, 1.80 MB, 112 kB each); flat or sea tiles are smaller");
    /// <summary>Forecast response (42 hourly variables incl. pressure levels).</summary>
    public static readonly TypicalSize Forecast = new(60_000, 77_000, 95_000, "best_match forecast responses: 76.8 kB for Katoomba (2026-09-27), 76.9 kB for Bilpin (2026-09-30)");
    /// <summary>Share of a forecast response taken by the pressure-level variables.</summary>
    public static readonly TypicalSize UpperAirShare = new(0.4, 0.476, 0.5, "pressure-level variables are 20 of the 42 hourly variables (the built records split the download by variables)");
    public static readonly TypicalSize Daily365 = new(9_000, 10_400, 14_000, "365-day daily archive response for Katoomba, 10.4 kB (tests/fixtures/live, 2026-09-27)");
    /// <summary>Ten years of daily rain.</summary>
    public static readonly TypicalSize AnnualRainfall10y = new(60_000, 100_000, 130_000, "the 365-day history and the 10-year rain request measured 111.6 kB together at Bilpin (2026-09-30)");
    /// <summary>An hourly series for a past day.</summary>
    public static readonly TypicalSize PastHourly = new(8_000, 24_000, 90_000, "bundled replays: 8.7 kB (ERA5, 72 h) to 23.8 kB (IFS, 96 h); a longer window with pressure levels is larger");
    /// <summary>Remote canopy (COG range reads), per km².</summary>
    public static readonly TypicalSize CanopyPerKm2 = new(1_500_000, 4_000_000, 8_000_000, "a 600 m window at Katoomba read 2.2 MB in 158 range requests (data/canopy.ts COG_BLOCKS note); not measured on a whole domain");
    /// <summary>Live vegetation polygons are whole: factor on the bundled bytes per km².</summary>
    public static readonly TypicalSize VectorUnclipped = new(1, 1.3, 2, "live queries return whole polygons; Bilpin measured 957 kB for 44 km² queried (22 kB per km², 2026-09-30)");
}

/// <summary>What the planner knows about the device (tests pass their own).</summary>
public sealed class PlanFacts
{
    public BundleManifest? Manifest { get; set; }
    /// <summary>Area packs that cover the domain (smallest first).</summary>
    public required IReadOnlyList<AreaPackMeta> Packs { get; set; }
    public required IReadOnlySet<string> CachedKeys { get; set; }
    /// <summary>Some stored Open-Meteo response exists.</summary>
    public required bool StoredWeather { get; set; }
}

public sealed class PlanSummary
{
    public required double NetworkLowBytes { get; set; }
    public required double NetworkMidBytes { get; set; }
    public required double NetworkHighBytes { get; set; }
    public required double OnDeviceBytes { get; set; }
    public required bool OfflineOk { get; set; }
    public required List<string> NotOffline { get; set; }
}

public sealed class EstimateOptions
{
    public IKV? Kv { get; set; }
    public BundleManifest? Manifest { get; set; }
    /// <summary>The manifest given (null included) is used instead of reading it.</summary>
    public bool NoManifest { get; set; }
    public CancellationToken Signal { get; set; }
}

public static class Estimate
{
    const string ContextBasisText = "bytes per km² measured on a live build at Bilpin (semi-rural, 2026-09-30); bush areas have less, towns several times more";

    /// <summary>Raw ArcGIS JSON bytes per km² of the queried square, per places layer.</summary>
    public static readonly IReadOnlyDictionary<string, TypicalSize> ContextPerKm2 = new Dictionary<string, TypicalSize>(StringComparer.Ordinal)
    {
        ["roads"] = new(300, 2_200, 15_000, ContextBasisText),
        ["fire-trails"] = new(50, 370, 3_000, ContextBasisText),
        ["homes"] = new(20, 340, 20_000, ContextBasisText),
        ["zones"] = new(0, 4_600, 25_000, ContextBasisText),
        ["place-names"] = new(100, 630, 3_000, ContextBasisText),
    };

    sealed record PerKm2Stats(double Low, double Mid, double High, int Sites, string? From, string? To);

    /// <summary>Bytes per km² of one bundled file over the demo sites that have it.</summary>
    static PerKm2Stats? PerKm2(BundleManifest? m, string file)
    {
        if (m == null) return null;
        double side = ScenarioParams.DemoExtentM / 1000;
        double km2 = side * side;
        List<BundleFile> files = [.. m.Sites.Values.Select(s => s.Files.GetValueOrDefault(file)).Where(f => f != null && f.Bytes > 0).Select(f => f!)];
        List<double> xs = [.. files.Select(f => f.Bytes / km2).Order()];
        if (xs.Count == 0) return null;
        List<string> dates = [.. files.Select(f => f.CapturedOn).Where(d => d != null).Select(d => d!).Order(StringComparer.Ordinal)];
        return new PerKm2Stats(xs[0], xs[xs.Count / 2], xs[^1], xs.Count, dates.Count > 0 ? dates[0] : null, dates.Count > 0 ? dates[^1] : null);
    }

    // ---- Planning

    sealed record PlanSpec
    {
        public required string Id { get; init; }
        public required DatasetRole Role { get; init; }
        public required string Title { get; init; }
        public required string What { get; init; }
        public required string Why { get; init; }
        public required DatasetLink Provider { get; init; }
        public required DatasetLink Licence { get; init; }
        public required string Attribution { get; init; }
        public required DatasetKind Kind { get; init; }
        public string Format { get; init; } = "";
        public DatasetStatus Status { get; init; }
        public DatasetOrigin Origin { get; init; }
        public string? OriginDetail { get; init; }
        public string? FallbackReason { get; init; }
        public double Low { get; init; }
        public double Mid { get; init; }
        public double High { get; init; }
        /// <summary>What would come over the network (mid estimate).</summary>
        public double Network { get; init; }
        public double Requests { get; init; }
        public string Basis { get; init; } = "";
        public bool OfflineOk { get; init; }
        public string OfflineNote { get; init; } = "";
        public bool OnDevice { get; init; }
        public double? Coverage { get; init; }
        public string? FilledBy { get; init; }
    }

    static DatasetRecord Planned(PlanSpec p, LatLon centre, double extentM)
    {
        bool cachedLike = p.Origin is DatasetOrigin.Cache or DatasetOrigin.AreaPack;
        var plan = new DatasetPlan
        {
            Basis = p.Basis,
            LowBytes = FsConv.Round(p.Low),
            HighBytes = FsConv.Round(p.High),
            LikelyOrigin = p.Origin,
            OfflineOk = p.OfflineOk,
            OfflineNote = p.OfflineNote,
            NetworkBytes = FsConv.Round(p.Network),
            OnDevice = p.OnDevice,
        };
        return new DatasetRecord
        {
            Id = p.Id,
            Role = p.Role,
            Title = p.Title,
            What = p.What,
            Why = p.Why,
            Provider = p.Provider,
            Licence = p.Licence,
            Attribution = p.Attribution,
            Format = p.Format,
            Kind = p.Kind,
            Status = p.Status,
            Origin = p.Origin,
            OriginDetail = string.IsNullOrEmpty(p.OriginDetail) ? null : p.OriginDetail,
            FallbackReason = string.IsNullOrEmpty(p.FallbackReason) ? null : p.FallbackReason,
            Vintage = new DatasetVintage { RetrievedAt = 0, RetrievedBasis = RetrievedBasis.Unknown },
            Extent = RecordKit.ExtentOf(centre, extentM),
            Coverage = new DatasetCoverage { Fraction = p.Coverage ?? (p.Status == DatasetStatus.Unavailable ? 0 : 1), FilledBy = string.IsNullOrEmpty(p.FilledBy) ? null : p.FilledBy },
            Sizes = new DatasetSizes
            {
                TransferredBytes = FsConv.Round(p.Mid),
                NetworkBytes = FsConv.Round(p.Network),
                CachedBytes = cachedLike ? FsConv.Round(p.Mid) : 0,
                Requests = FsConv.ToInt32(p.Requests),
                Estimate = true,
            },
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = $"Planned before download: {p.Basis}." },
            Plan = plan,
            Endpoints = [],
            SourceServices = [],
            Stats = [],
            Warnings = [],
            Limitations = [],
        };
    }

    static PlanSpec Exact(PlanSpec p, double bytes) => p with { Low = bytes, Mid = bytes, High = bytes };

    /// <summary>
    /// The planned data sets of a request (pure, given the device facts). Offline requests plan no network bytes: what is
    /// not on the device is planned as the substitute the builder will use.
    /// </summary>
    public static DatasetRecord[] PlanScenarioData(ScenarioRequest req, PlanFacts facts)
    {
        ResolvedRequest rr = Build.ResolveRequest(req);
        LatLon centre = rr.Centre;
        double extentM = rr.Extent;
        bool online = req.Online;
        var cov = Layers.DemoCoverage(centre, extentM, rr.DemoSiteId);
        string? site = cov.Full.Count > 0 ? cov.Full[0] : null;
        BundleManifest? m = facts.Manifest;
        Dictionary<string, BundleFile>? siteFiles = site != null && m != null && m.Sites.TryGetValue(site, out BundleSite? bs) ? bs.Files : null;
        double? FileBytes(string name) => siteFiles != null && siteFiles.TryGetValue(name, out BundleFile? f) ? f.Bytes : null;
        AreaPackMeta? Pack(string item) => facts.Packs.FirstOrDefault(p => p.ItemNames.Contains(item));
        static double PackBytes(AreaPackMeta p, string item) => p.ItemBytes != null && p.ItemBytes.TryGetValue(item, out double b) ? b : 0;
        double km2 = extentM / 1000 * (extentM / 1000);
        var o = new List<DatasetRecord>();
        void Add(PlanSpec p) => o.Add(Planned(p, centre, extentM));
        string siteNote = site != null ? $"bundled demo site '{site}'" : "";
        static string NoSignal(string what) => $"Not available with no signal: {what}.";
        static string F(double bytes) => Datasets.FormatBytes(bytes);

        // ---- terrain
        {
            PlanSpec Base(DatasetLink provider, DatasetLink licence, string attribution) => new()
            {
                Id = "terrain", Role = DatasetRole.Terrain, Title = "Ground height", What = "Height of the ground on a 10 m grid.", Why = "Slope and aspect for fire spread, wind and sun.", Kind = DatasetKind.Raster,
                Provider = provider, Licence = licence, Attribution = attribution,
            };
            double? dem = FileBytes("dem5m.png");
            AreaPackMeta? p = Pack("dem10");
            if (site != null && dem is { } png)
            {
                double b = png + (FileBytes("dem5m.json") ?? 0);
                Add(Exact(Base(Providers.Spatial, Licences.CcBy, Attribution.Spatial), b) with { Format = "PNG (Terrarium encoding), bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = siteNote, Network = 0, Requests = 2, Basis = "exact size of the bundled files", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
            }
            else if (p != null)
            {
                Add(Exact(Base(Providers.AwsTerrain, Licences.PublicDomain, Attribution.Terrarium), PackBytes(p, "dem10")) with { Format = "Float32 grid in an area pack", Status = DatasetStatus.Used, Origin = DatasetOrigin.AreaPack, OriginDetail = $"area pack '{p.Name}'", Network = 0, Requests = 1, Basis = "size of the stored pack item", OfflineOk = true, OfflineNote = "Saved on this device.", OnDevice = true });
            }
            else
            {
                List<TerrariumTile> tiles = TerrainTiles.ElevationTilesFor(new ElevationRequest { Centre = centre, Extent = extentM, CellSize = ScenarioParams.HiResCellM });
                var packTiles = new HashSet<string>(facts.Packs.SelectMany(pk => pk.ItemNames.Where(n => n.StartsWith("terrarium/", StringComparison.Ordinal))), StringComparer.Ordinal);
                int stored = tiles.Count(t => facts.CachedKeys.Contains(t.Key) || packTiles.Contains(t.Key));
                int missing = tiles.Count - stored;
                TypicalSize t = Typical.TerrariumTile;
                bool all = missing == 0;
                if (!online && !all)
                {
                    Add(Base(Providers.App, Licences.App, Attribution.App) with { Format = "Generated", Status = DatasetStatus.Fallback, Origin = DatasetOrigin.Synthetic, FallbackReason = $"Offline and {missing} of {tiles.Count} terrain tiles are not stored: made-up terrain would be used.", Basis = $"{tiles.Count} zoom-14 tiles needed, {stored} stored", OfflineOk = false, OfflineNote = NoSignal("the terrain tiles for this place are not stored"), OnDevice = stored > 0, Coverage = 0, FilledBy = "synthetic terrain" });
                }
                else
                {
                    Add(Base(Providers.AwsTerrain, Licences.PublicDomain, Attribution.Terrarium) with
                    {
                        Format = "Terrarium PNG tiles, zoom 14",
                        Status = DatasetStatus.Used,
                        Origin = all ? DatasetOrigin.Cache : DatasetOrigin.Live,
                        OriginDetail = all ? "stored tiles" : null,
                        Low = stored * t.Low + missing * t.Low,
                        Mid = tiles.Count * t.Mid,
                        High = tiles.Count * t.High,
                        Network = missing * t.Mid,
                        Requests = tiles.Count,
                        Basis = $"{tiles.Count} zoom-14 tiles ({stored} already stored) x {F(t.Mid)} typical; {t.Basis}",
                        OfflineOk = all,
                        OfflineNote = all ? "Every tile is stored on this device." : NoSignal($"{missing} tiles have to be downloaded"),
                        OnDevice = stored > 0,
                    });
                }
            }
        }

        // ---- imagery (display only; demo sites only)
        {
            var b = new PlanSpec { Id = "imagery", Role = DatasetRole.Imagery, Title = "Aerial photo", What = "Aerial photographs draped over the ground.", Why = "Display only: helps you recognise the place.", Provider = Providers.Spatial, Licence = Licences.CcBy, Attribution = Attribution.Imagery, Kind = DatasetKind.Raster };
            double? jpg = FileBytes("imagery.jpg");
            if (site != null && jpg is { } photo) Add(Exact(b, photo + (FileBytes("imagery.json") ?? 0)) with { Format = "JPEG, bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = siteNote, Network = 0, Requests = 2, Basis = "exact size of the bundled files", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
            else Add(b with { Format = "-", Status = DatasetStatus.Unavailable, Origin = DatasetOrigin.None, FallbackReason = "Photos are bundled for the demo sites only; this place shows height colours instead.", Basis = "no photo is downloaded for other places", OfflineOk = true, OfflineNote = "Nothing to download.", OnDevice = false });
        }

        // ---- canopy
        {
            var b = new PlanSpec { Id = "canopy-height", Role = DatasetRole.Canopy, Title = "Tree canopy height", What = "Tree height and cover from the Meta and WRI canopy height maps.", Why = "Wind reduction under the trees, ember lofting and crown fire.", Provider = Providers.Meta, Licence = Licences.CcBy, Attribution = Attribution.Meta, Kind = DatasetKind.Raster };
            double? png = FileBytes("canopy.png");
            AreaPackMeta? p = Pack("canopy");
            if (site != null && png is { } image)
            {
                Add(Exact(b, image + (FileBytes("canopy.json") ?? 0)) with { Format = "PNG, bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = siteNote, Network = 0, Requests = 2, Basis = "exact size of the bundled files", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
            }
            else if (p != null)
            {
                Add(Exact(b, PackBytes(p, "canopy")) with { Format = "Float32 grids in an area pack", Status = DatasetStatus.Used, Origin = DatasetOrigin.AreaPack, OriginDetail = $"area pack '{p.Name}'", Network = 0, Requests = 1, Basis = "size of the stored pack item", OfflineOk = true, OfflineNote = "Saved on this device.", OnDevice = true });
            }
            else if (online && extentM <= Canopy.MaxRemoteCanopyExtent)
            {
                TypicalSize t = Typical.CanopyPerKm2;
                Add(b with { Format = "Cloud-optimised GeoTIFF range reads", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Low = t.Low * km2, Mid = t.Mid * km2, High = t.High * km2, Network = t.Mid * km2, Requests = FsConv.Round(160 * (km2 / 0.36)), Basis = $"{Js.Fixed(km2, 1)} km² x {F(t.Mid)} per km²; {t.Basis}", OfflineOk = false, OfflineNote = NoSignal("the canopy map is read from the internet"), OnDevice = false });
            }
            else
            {
                Add(b with { Format = "-", Status = DatasetStatus.Fallback, Origin = DatasetOrigin.None, FallbackReason = online ? $"The canopy map is only read over the network for areas of {Js.Str(Canopy.MaxRemoteCanopyExtent / 1000)} km or less; typical tree heights for each vegetation type are used." : "Offline and not bundled here: typical tree heights for each vegetation type are used.", Basis = "not downloaded for this area", OfflineOk = true, OfflineNote = "Nothing to download (type defaults).", OnDevice = false, Coverage = 0, FilledBy = "type-default canopy heights" });
            }
        }

        // ---- vegetation, fire history (ArcGIS)
        void Vector(string path, string file, string packItem, PlanSpec b, string fallbackText)
        {
            double? bundled = FileBytes(file);
            AreaPackMeta? p = Pack(packItem);
            double[] bbox = Layers.DomainBBox(centre, extentM);
            string prefix = $"arcgis/{path}/{string.Join(",", bbox.Select(Js.Str))}/";
            bool cached = facts.CachedKeys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
            if (site != null && bundled is { } size)
            {
                Add(Exact(b, size) with { Format = "GeoJSON, bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = siteNote, Network = 0, Requests = 1, Basis = "exact size of the bundled file", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
            }
            else if (p != null)
            {
                Add(Exact(b, PackBytes(p, packItem)) with { Format = "GeoJSON in an area pack", Status = DatasetStatus.Used, Origin = DatasetOrigin.AreaPack, OriginDetail = $"area pack '{p.Name}'", Network = 0, Requests = 1, Basis = "size of the stored pack item", OfflineOk = true, OfflineNote = "Saved on this device.", OnDevice = true });
            }
            else
            {
                PerKm2Stats? k = PerKm2(m, file);
                double side = (extentM + 2 * ScenarioParams.QueryMarginM) / 1000;
                double qKm2 = side * side;
                TypicalSize u = Typical.VectorUnclipped;
                PlanSpec r = b with { Low = k != null ? k.Low * qKm2 * u.Low : 0, Mid = k != null ? k.Mid * qKm2 * u.Mid : 0, High = k != null ? k.High * qKm2 * u.High : 0 };
                string basis = k != null
                    ? $"{Js.Fixed(qKm2, 0)} km² queried x {F(k.Mid)} per km² (median of the {k.Sites} bundled demo areas, {F(k.Low)} to {F(k.High)} per km², same queries, fetched {(k.From != null && k.To != null ? (k.From == k.To ? k.From : $"{k.From} to {k.To}") : "on several dates")}), x {Js.Str(u.Low)} to {Js.Str(u.High)} because {u.Basis}"
                    : "no bundled areas to compare with";
                if (cached) Add(r with { Format = "GeoJSON pages (stored copy)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Cache, OriginDetail = "stored copy", Network = 0, Requests = 1, Basis = basis, OfflineOk = true, OfflineNote = "A stored copy is on this device.", OnDevice = true });
                else if (online) Add(r with { Format = "GeoJSON pages (ArcGIS REST query)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Network = r.Mid, Requests = Math.Max(1, Math.Ceiling(r.Mid / 1_000_000)), Basis = basis, OfflineOk = false, OfflineNote = NoSignal("it is queried from the NSW service"), OnDevice = false });
                else Add(b with { Format = "-", Status = b.Id == "vegetation-svtm" ? DatasetStatus.Fallback : DatasetStatus.Unavailable, Origin = DatasetOrigin.None, FallbackReason = fallbackText, Basis = "offline and not stored", OfflineOk = true, OfflineNote = "The substitute needs no download.", OnDevice = false, Coverage = 0, FilledBy = b.Id == "vegetation-svtm" ? "vegetation inferred from terrain and canopy" : "steady-state fuel (no fire record)" });
            }
        }
        Vector(Layers.SvtmQueryPath, "vegetation.geojson", "vegetation",
            new PlanSpec { Id = "vegetation-svtm", Role = DatasetRole.Vegetation, Title = "Vegetation map", What = "The NSW State Vegetation Type Map (plant community polygons).", Why = "Chooses the fuel class of every cell.", Provider = Providers.Dccceew, Licence = Licences.CcBy, Attribution = Attribution.Svtm, Kind = DatasetKind.Vector },
            "Offline and not stored: the vegetation would be inferred from the terrain.");
        Vector(Layers.NpwsFireQueryPath, "fire-history.geojson", "fireHistory",
            new PlanSpec { Id = "fire-history", Role = DatasetRole.FireHistory, Title = "Fire history", What = "NPWS outlines of past bushfires and prescribed burns.", Why = "Time since fire sets how much fuel has built up.", Provider = Providers.Npws, Licence = Licences.CcBy, Attribution = Attribution.Npws, Kind = DatasetKind.Vector },
            "Offline and not stored: steady-state fuel would be assumed everywhere.");

        // ---- weather, upper air, drought
        {
            WeatherMode w = req.Weather;
            PlanSpec W(DatasetLink provider, DatasetLink licence, string attribution) => new() { Id = "weather", Role = DatasetRole.Weather, Title = "Weather", What = "Hourly temperature, humidity, wind, cloud and rain for the site.", Why = "Drives fuel moisture, fire spread and the mountain wind model.", Kind = DatasetKind.Timeseries, Provider = provider, Licence = licence, Attribution = attribution };
            PlanSpec D(DatasetLink provider, DatasetLink licence, string attribution) => new() { Id = "drought-history", Role = DatasetRole.Weather, Title = "Rainfall history and drought", What = "A year of daily rain and temperature, and the usual yearly rainfall.", Why = "Sets the drought factor and KBDI.", Kind = DatasetKind.Timeseries, Provider = provider, Licence = licence, Attribution = attribution };
            PlanSpec WApp() => W(Providers.App, Licences.App, Attribution.App);
            PlanSpec DApp() => D(Providers.App, Licences.App, Attribution.App);
            PlanSpec WOm() => W(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
            PlanSpec DOm() => D(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
            if (w.Kind == "preset")
            {
                Add(WApp() with { Format = "Generated", Status = DatasetStatus.Used, Origin = DatasetOrigin.Preset, Basis = "generated by the app", OfflineOk = true, OfflineNote = "Generated on the device.", OnDevice = true });
                Add(DApp() with { Format = "Generated", Status = DatasetStatus.Used, Origin = DatasetOrigin.Preset, Basis = "designed with the preset", OfflineOk = true, OfflineNote = "Generated on the device.", OnDevice = true });
            }
            else if (w.Kind == "manual" || req.BeltKit is { Length: > 0 })
            {
                Add(W(Providers.User, Licences.User, "Entered by the user") with { Format = "Your entries", Status = DatasetStatus.User, Origin = DatasetOrigin.User, Basis = "typed in", OfflineOk = true, OfflineNote = "Entered on the device.", OnDevice = true });
                Add(D(Providers.User, Licences.User, "Entered by the user") with { Format = "Your entries", Status = DatasetStatus.User, Origin = DatasetOrigin.User, Basis = "the drought factor you gave", OfflineOk = true, OfflineNote = "Entered on the device.", OnDevice = true });
            }
            else if (w is WeatherMode.Replay replay)
            {
                ReplayInfo? info = Replays.ReplayInfo(replay.ReplayId);
                double f = m != null && m.Replays.Files.TryGetValue($"{replay.ReplayId}.json", out BundleFile? hourly) ? hourly.Bytes : 0;
                double d = m != null && m.Replays.Files.TryGetValue($"{replay.ReplayId}-daily365.json", out BundleFile? daily) ? daily.Bytes : 0;
                Add(Exact(WOm(), f) with { Format = "JSON series, bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = $"bundled replay '{info?.Name ?? replay.ReplayId}'", Network = 0, Requests = 1, Basis = "exact size of the bundled file", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
                Add(Exact(DOm(), d) with { Format = "JSON series, bundled", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, Network = 0, Requests = 1, Basis = "exact size of the bundled file", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
            }
            else
            {
                bool past = w.Kind == "past";
                TypicalSize t = past ? Typical.PastHourly : Typical.Forecast;
                AreaPackMeta? packW = Pack("weather");
                if (!online)
                {
                    bool stored = packW != null || facts.StoredWeather;
                    if (stored)
                    {
                        PlanSpec s = packW != null ? Exact(WOm(), PackBytes(packW, "weather")) : WOm() with { Low = t.Low, Mid = t.Mid, High = t.High };
                        Add(s with { Format = "JSON series (stored)", Status = DatasetStatus.Used, Origin = packW != null ? DatasetOrigin.AreaPack : DatasetOrigin.Cache, OriginDetail = packW != null ? $"area pack '{packW.Name}'" : null, Network = 0, Requests = 1, Basis = packW != null ? "size of the stored pack item" : t.Basis, OfflineOk = true, OfflineNote = "A stored forecast may cover the time (checked when building; stale after 6 h).", OnDevice = true });
                    }
                    else
                    {
                        Add(WApp() with { Format = "Generated", Status = DatasetStatus.Fallback, Origin = DatasetOrigin.Preset, FallbackReason = "Offline with no stored weather: a designed weather day stands in.", Basis = "offline", OfflineOk = true, OfflineNote = "The preset needs no download.", OnDevice = false });
                    }
                    AreaPackMeta? packD = Pack("daily");
                    PlanSpec drought = packD != null ? Exact(DOm(), PackBytes(packD, "daily")) : DApp();
                    Add(drought with { Format = packD != null ? "JSON (area pack)" : "Defaults", Status = packD != null ? DatasetStatus.Used : DatasetStatus.Fallback, Origin = packD != null ? DatasetOrigin.AreaPack : DatasetOrigin.None, FallbackReason = packD != null ? null : "Offline: default drought values unless a stored rainfall history is found.", Network = 0, Requests = packD != null ? 1 : 0, Basis = packD != null ? "size of the stored pack item" : "offline", OfflineOk = true, OfflineNote = "No download.", OnDevice = packD != null });
                }
                else
                {
                    // The built records split one download between the weather and the upper air by variables; plan the same.
                    TypicalSize s = past ? new TypicalSize(0, 0, 0, "") : Typical.UpperAirShare;
                    Add(WOm() with { Format = "JSON (Open-Meteo)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Low = t.Low * (1 - s.High), Mid = t.Mid * (1 - s.Mid), High = t.High * 2 * (1 - s.Low), Network = t.Mid * (1 - s.Mid), Requests = 1, Basis = $"one {(past ? "historical" : "forecast")} request; {t.Basis}{(past ? "" : $"; {Js.Str(FsConv.Round((1 - s.Mid) * 100))} % of it is the surface weather ({s.Basis})")} (a second request if the first model fails)", OfflineOk = false, OfflineNote = NoSignal("the weather is downloaded"), OnDevice = false });
                    if (!past)
                        Add(new PlanSpec { Id = "upper-air", Role = DatasetRole.UpperAir, Title = "Upper-air profile", What = "Temperature, humidity and wind at pressure levels above the site.", Why = "Stability, the wind above the ridges and how high smoke rises.", Kind = DatasetKind.Timeseries, Provider = Providers.OpenMeteo, Licence = Licences.OpenMeteo, Attribution = Attribution.OpenMeteo, Format = "JSON (pressure-level variables of the weather download)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Low = t.Low * s.Low, Mid = t.Mid * s.Mid, High = t.High * 2 * s.High, Network = t.Mid * s.Mid, Requests = 0, Basis = $"part of the same download ({Js.Str(FsConv.Round(s.Mid * 100))} %); {s.Basis}", OfflineOk = false, OfflineNote = NoSignal("it comes with the weather download"), OnDevice = false });
                    TypicalSize a = Typical.AnnualRainfall10y;
                    TypicalSize d = Typical.Daily365;
                    bool rainKey = facts.CachedKeys.Any(k => k.StartsWith("annualRainfall/", StringComparison.Ordinal));
                    Add(DOm() with { Format = "JSON (Open-Meteo historical weather archive)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Low = d.Low, Mid = d.Mid + (rainKey ? 0 : a.Mid), High = d.High + a.High, Network = d.Mid + (rainKey ? 0 : a.Mid), Requests = rainKey ? 1 : 2, Basis = $"365 days of daily weather ({F(d.Mid)}; {d.Basis}){(rainKey ? "" : $" and 10 years of daily rain for the usual yearly rainfall ({a.Basis})")}", OfflineOk = false, OfflineNote = NoSignal("the rainfall history is downloaded"), OnDevice = rainKey });
                }
            }
        }

        // ---- roads, fire trails, homes, zones, names
        {
            double? ctxFile = FileBytes("context.json");
            BundleFile? cf = siteFiles?.GetValueOrDefault("context.json");
            // The bundled file is split by each layer's share of its JSON (the manifest's layerBytes), else by feature count.
            Dictionary<string, double>? lb = cf?.LayerBytes;
            double? Lb(string key) => lb != null && lb.TryGetValue(key, out double v) ? v : null;
            (string Id, string Title, double? Count, double? Bytes, bool Zoning)[] layers =
            [
                ("roads", "Roads and tracks", cf?.Roads, Lb("roads"), false),
                ("fire-trails", "Fire trails", cf?.FireTrails, Lb("fireTrails"), false),
                ("homes", "Homes (address points)", cf?.Homes, Lb("homes"), false),
                ("zones", "Residential and built-up zones", cf?.Zones, Lb("zones"), true),
                ("place-names", "Place names", cf?.Places, Lb("places"), false),
            ];
            bool byBytes = layers.All(l => l.Bytes != null);
            double total = layers.Aggregate(0.0, (a, l) => a + ((byBytes ? l.Bytes : l.Count) ?? 0));
            AreaPackMeta? packC = Pack("context");
            bool cached = facts.CachedKeys.Contains(NswContext.ContextCacheKey(NswContext.ContextQueryBBox(centre, extentM)));
            double side = (extentM + 2 * NswContext.ContextMarginM) / 1000;
            double qKm2 = side * side;
            foreach (var l in layers)
            {
                // Zoning is published by NSW Planning, the other four layers by Spatial Services.
                var common = new PlanSpec { Id = l.Id, Role = DatasetRole.Context, Title = l.Title, What = "NSW government map data (Spatial Services, NSW Planning).", Why = "Display only: helps you find your way and see what is at risk.", Provider = l.Zoning ? Providers.Planning : Providers.Spatial, Licence = Licences.CcBy, Attribution = l.Zoning ? Attribution.Planning : Attribution.Spatial, Kind = DatasetKind.Vector };
                TypicalSize t = ContextPerKm2[l.Id];
                double share = total > 0 ? ((byBytes ? l.Bytes : l.Count) ?? 0) / total : 1.0 / layers.Length;
                if (site != null && ctxFile is { } bundledFile)
                {
                    Add(Exact(common, FsConv.Round(bundledFile * share)) with { Format = "delta-coded JSON, bundled (one file for all five layers)", Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, OriginDetail = siteNote, Network = 0, Requests = l.Id == "roads" ? 1 : 0, Basis = $"share of the bundled context.json ({F(bundledFile)}) by {(byBytes ? "the size of each layer in it" : "feature count")}", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
                }
                else if (packC != null || cached)
                {
                    PlanSpec s = packC != null ? Exact(common, FsConv.Round(PackBytes(packC, "context") / layers.Length)) : common;
                    Add(s with { Format = "delta-coded JSON (stored)", Status = DatasetStatus.Used, Origin = packC != null ? DatasetOrigin.AreaPack : DatasetOrigin.Cache, Network = 0, Requests = 0, Basis = packC != null ? "share of the stored pack item" : "stored copy", OfflineOk = true, OfflineNote = "Saved on this device.", OnDevice = true });
                }
                else if (online)
                {
                    Add(common with { Format = "ArcGIS REST JSON", Status = DatasetStatus.Used, Origin = DatasetOrigin.Live, Low = t.Low * qKm2, Mid = t.Mid * qKm2, High = t.High * qKm2, Network = t.Mid * qKm2, Requests = 2, Basis = $"{Js.Fixed(qKm2, 0)} km² queried x {F(t.Mid)} per km²; {t.Basis}", OfflineOk = false, OfflineNote = NoSignal("queried from the NSW services"), OnDevice = false });
                }
                else
                {
                    Add(common with { Format = "-", Status = DatasetStatus.Unavailable, Origin = DatasetOrigin.None, FallbackReason = "Offline and not stored: the layer is left off the map.", Basis = "offline", OfflineOk = true, OfflineNote = "Display only; the run works without it.", OnDevice = false });
                }
            }
        }

        // ---- derived and bundle
        Add(new PlanSpec { Id = "fuel-derived", Role = DatasetRole.Fuel, Title = "Fuel map", What = "Fuel in every cell, worked out from the data above.", Why = "The direct input of the fire model.", Provider = Providers.App, Licence = new DatasetLink { Name = "Derived from the data sets it is built from" }, Attribution = Attribution.App, Format = "Computed", Kind = DatasetKind.Derived, Status = DatasetStatus.Used, Origin = DatasetOrigin.Derived, Basis = "computed on the device", OfflineOk = true, OfflineNote = "Computed on the device.", OnDevice = true });
        if (site != null && m != null && m.Sites.TryGetValue(site, out BundleSite? whole))
        {
            double b = whole.TotalBytes;
            Add(new PlanSpec { Id = "bundled-site", Role = DatasetRole.Bundle, Title = $"Bundled demo site: {DemoSites.All.FirstOrDefault(s => s.Id == site)?.Name ?? site}", What = "Files shipped inside the app for this demo site.", Why = "Lets you train with no signal.", Provider = Providers.App, Licence = new DatasetLink { Name = "Each file keeps the licence of its source" }, Attribution = Attribution.App, Format = "Files under public/demo", Kind = DatasetKind.Table, Status = DatasetStatus.Used, Origin = DatasetOrigin.Bundled, Low = b, Mid = 0, High = b, Basis = $"the whole bundle for the site is {F(b)}; its files are counted under each data set", OfflineOk = true, OfflineNote = "Shipped with the app.", OnDevice = true });
        }
        AreaPackMeta? usedPack = facts.Packs.FirstOrDefault(p => o.Any(r => r.Origin == DatasetOrigin.AreaPack && r.OriginDetail == $"area pack '{p.Name}'"));
        if (usedPack != null)
        {
            double b = usedPack.Bytes;
            Add(new PlanSpec { Id = "area-pack", Role = DatasetRole.Pack, Title = $"Saved area pack: {usedPack.Name}", What = "Data you saved on this device for use with no signal.", Why = "Real data instead of substitutes when offline.", Provider = Providers.App, Licence = new DatasetLink { Name = "Each item keeps the licence of its source" }, Attribution = Attribution.App, Format = "Items stored in the app database", Kind = DatasetKind.Table, Status = DatasetStatus.Used, Origin = DatasetOrigin.AreaPack, OriginDetail = $"saved {Datasets.LocalDay(usedPack.CreatedAt)}", Low = b, Mid = 0, High = b, Basis = $"the whole pack is {F(b)} ({usedPack.ItemNames.Length} items); its items are counted under each data set", OfflineOk = true, OfflineNote = "Saved on this device.", OnDevice = true });
        }
        return [.. o];
    }

    /// <summary>Totals of a plan: network range, what is on the device, and whether everything works offline.</summary>
    public static PlanSummary SummarisePlan(IReadOnlyList<DatasetRecord> records)
    {
        double lo = 0, mid = 0, hi = 0, dev = 0;
        var notOffline = new List<string>();
        foreach (DatasetRecord r in records)
        {
            DatasetPlan? p = r.Plan;
            if (p == null) continue;
            if (p.NetworkBytes > 0)
            {
                lo += p.LowBytes;
                mid += p.NetworkBytes;
                hi += p.HighBytes;
            }
            if (p.OnDevice || r.Origin == DatasetOrigin.Bundled) dev += r.Sizes.TransferredBytes;
            if (!p.OfflineOk) notOffline.Add(r.Title);
        }
        return new PlanSummary { NetworkLowBytes = lo, NetworkMidBytes = mid, NetworkHighBytes = hi, OnDeviceBytes = dev, OfflineOk = notOffline.Count == 0, NotOffline = notOffline };
    }

    /// <summary>
    /// Planned data sets of a request from the device's manifest, area packs and cache keys (no network). A store that
    /// cannot be read is treated as empty.
    /// </summary>
    public static async Task<DatasetRecord[]> EstimateScenarioData(ScenarioRequest req, EstimateOptions? o = null)
    {
        o ??= new EstimateOptions();
        IKV kv = o.Kv ?? Data.Cache.OpenCache();
        ResolvedRequest rr = Build.ResolveRequest(req);
        BundleManifest? manifest = o.Manifest;
        if (manifest == null && !o.NoManifest)
        {
            try { manifest = await BundleManifestExt.LoadBundleManifest(o.Signal); }
            catch (Exception e) when (e is not NotImplementedException) { }
        }
        List<AreaPackMeta> packs = [];
        try { packs = await Data.Cache.FindAreaPacks(rr.Centre, rr.Extent, kv); }
        catch (Exception e) when (e is not NotImplementedException) { }
        var cachedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (string prefix in (string[])["terrarium/14/", "arcgis/", "context/", "annualRainfall/"])
        {
            try
            {
                foreach (string k in await kv.Keys(prefix)) cachedKeys.Add(k);
            }
            catch (Exception e) when (e is not NotImplementedException) { }
        }
        bool storedWeather = false;
        try { storedWeather = (await kv.Keys("openmeteo/")).Count > 0; }
        catch (Exception e) when (e is not NotImplementedException) { }
        return PlanScenarioData(req, new PlanFacts { Manifest = manifest, Packs = packs, CachedKeys = cachedKeys, StoredWeather = storedWeather });
    }
}
