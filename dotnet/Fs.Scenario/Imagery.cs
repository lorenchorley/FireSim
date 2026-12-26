// src/scenario/imagery.ts: which aerial photo the screens will drape over the terrain, for the 'imagery' data set record.
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class ImageryPx
{
    public required double W { get; set; }
    public required double H { get; set; }
}

public sealed class ImageryInfo
{
    public required string SiteId { get; set; }
    public required DemoRasterMeta Meta { get; set; }
    public required double JpgBytes { get; set; }
    public required double JsonBytes { get; set; }
    /// <summary>Pixel rectangle of the site image that covers the area.</summary>
    public required ImageryWindowRect Crop { get; set; }
    /// <summary>Pixels of the crop as drawn (2048 at most on the long side).</summary>
    public required ImageryPx DrawnPx { get; set; }
    public string? CapturedOn { get; set; }
    public string? ServiceCopyright { get; set; }
}

public static class Imagery
{
    public const double ImageryMaxPx = 2048;

    /// <summary>The crop rule of the screens: the photo must cover the grid's cell-edge bounds.</summary>
    public static ImageryWindowRect? ImageryCropFor(DemoRasterMeta meta, GridSpec grid)
    {
        ImageryWindowRect w = DemoRasters.ImageryWindow(meta, grid);
        double n = meta.N != 0 ? meta.N : FsConv.Round(meta.Extent / meta.CellSize);
        const double tol = 1;
        if (w.Sx < -tol || w.Sy < -tol || w.Sx + w.Sw > n + tol || w.Sy + w.Sh > n + tol) return null;
        return w;
    }

    /// <summary>The photo that covers the grid, or null.</summary>
    public static async Task<ImageryInfo?> DescribeImagery(GridSpec grid, LayerContext ctx)
    {
        // Sites whose square cannot touch the area are not asked.
        double halfX = grid.Nx * grid.CellSize / 2;
        double halfY = grid.Ny * grid.CellSize / 2;
        const double kLat = 111_195;
        double kLon = kLat * FsMath.Cos(grid.Origin.Lat * Math.PI / 180);
        bool Near(string id)
        {
            LatLon? c = DemoSites.All.FirstOrDefault(s => s.Id == id)?.Centre;
            if (c == null) return true;
            double dx = Math.Abs((c.Lon - grid.Origin.Lon) * kLon);
            double dy = Math.Abs((c.Lat - grid.Origin.Lat) * kLat);
            return dx <= halfX + DemoSites.DemoExtentM / 2 + 1000 && dy <= halfY + DemoSites.DemoExtentM / 2 + 1000;
        }
        var ids = new List<string>();
        foreach (string? v in new[] { ctx.DemoSiteId }.Concat(DemoSites.All.Select(s => (string?)s.Id)))
            if (!string.IsNullOrEmpty(v) && !ids.Contains(v) && (v == ctx.DemoSiteId || Near(v))) ids.Add(v);
        TraceOptions? trace = ctx.Ledger != null ? new TraceOptions { Tag = "imagery", Ledger = ctx.Ledger } : null;
        BundleManifest? manifest = await BundleManifestExt.LoadBundleManifest(ctx.Signal);
        foreach (string id in ids)
        {
            DemoImageryInfo? info = null;
            try { info = await DemoRasters.LoadDemoImageryInfo(id, ctx.Signal, trace); }
            catch (Exception e) when (e is not OperationCanceledException) { }
            if (info == null) continue;
            ImageryWindowRect? crop = ImageryCropFor(info.Meta, grid);
            if (crop == null) continue;
            BundleFile? f = BundleManifestExt.BundleFile(manifest, id, "imagery.jpg");
            BundleFile? j = BundleManifestExt.BundleFile(manifest, id, "imagery.json");
            double? jpgBytes = f?.Bytes;
            if (jpgBytes == null)
            {
                byte[]? bytes = null;
                try { bytes = await Assets.LoadAsset($"demo/{id}/imagery.jpg", ctx.Signal); }
                catch (Exception e) when (e is not OperationCanceledException) { }
                jpgBytes = bytes?.Length ?? 0;
            }
            double scale = Math.Min(1, ImageryMaxPx / Math.Max(crop.Sw, crop.Sh));
            string? captured = info.Meta.CapturedOn ?? f?.CapturedOn;
            // A field of imagery.json that the typed record does not carry.
            string? copyright = null;
            JsonElement? raw = await Assets.LoadAssetJson($"demo/{id}/imagery.json", ctx.Signal);
            if (raw is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("serviceCopyright", out JsonElement c) && c.ValueKind == JsonValueKind.String) copyright = c.GetString();
            return new ImageryInfo
            {
                SiteId = id,
                Meta = info.Meta,
                JpgBytes = jpgBytes.Value,
                JsonBytes = j?.Bytes ?? 0,
                Crop = crop,
                DrawnPx = new ImageryPx { W = Math.Max(64, FsConv.Round(crop.Sw * scale)), H = Math.Max(64, FsConv.Round(crop.Sh * scale)) },
                CapturedOn = string.IsNullOrEmpty(captured) ? null : captured,
                ServiceCopyright = string.IsNullOrEmpty(copyright) ? null : copyright,
            };
        }
        return null;
    }
}
