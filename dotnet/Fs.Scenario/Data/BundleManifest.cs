// src/data/bundleManifest.ts: public/demo/provenance.json, the size and capture date of every shipped file.
using System.Text.Json;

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
    private static readonly Lock gate = new();
    private static Task<BundleManifest?>? memo;

    private static async Task<BundleManifest?> Read(CancellationToken signal)
    {
        try
        {
            if (await Assets.LoadAssetJson("demo/provenance.json", signal).ConfigureAwait(false) is not { ValueKind: JsonValueKind.Object } m) return null;
            bool valid = m.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number && version.GetDouble() == 1
                && m.TryGetProperty("sites", out var sites) && sites.ValueKind == JsonValueKind.Object
                && m.TryGetProperty("replays", out var replays) && replays.ValueKind == JsonValueKind.Object;
            return valid ? m.Deserialize<BundleManifest>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The manifest (kept once read), or null when the application carries none. A failure is not kept.</summary>
    public static async Task<BundleManifest?> LoadBundleManifest(CancellationToken signal = default)
    {
        Task<BundleManifest?> load;
        lock (gate) load = memo ??= Read(signal);
        var manifest = await load.ConfigureAwait(false);
        if (manifest == null)
        {
            lock (gate)
                if (memo == load) memo = null;
        }
        return manifest;
    }

    public static void ClearBundleManifestCache()
    {
        lock (gate) memo = null;
    }

    public static BundleFile? BundleFile(BundleManifest? m, string siteId, string name) =>
        m != null && m.Sites.TryGetValue(siteId, out var site) ? site.Files.GetValueOrDefault(name) : null;
}
