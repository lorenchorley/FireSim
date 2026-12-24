// What a program keeps in memory of ONE bundled demo site so that a build still has its data when the host it came from is gone:
// pure, the reads are given by the caller. From src/ui/desktopKeep.ts. Its keepScript and ScriptKeeper (a Web Worker's script
// kept for the day the host is gone) have no counterpart here: a .NET program's engine is in the program.
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.App;

public sealed class KeptSite
{
    public required string Site { get; init; }
    public Dictionary<string, byte[]> Files { get; } = [];
    public long Bytes { get; set; }
    /// <summary>Every file wanted was read, within the limit.</summary>
    public bool Complete { get; set; } = true;
}

public static class DesktopKeep
{
    /// <summary>The most bytes of demo files kept (the largest of the ten bundled sites is 4.3 MB, with its terrain tiles).</summary>
    public const long KEEP_LIMIT_BYTES = 8 * 1024 * 1024;

    /// <summary>The files every bundled site has, beside its terrain tiles (public/demo/&lt;id&gt;/).</summary>
    public static readonly IReadOnlyList<string> SITE_FILES =
        ["manifest.json", "canopy.json", "canopy.png", "context.json", "dem5m.json", "dem5m.png", "imagery.json", "imagery.jpg", "fire-history.geojson", "vegetation.geojson"];

    /// <summary>The bundle's size ledger, shared by all sites (Setup's data plan reads it).</summary>
    public const string BUNDLE_FILE = "demo/provenance.json";

    /// <summary>The terrain tiles a site's manifest lists, as bundled paths, or none for a manifest that is not one.</summary>
    public static List<string> TilePaths(string site, JsonElement? manifest)
    {
        var found = new List<string>();
        if (manifest is not { ValueKind: JsonValueKind.Object } m
            || !m.TryGetProperty("zoom", out var zoom) || zoom.ValueKind != JsonValueKind.Number
            || !m.TryGetProperty("tiles", out var tiles) || tiles.ValueKind != JsonValueKind.Array)
            return found;
        foreach (var t in tiles.EnumerateArray())
        {
            if (t.ValueKind == JsonValueKind.Array && t.GetArrayLength() >= 2 && Whole(t[0]) is double x && Whole(t[1]) is double y)
                found.Add(FormattableString.Invariant($"demo/{site}/terrarium/{zoom.GetDouble()}/{x}/{y}.png"));
        }

        return found;

        static double? Whole(JsonElement e) => e.ValueKind == JsonValueKind.Number && double.IsInteger(e.GetDouble()) ? e.GetDouble() : null;
    }

    /// <summary>Read one site's files with <paramref name="load"/>. A missing file is left out; the limit stops the reading.</summary>
    public static async Task<KeptSite> KeepSiteFiles(string site, AssetLoader load, long limit = KEEP_LIMIT_BYTES, CancellationToken signal = default)
    {
        var kept = new KeptSite { Site = site };
        var gate = new Lock();

        async Task<byte[]?> Take(string path)
        {
            if (signal.IsCancellationRequested)
            {
                lock (gate) kept.Complete = false;
                return null;
            }

            byte[]? bytes;
            try
            {
                bytes = await load(path, signal);
            }
            catch (Exception)
            {
                bytes = null;
            }

            if (bytes is null) return null;
            lock (gate)
            {
                if (kept.Bytes + bytes.LongLength > limit)
                {
                    kept.Complete = false;
                    return null;
                }

                kept.Files[path] = bytes;
                kept.Bytes += bytes.LongLength;
                return bytes;
            }
        }

        var manifest = await Take($"demo/{site}/manifest.json");
        List<string> tiles = [];
        if (manifest is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(manifest);
                tiles = TilePaths(site, doc.RootElement);
            }
            catch (JsonException)
            {
                tiles = [];
            }
        }

        string[] paths = [.. SITE_FILES.Where(f => f != "manifest.json").Select(f => $"demo/{site}/{f}"), .. tiles, BUNDLE_FILE];
        // Four at a time: a LAN host answers fast, and the app is idle meanwhile.
        var next = -1;
        async Task Worker()
        {
            int i;
            while ((i = Interlocked.Increment(ref next)) < paths.Length) await Take(paths[i]);
        }

        await Task.WhenAll(Worker(), Worker(), Worker(), Worker());
        return kept;
    }

    /// <summary>The loader that reads the kept files first and <paramref name="fallback"/> for everything else.</summary>
    public static AssetLoader KeptLoader(KeptSite? kept, AssetLoader fallback)
    {
        if (kept is null) return fallback;
        return async (path, signal) => kept.Files.TryGetValue(path.TrimStart('/'), out var bytes) ? bytes : await fallback(path, signal);
    }
}
