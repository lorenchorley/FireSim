// src/scenario/datasetRecords.ts: the data set records of the map data (terrain, photo, vegetation, canopy, fire history).
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Solver.Fuel;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario;

/// <summary>Wall times (ms) of the build steps.</summary>
public sealed class BuildTimings
{
    public double? Terrain { get; set; }
    public double? Imagery { get; set; }
    public double? Canopy { get; set; }
    public double? Vegetation { get; set; }
    public double? FireHistory { get; set; }
    public double? Weather { get; set; }
    public double? Drought { get; set; }
    public double? Fuel { get; set; }
    public double? Places { get; set; }
}

/// <summary>Build warnings each loader raised.</summary>
public sealed class BuildWarnings
{
    public required IReadOnlyList<string> Terrain { get; set; }
    public required IReadOnlyList<string> Canopy { get; set; }
    public required IReadOnlyList<string> Vegetation { get; set; }
    public required IReadOnlyList<string> FireHistory { get; set; }
    public required IReadOnlyList<string> Weather { get; set; }
    public required IReadOnlyList<string> Drought { get; set; }
}

/// <summary>Everything the map-data record builders read.</summary>
public class MapInputs
{
    public required DatasetLedger Ledger { get; set; }
    public BundleManifest? Bundle { get; set; }
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required double FireCellM { get; set; }
    public required bool Online { get; set; }
    public string? DemoSiteId { get; set; }
    public required Terrain Terrain { get; set; }
    public required HiResDem HiRes { get; set; }
    public required HiResResult Hi { get; set; }
    public float[]? LocalRelief { get; set; }
    public ImageryInfo? Imagery { get; set; }
    public required CanopyLayer Canopy { get; set; }
    public required VectorLayer Veg { get; set; }
    public required int VegPolygons { get; set; }
    public required VectorLayer Fh { get; set; }
    public ParsedFireHistory? ParsedHistory { get; set; }
    public required FuelMap Fuel { get; set; }
    public required IReadOnlyList<FireHistoryRecord> IncludedFires { get; set; }
    public required IReadOnlyList<FireHistoryRecord> ActiveFires { get; set; }
    /// <summary>ScenarioData.fuelHistory, for the memory figure.</summary>
    public object? FuelHistory { get; set; }
    public required BuildTimings Timings { get; set; }
    public required BuildWarnings Warnings { get; set; }
}

public static partial class DatasetRecords
{
    /// <summary>Resolution (m) of the SRTM heights behind the Terrarium tiles.</summary>
    public const double SrtmCellM = 30;

    /// <summary>What the sharpened cliffs of the 3-D view mean for the numbers.</summary>
    public const string TerrainDrawingNote = "Cliff faces are drawn steeper than the data so they read as rock walls. Fire, wind and slope numbers use the data as received.";

    const string TerrainWhy = "Gives every fire cell its slope and the direction it faces (fire runs much faster uphill), shelters and channels the wind, and decides which slopes the sun reaches.";

