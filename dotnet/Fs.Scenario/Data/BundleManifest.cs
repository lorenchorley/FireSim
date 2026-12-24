// src/data/bundleManifest.ts: public/demo/provenance.json, the size and capture date of every shipped file.
namespace Fs.Scenario.Data;

public sealed class BundleFile
{
    public double Bytes { get; set; }
    public string? CapturedOn { get; set; }
    public double? Count { get; set; }
    public double? Features { get; set; }
    public double? VerDate { get; set; }
    public double? Roads { get; set; }
    public double? FireTrails { get; set; }
    public double? Zones { get; set; }
    public double? Homes { get; set; }
    public double? Places { get; set; }
    public Dictionary<string, double>? LayerBytes { get; set; }
}

public sealed class BundleSite
{
    public double TotalBytes { get; set; }
    public Dictionary<string, BundleFile> Files { get; set; } = [];
}

public sealed class BundleReplays
{
    public double TotalBytes { get; set; }
    public Dictionary<string, BundleFile> Files { get; set; } = [];
}

public sealed class BundleManifest
{
    public int Version { get; set; }
    public Dictionary<string, BundleSite> Sites { get; set; } = [];
    public BundleReplays Replays { get; set; } = new();
    public double TotalBytes { get; set; }
}

public static class BundleManifestExt
{
    public static Task<BundleManifest?> LoadBundleManifest(CancellationToken signal = default) => throw new NotImplementedException();
    public static void ClearBundleManifestCache() => throw new NotImplementedException();
    public static BundleFile? BundleFile(BundleManifest? m, string siteId, string name) => throw new NotImplementedException();
}