    [GeneratedRegex("Terrarium|SRTM|Terrain Tiles", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SrtmSource();

    [GeneratedRegex("NSW_5M_Elevation|Spatial Services", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpatialSource();

    /// <summary>Data set origin of a layer origin; a "network" answer served by a stored copy counts as cache.</summary>
    public static DatasetOrigin OriginOf(LayerOrigin o, DatasetLedger? ledger, IReadOnlyList<string> tags)
    {
        switch (o)
        {
            case LayerOrigin.Demo: return DatasetOrigin.Bundled;
            case LayerOrigin.Pack: return DatasetOrigin.AreaPack;
            case LayerOrigin.Cache: return DatasetOrigin.Cache;
            case LayerOrigin.None: return DatasetOrigin.None;
            default:
                LedgerTotals t = RecordKit.SumTotals(ledger, tags);
                return t.NewestNetworkAt == 0 && t.BySource.Cache + t.BySource.Stale > 0 ? DatasetOrigin.Cache : DatasetOrigin.Live;
        }
    }

    static string? CapturedOf(BundleManifest? m, string? siteId, string file) =>
        !string.IsNullOrEmpty(siteId) ? BundleManifestExt.BundleFile(m, siteId, file)?.CapturedOn : null;

    static double TerrariumPixelM(double latDeg, double z) => FsMath.Cos(latDeg * Math.PI / 180) * 2 * Math.PI * 6378137 / (256 * FsMath.Pow(2, z));

    static string N(double v) => Js.Str(v);

    static int? Features(JsonElement? geojson) =>
        geojson is { ValueKind: JsonValueKind.Object } g && g.TryGetProperty("features", out JsonElement f) && f.ValueKind == JsonValueKind.Array ? f.GetArrayLength() : null;

    static DatasetPart Part(string label, double? bytes = null, DatasetOrigin? origin = null, double? count = null) =>
        new() { Label = label, Bytes = bytes, Origin = origin, Count = count };

    // ---- Terrain

    public static DatasetRecord TerrainRecord(MapInputs i)
    {
        HiResResult hi = i.Hi;
        Terrain terrain = i.Terrain;
        DatasetLedger ledger = i.Ledger;
        TerrainInfo info = hi.Info;
        LedgerTotals t = RecordKit.SumTotals(ledger, [HiResTerrain.TerrainTag]);
        GridSpec g = terrain.Grid;
        double cells = (double)g.Nx * g.Ny;
        double b = FsConv.Round(g.CellSize / i.HiRes.Grid.CellSize);
        double hiCells = (double)i.HiRes.Grid.Nx * i.HiRes.Grid.Ny;
        StatsResult<TerrainFacts> st = DatasetStats.TerrainStats(terrain, new TerrainStatsOptions { LocalRelief = i.LocalRelief, SeaOrNoDataCells = info.Tiles?.SeaOrNoDataCells });
        double memory = (RecordKit.OwnArrayBytes(terrain) + RecordKit.TypedBytes(i.HiRes.Elevation)) * RecordKit.Copies;
        double durationMs = i.Timings.Terrain ?? info.DurationMs;
        // Heights of a pack saved from Terrarium tiles are the same 30 m SRTM data.
        bool srtm = hi.Origin == TerrainOrigin.Tiles || hi.Origin == TerrainOrigin.Pack && SrtmSource().IsMatch(info.PackSource ?? "");
        string hiNote = srtm ? $" It is smoothly interpolated from {N(SrtmCellM)} m satellite heights, so it shows the ground more smoothly but not in more detail." : "";
        var model = new DatasetModelInfo
        {
            ResolutionM = g.CellSize,
            Width = g.Nx,
            Height = g.Ny,
            Cells = cells,
            Resampling = DatasetResampling.BlockAverage,
            Note = $"A {N(i.HiRes.Grid.CellSize)} m grid ({i.HiRes.Grid.Nx} x {i.HiRes.Grid.Ny}) drives the 3-D view and is averaged {N(b)} x {N(b)} into each fire cell; slope, aspect and landforms are worked out on the fire grid.{hiNote} {TerrainDrawingNote}",
        };
        var stats = new List<DatasetStat>();
        var parts = new List<DatasetPart>();
        DatasetRecord Common(DatasetRecord r)
        {
            r.Layer = new DatasetLayerLink { Overlay = "elevation", LayerId = "elevation" };
            r.Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            r.Model = model;
            return r;
        }
        DatasetRecord rec;

        if (hi.Origin == TerrainOrigin.Lidar && info.Lidar != null)
        {
            DemoRasterMeta m = info.Lidar.Meta;
            string? site = hi.SiteId;
            string? cap = m.CapturedOn ?? CapturedOf(i.Bundle, site, "dem5m.png");
            parts.Add(Part("dem5m.png (height image)", info.Lidar.PngBytes, DatasetOrigin.Bundled));
            parts.Add(Part("dem5m.json (details)", info.Lidar.JsonBytes, DatasetOrigin.Bundled));
            stats.Add(DatasetStats.TextStat("Published resolution", m.CellSize == 10 ? "5 m posts, bundled at 10 m" : $"{N(m.CellSize)} m"));
            stats.Add(DatasetStats.TextStat("Bundled image", $"{N(m.N)} x {N(m.N)} pixels, {Datasets.FormatBytes(info.Lidar.PngBytes)}"));
            if (m.MinElevation is { } lo && m.MaxElevation is { } up) stats.Add(DatasetStats.TextStat("Range in the bundled image", $"{DatasetStats.Num(lo)} to {DatasetStats.Num(up)} m (whole 9 km square)"));
            stats.Add(DatasetStats.Stat("No-data pixels in the bundled image", m.NodataCount ?? 0, ""));
            rec = Common(new DatasetRecord
            {
                Id = "terrain",
                Role = DatasetRole.Terrain,
                Title = "Ground height",
                Why = TerrainWhy,
                What = $"A 5 m elevation model of New South Wales from NSW Spatial Services, bundled with the app for the demo site '{site ?? "undefined"}' and resampled to a {N(m.CellSize)} m grid.",
                Provider = Providers.Spatial,
                Licence = Licences.CcBy,
                Attribution = Attribution.Spatial,
                Format = $"PNG image, height stored in the red, green and blue channels (Terrarium encoding), {N(m.N)} x {N(m.N)} pixels",
                Kind = DatasetKind.Raster,
                Status = DatasetStatus.Used,
                Origin = DatasetOrigin.Bundled,
                OriginDetail = $"Bundled demo site '{site ?? "undefined"}'",
                Vintage = RecordKit.VintageFor(DatasetOrigin.Bundled, t, i.Now, new VintageOptions
                {
                    BundleCapturedOn = cap,
                    CapturedNote = $"The service's copyright notice reads '{info.Lidar.ServiceCopyright ?? "DFSI 2019"}'. Survey dates are not part of the bundled data.",
                }),
                Crs = new DatasetCrs { Native = "EPSG:3857 (Web Mercator), 5 m post spacing", ToModel = $"Resampled (bilinear) to a {N(m.CellSize)} m grid of metres east and north of the site centre (an equirectangular projection), then block-averaged to the fire grid." },
                Coverage = new DatasetCoverage { Fraction = 1 },
                // As published: 5 m posts. The bundled image is described in the stats and the format.
                Native = new DatasetGridInfo { ResolutionM = 5, Note = $"Published on a 5 m grid; the copy shipped with the app was resampled to {N(m.CellSize)} m ({N(m.N)} x {N(m.N)} pixels)." },
                Sizes = RecordKit.SizesOf(t, s => { s.DecodedBytes = m.N * m.N * 4; s.MemoryBytes = memory; s.DurationMs = durationMs; s.Tiles = 0; }),
                Evidence = new DatasetEvidence
                {
                    Level = EvidenceLevel.Measured,
                    Note = "Heights come from the NSW statewide 5 m elevation model. The service describes it as 'derived from stereo imagery' (not LiDAR), so under tall forest it can follow the treetops and understate how deep gullies are.",
                    SpecRef = "docs/research/08-data-sources-apis.md §3.5",
                },
                Limitations =
                [
                    "The NSW_5M_Elevation service describes its heights as 'derived from stereo imagery' (photogrammetry): they are not LiDAR bare-earth heights.",
                    $"Averaged into {N(g.CellSize)} m cells, so cliffs and narrow gullies are softened. The 'very steep ground inside cells' figures show how much is hidden.",
                    "Bundled at 10 m: the 5 m detail of the source is not in the app.",
                ],
                SourceServices = [RecordKit.Endpoint("maps.six.nsw.gov.au", "/arcgis/rest/services/public/NSW_5M_Elevation/ImageServer", "exportImage, F32 GeoTIFF in EPSG:3857")],
                Endpoints = [.. RecordKit.EndpointsOf(ledger, [HiResTerrain.TerrainTag])],
                Parts = [.. parts],
                Stats = [.. st.Stats, .. stats],
                Distribution = st.Distribution,
                Warnings = [],
            });
        }
        else if (hi.Origin == TerrainOrigin.Tiles && info.Tiles != null)
        {
            TilesInfo tl = info.Tiles;
            double px = TerrariumPixelM(i.Centre.Lat, tl.Zoom);
            int bundled = tl.Origins?.Bundled ?? 0;
            int packed = tl.Origins?.Pack ?? 0;
            int cached = (tl.Origins?.Cache ?? 0) + (tl.Origins?.Stale ?? 0);
            int live = tl.Origins?.Network ?? 0;
            DatasetOrigin origin = live > 0 ? DatasetOrigin.Live : cached > 0 ? DatasetOrigin.Cache : packed > 0 ? DatasetOrigin.AreaPack : DatasetOrigin.Bundled;
            if (bundled != 0) parts.Add(Part("Tiles bundled with the app", origin: DatasetOrigin.Bundled, count: bundled));
            if (packed != 0) parts.Add(Part("Tiles from a saved area pack", origin: DatasetOrigin.AreaPack, count: packed));
            if (cached != 0) parts.Add(Part("Tiles from stored copies", origin: DatasetOrigin.Cache, count: cached));
            if (live != 0) parts.Add(Part("Tiles downloaded now", origin: DatasetOrigin.Live, count: live));
            var limitations = new List<string>
            {
                "SRTM (radar, flown in February 2000) has about 30 m detail: it smooths gullies, ridges and cliffs, so slopes read gentler than the real ground.",
                "Radar heights can include some tree canopy.",
                "Tiles are cut at a fixed zoom: finer tiles add no new detail beyond the 30 m of the source.",
            };
            if (tl.DegradedFrom is { } from && from != 0) limitations.Add($"Zoom {from} tiles were wanted but not available, so the coarser zoom {tl.Zoom} was used.");
            double noDataShare = hiCells != 0 ? tl.SeaOrNoDataCells / hiCells : 0;
            string detail = string.Join(", ", new[]
            {
                bundled != 0 ? $"{bundled} tile{(bundled == 1 ? "" : "s")} bundled{(tl.Sites is { Count: > 0 } ? $" ({string.Join(", ", tl.Sites)})" : "")}" : "",
                packed != 0 ? $"{packed} from area pack{(tl.Packs is { Count: > 0 } ? $" '{string.Join("', '", tl.Packs)}'" : "")}" : "",
                cached != 0 ? $"{cached} from stored copies" : "",
                live != 0 ? $"{live} downloaded" : "",
            }.Where(x => x.Length > 0));
            var tileStats = new List<DatasetStat>(st.Stats) { DatasetStats.Stat("Tiles", tl.Tiles, "", 0, $"Zoom {tl.Zoom}") };
            if (tl.OldestCachedAt is { } oldest && oldest != 0) tileStats.Add(DatasetStats.TextStat("Oldest stored tile downloaded", RecordKit.Day(oldest)));
            rec = Common(new DatasetRecord
            {
                Id = "terrain",
                Role = DatasetRole.Terrain,
                Title = "Ground height",
                Why = TerrainWhy,
                What = "Satellite (SRTM, about 30 m) ground heights, cut into map tiles by Mapzen and hosted on AWS Open Data.",
                Provider = Providers.AwsTerrain,
                Licence = Licences.PublicDomain,
                Attribution = Attribution.Terrarium,
                Format = $"Terrarium PNG tiles, 256 x 256 pixels, zoom {tl.Zoom} (height = red x 256 + green + blue / 256 - 32768 m)",
                Kind = DatasetKind.Raster,
                Status = noDataShare > 0.02 ? DatasetStatus.Partial : DatasetStatus.Used,
                Origin = origin,
                OriginDetail = detail,
                Vintage = RecordKit.VintageFor(origin, t, i.Now, new VintageOptions
                {
                    CapturedNote = "SRTM flew in February 2000. The tiles carry no newer survey.",
                    BundleCapturedOn = origin == DatasetOrigin.Bundled ? CapturedOf(i.Bundle, tl.Sites is { Count: > 0 } ? tl.Sites[0] : null, "manifest.json") : null,
                }),
                Crs = new DatasetCrs
                {
                    Native = $"EPSG:3857 (Web Mercator) tiles, about {DatasetStats.Num(px, 1)} m per pixel at zoom {tl.Zoom}",
                    ToModel = $"Bilinear sampling of the tile mosaic onto the {N(i.HiRes.Grid.CellSize)} m local grid (metres east and north of the site centre), then block-averaged to the fire grid.",
                },
                Coverage = new DatasetCoverage
                {
                    Fraction = Math.Max(0, 1 - noDataShare),
                    FilledBy = noDataShare > 0 ? "sea level (0 m)" : null,
                    FilledOrigin = noDataShare > 0 ? DatasetOrigin.Synthetic : null,
                    Note = noDataShare > 0 ? "Sea, deep water or no-data points are set to 0 m." : null,
                },
                Native = new DatasetGridInfo { ResolutionM = SrtmCellM, Note = $"SRTM heights about {N(SrtmCellM)} m apart. The tiles are 256 x 256 pixels of about {DatasetStats.Num(px, 1)} m at zoom {tl.Zoom}, interpolated from them: finer pixels, no extra detail." },
                Sizes = RecordKit.SizesOf(t, s => { s.DecodedBytes = (double)tl.Tiles * 256 * 256 * 4; s.MemoryBytes = memory; s.DurationMs = durationMs; s.Tiles = tl.Tiles; }),
                Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Radar-measured heights at about 30 m; coarse for mountain terrain.", SpecRef = "docs/research/08-data-sources-apis.md §3.4" },
                Warnings = [.. i.Warnings.Terrain],
                Limitations = [.. limitations],
                SourceServices = [RecordKit.Endpoint("s3.amazonaws.com", "/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png", "AWS Open Data Terrain Tiles")],
                Endpoints = [.. RecordKit.EndpointsOf(ledger, [HiResTerrain.TerrainTag])],
                Parts = [.. parts],
                Stats = [.. tileStats],
                Distribution = st.Distribution,
            });
        }
        else if (hi.Origin == TerrainOrigin.Pack)
        {
            // The pack keeps the source text of what it saved.
            string src = info.PackSource ?? "";
            (DatasetLink provider, DatasetLink licence, string attribution) = SpatialSource().IsMatch(src)
                ? (Providers.Spatial, Licences.CcBy, Attribution.Spatial)
                : SrtmSource().IsMatch(src)
                    ? (Providers.AwsTerrain, Licences.PublicDomain, Attribution.Terrarium)
                    : (Providers.App, new DatasetLink { Name = "As recorded in the pack" }, src.Length > 0 ? src : "Elevation saved in an area pack");
            DatasetGridInfo? packNative = srtm
                ? new DatasetGridInfo { ResolutionM = SrtmCellM, Note = $"SRTM heights about {N(SrtmCellM)} m apart, saved as a {N(i.HiRes.Grid.CellSize)} m grid interpolated from them." }
                : SpatialSource().IsMatch(src)
                    ? new DatasetGridInfo { ResolutionM = 5, Note = "Published on a 5 m grid, saved on the pack’s own grid." }
                    : null;
            rec = Common(new DatasetRecord
            {
                Id = "terrain",
                Role = DatasetRole.Terrain,
                Title = "Ground height",
                Why = TerrainWhy,
                What = $"A {N(i.HiRes.Grid.CellSize)} m ground-height grid saved in an area pack for offline use ({(src.Length > 0 ? src : "source not recorded")}).",
                Provider = provider,
                Licence = licence,
                Attribution = attribution,
                Format = "Float32 elevation grid saved in an area pack",
                Native = packNative,
                Kind = DatasetKind.Raster,
                Status = DatasetStatus.Used,
                Origin = DatasetOrigin.AreaPack,
                OriginDetail = $"Area pack '{info.PackName ?? ""}'",
                Vintage = RecordKit.VintageFor(DatasetOrigin.AreaPack, t, i.Now),
                Crs = new DatasetCrs { Native = "Local metres (the pack stores the grid it was built on)", ToModel = "Resampled (bilinear) onto the 10 m local grid, then block-averaged to the fire grid." },
                Coverage = new DatasetCoverage { Fraction = 1 },
                Sizes = RecordKit.SizesOf(t, s => { s.MemoryBytes = memory; s.DurationMs = durationMs; }),
                Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = $"Heights as saved from: {info.PackSource ?? "the source recorded in the pack"}." },
                Warnings = [.. i.Warnings.Terrain],
                Limitations = ["What the pack holds is a copy taken when you saved it; its own source and date are shown in the pack."],
                Endpoints = [.. RecordKit.EndpointsOf(ledger, [HiResTerrain.TerrainTag])],
                Stats = [.. st.Stats],
                Distribution = st.Distribution,
                SourceServices = [],
            });
        }
        else
        {
            rec = Common(new DatasetRecord
            {
                Id = "terrain",
                Role = DatasetRole.Terrain,
                Title = "Ground height",
                Why = TerrainWhy,
                What = "An invented landscape, generated by the app because no real ground heights were available.",
                Provider = Providers.App,
                Licence = Licences.App,
                Attribution = Attribution.App,
                Format = "Procedurally generated height grid",
                Kind = DatasetKind.Synthetic,
                Status = DatasetStatus.Fallback,
                Origin = DatasetOrigin.Synthetic,
                OriginDetail = $"Synthetic '{info.SyntheticKind ?? "escarpment"}' terrain",
                FallbackReason = i.Online ? "The terrain tiles could not be downloaded and nothing stored covers this place." : "You are offline and no bundled, saved or stored terrain covers this place.",
                Vintage = RecordKit.VintageFor(DatasetOrigin.Synthetic, t, i.Now),
                Coverage = new DatasetCoverage { Fraction = 0, FilledBy = "generated landscape", FilledOrigin = DatasetOrigin.Synthetic },
                Sizes = RecordKit.SizesOf(t, s => { s.MemoryBytes = memory; s.DurationMs = durationMs; }),
                Evidence = new DatasetEvidence { Level = EvidenceLevel.Synthetic, Note = "Not the real place: the slopes, gullies and ridges are made up." },
                Warnings = [Messages.SyntheticTerrain],
                Limitations = ["This is NOT the real ground. Fire behaviour on it shows how fire behaves on this kind of terrain, not what would happen at this location."],
                Stats = [.. st.Stats],
                Distribution = st.Distribution,
                Endpoints = [],
                SourceServices = [],
            });
        }
        // Keep the source text the model uses visible.
        rec.Stats = [.. rec.Stats, DatasetStats.TextStat("Model source text", terrain.Source)];
        return rec;
    }

    // ---- Imagery

    public static DatasetRecord ImageryRecord(MapInputs i)
    {
        LedgerTotals t = RecordKit.SumTotals(i.Ledger, ["imagery"]);
        ImageryInfo? im = i.Imagery;
        var layer = new DatasetLayerLink { LayerId = "imagery" };
        DatasetEndpoint service = RecordKit.Endpoint("maps.six.nsw.gov.au", "/arcgis/rest/services/public/NSW_Imagery/MapServer/tile/{z}/{y}/{x}", "XYZ tiles, zoom 15");
        const string why = "Draped over the ground so you can recognise the place (display only: it does not change fire behaviour).";
        if (im == null)
        {
            return new DatasetRecord
            {
                Id = "imagery",
                Role = DatasetRole.Imagery,
                Title = "Aerial photo",
                Why = why,
                Layer = layer,
                Provider = Providers.Spatial,
                Licence = Licences.CcBy,
                SourceServices = [service],
                What = "Aerial photographs of the area from NSW Spatial Services.",
                Attribution = Attribution.Imagery,
                Format = "JPEG image",
                Kind = DatasetKind.Raster,
                Status = DatasetStatus.Unavailable,
                Origin = DatasetOrigin.None,
                FallbackReason = "Aerial photos are bundled only for the demo sites; none covers this place. The ground is drawn with the height colours instead.",
                Vintage = RecordKit.VintageFor(DatasetOrigin.None, t, i.Now),
                Coverage = new DatasetCoverage { Fraction = 0 },
                Sizes = RecordKit.SizesOf(t, s => s.DurationMs = i.Timings.Imagery),
                Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Not used in this scenario." },
                Limitations = ["Photos are not downloaded for other places; they are display only, so fire behaviour is unaffected."],
                Endpoints = [],
                Stats = [],
                Warnings = [],
            };
        }
        DemoRasterMeta m = im.Meta;
        string? cap = im.CapturedOn ?? BundleManifestExt.BundleFile(i.Bundle, im.SiteId, "imagery.jpg")?.CapturedOn;
        double cropShare = Math.Min(1, (double)im.Crop.Sw * im.Crop.Sh / (m.N * m.N));
        double bytes = im.JpgBytes + im.JsonBytes;
        double pixel = TerrariumPixelM(i.Centre.Lat, 15);
        return new DatasetRecord
        {
            Id = "imagery",
            Role = DatasetRole.Imagery,
            Title = "Aerial photo",
            Why = why,
            Layer = layer,
            Provider = Providers.Spatial,
            Licence = Licences.CcBy,
            SourceServices = [service],
            What = $"Aerial photographs (an 8 m mosaic) of the demo site '{im.SiteId}', bundled with the app.",
            Attribution = Attribution.Imagery,
            Format = $"Progressive JPEG (quality 82), {N(m.N)} x {N(m.N)} pixels",
            Kind = DatasetKind.Raster,
            Status = DatasetStatus.Used,
            Origin = DatasetOrigin.Bundled,
            OriginDetail = $"Bundled demo site '{im.SiteId}'",
            Vintage = RecordKit.VintageFor(DatasetOrigin.Bundled, t, i.Now, new VintageOptions
            {
                BundleCapturedOn = cap,
                // The service credits several flights and publishes no per-pixel capture date.
                CapturedNote = $"A mosaic of flights from several years: the service credits AAM 2011-12, Jacobs Group Ausimage 2002-2014 and Landsat 2014 among its sources, with a service copyright of '{im.ServiceCopyright ?? "© Department of Customer Service 2020"}'. The newest imagery overlays the oldest, so parts of the photo may be years out of date.",
                CaptureSummary = $"a mosaic of several capture dates (service {im.ServiceCopyright ?? "© Department of Customer Service 2020"})",
            }),
            Crs = new DatasetCrs { Native = "EPSG:3857 (Web Mercator) tiles at zoom 15", ToModel = "Area-averaged 2 x 2, then resampled (bilinear) onto an 8 m local grid; cropped to the model area." },
            Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
            Coverage = new DatasetCoverage { Fraction = 1 },
            // As published: zoom 15 Web Mercator tiles; the bundled image is coarser.
            Native = new DatasetGridInfo
            {
                ResolutionM = FsConv.Round(pixel * 10) / 10,
                Width = 256,
                Height = 256,
                Note = $"Zoom-15 tiles of 256 x 256 pixels, about {DatasetStats.Num(pixel, 1)} m per pixel here; the bundled image is {N(m.N)} x {N(m.N)} pixels of {N(m.CellSize)} m.",
            },
            Model = new DatasetModelInfo
            {
                ResolutionM = m.CellSize,
                Width = FsConv.ToInt32(im.DrawnPx.W),
                Height = FsConv.ToInt32(im.DrawnPx.H),
                Resampling = DatasetResampling.Bilinear,
                Note = $"Cropped to the model area and drawn at up to {N(im.DrawnPx.W)} x {N(im.DrawnPx.H)} pixels.",
            },
            Sizes = RecordKit.SizesOf(t, s =>
            {
                s.TransferredBytes = t.Bytes + im.JpgBytes;
                s.DecodedBytes = im.DrawnPx.W * im.DrawnPx.H * 4;
                s.Requests = t.Requests + 1;
                s.DurationMs = i.Timings.Imagery;
            }),
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Photographs, not a model. Capture dates vary across the image.", SpecRef = "docs/research/08-data-sources-apis.md §3.7" },
            Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, ["imagery"]), RecordKit.Endpoint("bundled", $"/demo/{im.SiteId}/imagery.jpg", "the photo, decoded by the 3-D view", 1)],
            Parts =
            [
                Part("imagery.jpg (the photo)", im.JpgBytes, DatasetOrigin.Bundled),
                Part("imagery.json (details)", im.JsonBytes != 0 ? im.JsonBytes : null, DatasetOrigin.Bundled),
            ],
            Stats =
            [
                DatasetStats.TextStat("Photo size", $"{N(m.N)} x {N(m.N)} pixels of {N(m.CellSize)} m"),
                DatasetStats.TextStat("Shown", $"{N(im.DrawnPx.W)} x {N(im.DrawnPx.H)} pixels (the model area only)"),
                DatasetStats.ShareStat("Share of the bundled photo used", cropShare),
                DatasetStats.TextStat("Files", Datasets.FormatBytes(bytes)),
            ],
            Limitations =
            [
                "Display only: the photo does not change the simulation.",
                "Photos show the ground as it was when flown, which can be years ago; bushfires and clearing since then are not shown.",
                "Only the demo sites carry photos; other places show height colours instead.",
            ],
            Warnings = [],
        };
    }

    // ---- Vegetation

    [GeneratedRegex(@"^Vegetation \(NSW SVTM\): ")]
    private static partial Regex VegetationPrefix();

    public static DatasetRecord VegetationRecord(MapInputs i)
    {
        VectorLayer veg = i.Veg;
        LedgerTotals t = RecordKit.SumTotals(i.Ledger, [Layers.VegetationTag]);
        DatasetOrigin origin = OriginOf(veg.Origin, i.Ledger, [Layers.VegetationTag]);
        StatsResult<VegetationFacts> vs = DatasetStats.VegetationStats(i.Fuel);
        VegetationFacts fs = vs.Facts;
        GridSpec g = i.Fuel.Grid;
        string? site = veg.Info?.SiteId;
        string? cap = CapturedOf(i.Bundle, site, "vegetation.geojson");
        bool none = veg.Origin == LayerOrigin.None || i.VegPolygons == 0;
        bool partial = !none && (veg.Partial || fs.InferredShare > 0.05);
        DatasetStatus status = none ? DatasetStatus.Fallback : partial ? DatasetStatus.Partial : DatasetStatus.Used;
        double coverage = none ? 0 : 1 - fs.InferredShare;
        var parts = new List<DatasetPart>();
        BundleFile? bf = !string.IsNullOrEmpty(site) ? BundleManifestExt.BundleFile(i.Bundle, site, "vegetation.geojson") : null;
        if (origin == DatasetOrigin.Bundled && bf != null) parts.Add(Part("vegetation.geojson", bf.Bytes, DatasetOrigin.Bundled, bf.Features));
        int features = Features(veg.Geojson) ?? 0;
        var stats = new List<DatasetStat> { DatasetStats.Stat("Vegetation polygons in the data", features, "") };
        if (features != i.VegPolygons) stats.Add(DatasetStats.Stat("Polygon parts mapped", i.VegPolygons, "", 0, "A polygon with several parts counts once as a polygon and once per part here."));
        stats.AddRange(vs.Stats);
        if (veg.Geojson is { ValueKind: JsonValueKind.Object } doc && doc.TryGetProperty("clippedTo", out JsonElement clipped) && clipped.ValueKind == JsonValueKind.Array)
            stats.Add(DatasetStats.TextStat("Bundled polygons clipped to", string.Join(", ", clipped.EnumerateArray().Select(v => Js.Fixed(v.GetDouble(), 4))) + " (west, south, east, north)"));
        double durationMs = i.Timings.Vegetation ?? veg.Info?.DurationMs ?? double.NaN;
        return new DatasetRecord
        {
            Id = "vegetation-svtm",
            Role = DatasetRole.Vegetation,
            Title = "Vegetation map",
            What = "The NSW State Vegetation Type Map: polygons of plant community types, grouped into vegetation classes.",
            Why = "Chooses the fuel class of every cell: how much litter, shrub and bark fuel there is, how fast it builds up after a fire and how it burns.",
            Provider = Providers.Dccceew,
            Licence = Licences.CcBy,
            Attribution = Attribution.Svtm,
            Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [Layers.VegetationTag])],
            SourceServices = [RecordKit.Endpoint("mapprod3.environment.nsw.gov.au", "/arcgis/rest/services/VIS/SVTM_NSW_Extant_PCT/MapServer/3/query", "Plant Community Type with labels (layer 3)")],
            Format = origin == DatasetOrigin.Bundled ? "GeoJSON polygons (PCTID, PCTName, vegClass, vegForm)" : "ArcGIS REST query answered as GeoJSON polygons, paged by 1000",
            Kind = DatasetKind.Vector,
            Status = status,
            Origin = origin,
            OriginDetail = VegetationPrefix().Replace(veg.Source, ""),
            FallbackReason = none
                ? "No vegetation map could be read for this area, so fuel types are inferred from the terrain and the canopy height."
                : partial ? veg.Partial ? "The vegetation map covers only part of the area." : $"{Datasets.FormatPercent(fs.InferredShare)} of the cells are unmapped or 'Not classified' and were filled in from terrain and canopy." : null,
            Vintage = RecordKit.VintageFor(origin, t, i.Now, new VintageOptions
            {
                BundleCapturedOn = cap,
                Version = Svtm.SvtmSource.Contains("C2.0", StringComparison.Ordinal) ? "C2.0" : null,
                VersionNote = "A label kept by the app, not read from the service (the service publishes no version).",
            }),
            Crs = new DatasetCrs { Native = "EPSG:4326 (longitude and latitude) polygons", ToModel = "Projected to metres east and north of the site centre and rasterised onto the fire grid." },
            Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM),
            Coverage = new DatasetCoverage { Fraction = coverage, FilledBy = coverage < 1 ? "vegetation inferred from terrain and canopy" : null, FilledOrigin = coverage < 1 ? DatasetOrigin.Derived : null },
            Native = new DatasetGridInfo { Features = features, Records = i.VegPolygons, Note = "Polygons; the service generalises them to about 20 m." },
            Model = new DatasetModelInfo { ResolutionM = g.CellSize, Width = g.Nx, Height = g.Ny, Cells = (double)g.Nx * g.Ny, Resampling = DatasetResampling.Rasterise, Note = "Nine sample points per cell; the most common class wins." },
            Sizes = RecordKit.SizesOf(t, s =>
            {
                s.DurationMs = durationMs;
                s.Features = features;
                s.Records = i.VegPolygons;
                s.DecodedBytes = t.BodyBytes != 0 ? t.BodyBytes : null;
            }),
            Stats = [.. stats],
            Distribution = vs.Distribution,
            Layer = new DatasetLayerLink { Overlay = "fuelType", LayerId = "fuelType" },
            Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "A mapped estimate of plant communities, translated to fuel classes by a lookup table the app keeps.", SpecRef = "docs/research/00-synthesis.md §4.2, §4.3" },
            Warnings = [.. i.Warnings.Vegetation],
            Limitations =
            [
                "A statewide map of plant communities made from plots, imagery and models: each polygon is a best estimate for that patch, not a survey of your site.",
                "Polygons are generalised by the service (about 20 m) before they reach the app, so small patches such as a wet gully or a rock outcrop can be lost.",
                "Each cell takes the most common vegetation class of 9 sample points; a wet-gully strip narrower than a cell is only flagged, not mapped.",
                "It shows what grows there, not how much fuel there is now: fuel load also depends on the time since the last fire (fire history).",
            ],
            Parts = parts.Count > 0 ? [.. parts] : null,
        };
    }

    // ---- Canopy height

    public static DatasetRecord CanopyRecord(MapInputs i)
    {
        CanopyLayer canopy = i.Canopy;
        LedgerTotals t = RecordKit.SumTotals(i.Ledger, [Layers.CanopyTag]);
        CanopyResult? c = canopy.Canopy;
        GridSpec g = i.Fuel.Grid;
        StatsResult<CanopyFacts> cs = DatasetStats.CanopyStats(i.Fuel);
        DatasetOrigin origin = OriginOf(canopy.Origin, i.Ledger, [Layers.CanopyTag]);
        string? site = c?.Site ?? canopy.Info.SiteId;
        string? cap = c?.CapturedOn ?? CapturedOf(i.Bundle, site, "canopy.png");
        double durationMs = i.Timings.Canopy ?? canopy.Info.DurationMs;
        DatasetEndpoint[] services = [RecordKit.Endpoint("dataforgood-fb-data.s3.amazonaws.com", "/forests/v1/alsgedi_global_v6_float/chm/{quadkey}.tif", "Cloud-Optimised GeoTIFF, 1.19 m pixels")];
        DatasetExtent extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
        var layer = new DatasetLayerLink { Overlay = "canopyHeight", LayerId = "canopyHeight" };
        var evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "Predicted from imagery by a neural network trained on airborne LiDAR; not a direct measurement of your trees.", SpecRef = "docs/research/08-data-sources-apis.md §3.8" };
        const string what = "How tall the trees are, from the Meta and WRI High Resolution Canopy Height Maps (a 1 m map made from satellite imagery by a machine-learning model).";
        const string why = "Sets how much wind the trees take out of the air near the ground, how far embers loft, and whether a fire can climb into the crowns.";
        string format = origin == DatasetOrigin.Bundled ? "PNG image: red = 90th percentile height (m), green = mean height (m), blue = cover x 255"
            : c?.Via is CanopyVia.Remote or CanopyVia.RemoteCache ? "Cloud-Optimised GeoTIFF read in row ranges (uint8 metres)" : "PNG image (canopy heights)";
        if (c == null)
        {
            return new DatasetRecord
            {
                Id = "canopy-height",
                Role = DatasetRole.Canopy,
                Title = "Tree canopy height",
                What = what,
                Why = why,
                Format = format,
                Kind = DatasetKind.Raster,
                Status = DatasetStatus.Fallback,
                Origin = DatasetOrigin.None,
                FallbackReason = $"No canopy map could be read ({canopy.Info.RemoteSkipped ?? "nothing covers this place"}). Each cell uses the typical tree height of its vegetation type.",
                Vintage = RecordKit.VintageFor(DatasetOrigin.None, t, i.Now),
                Coverage = new DatasetCoverage { Fraction = 0, FilledBy = "typical canopy height of the vegetation type", FilledOrigin = DatasetOrigin.Derived },
                Sizes = RecordKit.SizesOf(t, s => s.DurationMs = durationMs),
                Stats = [.. cs.Stats],
                Warnings = [.. i.Warnings.Canopy],
                Limitations =
                [
                    "Without a canopy map, tree height and cover come from a table of typical values for each vegetation class.",
                    "Canopy is downloaded live only for areas of 3 km or less (the source is read a row at a time and is slow); larger areas need a demo site or a saved area pack.",
                ],
                Endpoints = [],
                Provider = Providers.Meta,
                Licence = Licences.CcBy,
                Attribution = Attribution.Meta,
                SourceServices = services,
                Extent = extent,
                Layer = layer,
                Evidence = evidence,
            };
        }
        double nativeM = c.NativeCellM ?? 20;
        bool partial = c.Coverage < 0.999;
        BundleFile? bf = !string.IsNullOrEmpty(site) ? BundleManifestExt.BundleFile(i.Bundle, site, "canopy.png") : null;
        var parts = new List<DatasetPart>();
        if (origin == DatasetOrigin.Bundled && bf != null) parts.Add(Part("canopy.png", bf.Bytes, DatasetOrigin.Bundled));
        if (c.CogTiles is { Length: > 0 }) parts.Add(Part($"COG tiles read ({string.Join(", ", c.CogTiles)})", origin: origin, count: c.CogTiles.Length));
        var stats = new List<DatasetStat>(cs.Stats) { DatasetStats.Stat(Datasets.CanopyNativeCellLabel, nativeM, "m") };
        if (c.CogTiles is { Length: > 0 }) stats.Add(DatasetStats.Stat("Source tiles read", c.CogTiles.Length, ""));
        return new DatasetRecord
        {
            Id = "canopy-height",
            Role = DatasetRole.Canopy,
            Title = "Tree canopy height",
            What = what,
            Why = why,
            Format = format,
            Kind = DatasetKind.Raster,
            Status = partial ? DatasetStatus.Partial : DatasetStatus.Used,
            Origin = origin,
            OriginDetail = origin == DatasetOrigin.Bundled ? $"Bundled demo site '{site ?? "undefined"}' (20 m)"
                : origin == DatasetOrigin.AreaPack ? $"Area pack '{canopy.Info.PackName ?? ""}'"
                : c.Via == CanopyVia.RemoteCache ? "Stored copy of an earlier download" : "Downloaded now (Cloud-Optimised GeoTIFF row ranges)",
            FallbackReason = partial ? $"The canopy-height map covers {Datasets.FormatPercent(c.Coverage)} of the area; the rest uses typical heights for the vegetation type." : null,
            Vintage = RecordKit.VintageFor(origin, t, i.Now, new VintageOptions
            {
                CapturedOn = "2016",
                CapturedNote = "Built from Maxar imagery of about 2016 (per the map’s citation); trees may have grown, burnt or been cleared since.",
                BundleCapturedOn = cap,
                Version = "v1 (2024)",
            }),
            Crs = new DatasetCrs { Native = "EPSG:3857 (Web Mercator), 1.19 m pixels", ToModel = $"Aggregated on a {N(nativeM)} m local grid (90th percentile height, mean height and cover of the 1 m pixels), then resampled onto the fire grid." },
            Coverage = new DatasetCoverage { Fraction = c.Coverage, FilledBy = partial ? "typical canopy height of the vegetation type" : null, FilledOrigin = partial ? DatasetOrigin.Derived : null },
            Native = new DatasetGridInfo { ResolutionM = 1.19, Note = $"Source pixels about 1.19 m. {(origin == DatasetOrigin.Bundled ? "Bundled pre-aggregated to 20 m." : $"Read and aggregated on a {N(nativeM)} m grid.")}" },
            Model = new DatasetModelInfo
            {
                ResolutionM = g.CellSize,
                Width = g.Nx,
                Height = g.Ny,
                Cells = (double)g.Nx * g.Ny,
                Resampling = nativeM < g.CellSize ? DatasetResampling.AreaAverage : DatasetResampling.Bilinear,
                Channels = ["90th percentile height (m)", "mean height (m)", "cover (share of 1 m pixels 2 m or taller)"],
            },
            Sizes = RecordKit.SizesOf(t, s =>
            {
                s.DurationMs = durationMs;
                s.DecodedBytes = nativeM == 20 && bf != null ? 450 * 450 * 3 : null;
            }),
            Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [Layers.CanopyTag])],
            Stats = [.. stats],
            Distribution = cs.Distribution,
            Warnings = [.. i.Warnings.Canopy],
            Limitations =
            [
                "A model prediction: heights of tall eucalypt forest can be off by several metres.",
                "Built from imagery of about 2016: it does not show fires, logging or growth since.",
                "Cover is the share of 1 m pixels 2 m or taller, not a count of trees.",
            ],
            Parts = parts.Count > 0 ? [.. parts] : null,
            Provider = Providers.Meta,
            Licence = Licences.CcBy,
            Attribution = Attribution.Meta,
            SourceServices = services,
            Extent = extent,
            Layer = layer,
            Evidence = evidence,
        };
    }

    // ---- Fire history

    [GeneratedRegex(@"^Fire history \(NPWS\): ")]
    private static partial Regex FireHistoryPrefix();

    public static DatasetRecord FireHistoryRecord(MapInputs i)
    {
        VectorLayer fh = i.Fh;
        LedgerTotals t = RecordKit.SumTotals(i.Ledger, [Layers.FireHistoryTag]);
        DatasetOrigin origin = OriginOf(fh.Origin, i.Ledger, [Layers.FireHistoryTag]);
        ParsedFireHistory? pf = i.ParsedHistory;
        string? site = fh.Info?.SiteId;
        int? featureCount = Features(fh.Geojson);
        StatsResult<FireHistoryFacts> hs = DatasetStats.FireHistoryStats(i.Fuel, new FireHistoryStatsOptions
        {
            Included = i.IncludedFires,
            ActiveFires = i.ActiveFires,
            RawFeatures = pf != null ? featureCount ?? pf.Records.Count + pf.Skipped : null,
            Skipped = pf?.Skipped,
            VerDate = pf?.VerDate,
        });
        GridSpec g = i.Fuel.Grid;
        string? cap = CapturedOf(i.Bundle, site, "fire-history.geojson");
        string? verDay = pf?.VerDate is { } ver && ver != 0 && !double.IsNaN(ver) ? Js.IsoDay(ver) : null;
        double durationMs = i.Timings.FireHistory ?? fh.Info?.DurationMs ?? double.NaN;
        double? recordBytes = i.FuelHistory != null ? Datasets.TypedArrayFootprint(new object?[] { i.FuelHistory, i.ActiveFires }).Bytes * RecordKit.Copies : null;
        DatasetRecord Common(DatasetRecord r)
        {
            r.Id = "fire-history";
            r.Role = DatasetRole.FireHistory;
            r.Title = "Fire history";
            r.What = "Outlines of past bushfires and prescribed burns from the NPWS Fire History layer, with the year and type of each.";
            r.Why = "Sets how long each patch of ground has gone without fire, and so how much litter and shrub fuel has built up (an Olson accumulation curve per fuel class).";
            r.Provider = Providers.Npws;
            r.Licence = Licences.CcBy;
            r.Attribution = Attribution.Npws;
            r.SourceServices = [RecordKit.Endpoint("mapprod3.environment.nsw.gov.au", "/arcgis/rest/services/Fire/NPWS_Fire_History/MapServer/0/query", "FireType 1 = wildfire, 2 = prescribed burn")];
            r.Kind = DatasetKind.Vector;
            r.Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            r.Layer = new DatasetLayerLink { Overlay = "timeSinceFire", LayerId = "timeSinceFire" };
            return r;
        }
        DatasetRecord Blank() => new()
        {
            Id = "", Role = DatasetRole.FireHistory, Title = "", What = "", Why = "", Provider = Providers.Npws, Licence = Licences.CcBy, Attribution = "",
            Endpoints = [], SourceServices = [], Format = "", Kind = DatasetKind.Vector, Status = DatasetStatus.Used, Origin = origin,
            Vintage = RecordKit.VintageFor(origin, t, i.Now), Coverage = new DatasetCoverage { Fraction = 1 }, Sizes = RecordKit.SizesOf(t),
            Stats = [], Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "" }, Warnings = [], Limitations = [],
        };
        if (pf == null)
        {
            DatasetRecord r = Common(Blank());
            r.Format = "GeoJSON polygons";
            r.Status = DatasetStatus.Unavailable;
            r.Origin = DatasetOrigin.None;
            r.FallbackReason = fh.Warnings.Count > 0 || fh.Origin == LayerOrigin.None
                ? "No fire history could be read for this area. The model assumes every patch has had no fire for a long time (steady-state fuel)."
                : "No fire history is available for this area.";
            r.Vintage = RecordKit.VintageFor(DatasetOrigin.None, t, i.Now);
            r.Coverage = new DatasetCoverage { Fraction = 0, FilledBy = "steady-state fuel (long unburnt)", FilledOrigin = DatasetOrigin.Derived };
            // The empty per-cell record index still exists in memory, main thread and worker.
            r.Sizes = RecordKit.SizesOf(t, s => { s.DurationMs = durationMs; s.MemoryBytes = recordBytes; });
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = "With no record, fuel is assumed to have built up to its long-run level: usually the worst case for fuel load.", SpecRef = "docs/research/00-synthesis.md §4.4" };
            r.Stats = [.. hs.Stats];
            r.Warnings = [.. i.Warnings.FireHistory, Messages.FireHistoryUnavailable];
            r.Limitations = ["Recent burns and fires are not reflected: fuel is treated as fully built up."];
            return r;
        }
        bool partial = fh.Partial;
        int fhFeatures = featureCount ?? pf.Records.Count + pf.Skipped;
        LatLon? siteCentre = DemoSites.All.FirstOrDefault(x => x.Id == site)?.Centre;
        double partialShare = siteCentre != null ? RecordKit.OverlapShare(i.Centre, i.ExtentM, siteCentre, DemoSites.DemoExtentM) : 0.5;
        BundleFile? bf = !string.IsNullOrEmpty(site) ? BundleManifestExt.BundleFile(i.Bundle, site, "fire-history.geojson") : null;
        DatasetRecord rec = Common(Blank());
        rec.Format = origin == DatasetOrigin.Bundled ? "GeoJSON polygons (whole fire perimeters that touch the area)" : "ArcGIS REST query answered as GeoJSON polygons";
        rec.Status = partial ? DatasetStatus.Partial : DatasetStatus.Used;
        rec.Origin = origin;
        rec.OriginDetail = FireHistoryPrefix().Replace(fh.Source, "");
        rec.FallbackReason = partial ? "The fire history covers only part of the area; elsewhere steady-state fuel is assumed." : null;
        rec.Vintage = RecordKit.VintageFor(origin, t, i.Now, new VintageOptions { BundleCapturedOn = cap, CurrentTo = verDay });
        rec.Crs = new DatasetCrs { Native = "EPSG:4326 (longitude and latitude) polygons", ToModel = "Projected to metres east and north of the site centre and rasterised onto the fire grid at the scenario start time." };
        rec.Coverage = new DatasetCoverage
        {
            Fraction = partial ? partialShare : 1,
            FilledBy = partial ? "steady-state fuel (long unburnt)" : null,
            FilledOrigin = partial ? DatasetOrigin.Derived : null,
            Note = "Cells with no fire on record are counted as covered: an empty cell is a real answer.",
        };
        rec.Native = new DatasetGridInfo { Features = fhFeatures, Records = pf.Records.Count, Note = $"{pf.Records.Count} fire outlines used{(pf.Skipped != 0 ? $", {pf.Skipped} skipped" : "")}." };
        rec.Model = new DatasetModelInfo { ResolutionM = g.CellSize, Width = g.Nx, Height = g.Ny, Cells = (double)g.Nx * g.Ny, Resampling = DatasetResampling.Rasterise, Note = "The newest fire before the start covering a cell sets its time since fire; earlier fires count towards fire frequency." };
        rec.Sizes = RecordKit.SizesOf(t, s =>
        {
            s.DurationMs = durationMs;
            s.Features = fhFeatures;
            s.Records = pf.Records.Count;
            s.DecodedBytes = t.BodyBytes != 0 ? t.BodyBytes : null;
            s.MemoryBytes = recordBytes;
        });
        rec.Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [Layers.FireHistoryTag])];
        rec.Stats = [.. hs.Stats];
        rec.Distribution = hs.Distribution;
        rec.Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "Mapped fire outlines. Prescribed-burn effect on fuel is modelled; the outline itself is a record.", SpecRef = "docs/research/08-data-sources-apis.md §3.11" };
        rec.Warnings = [.. i.Warnings.FireHistory];
        rec.Limitations =
        [
            "Covers the national-park estate and the fires NPWS mapped: hazard-reduction burns on RFS, forestry and private land may be missing.",
            "A burn outline says where fire went, not how severe it was: a patchy burn is treated as a full fuel reset only where the model says so.",
            "Undated fires use the middle of their fire season.",
            $"Counted: wildfires {Datasets.FormatPercent(hs.Facts.WildfireShare)} and prescribed burns {Datasets.FormatPercent(hs.Facts.PrescribedShare)} of the cells.",
        ];
        rec.Parts = bf != null ? [Part("fire-history.geojson", bf.Bytes, DatasetOrigin.Bundled, bf.Features)] : null;
        return rec;
    }

    public static DatasetRecord[] MapRecords(MapInputs i) => [TerrainRecord(i), ImageryRecord(i), VegetationRecord(i), CanopyRecord(i), FireHistoryRecord(i)];
}
