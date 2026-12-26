// The "Data used" card of the Stats tab, read from the scenario's inventory. From src/ui/screens/sim/dataSummary.ts.
namespace Fs.App.Screens.Sim;

public sealed record OriginShare(DatasetOrigin Origin, double Share, string Label, string Percent, string Colour);

public sealed record DataRow(string Id, string Title, string Origin, string Size, double Bytes, bool Substitute);

public sealed record DataUsedInfo(
    int Count, string Download, string DownloadNote, string Local, string Memory,
    IReadOnlyList<OriginShare> Origins, IReadOnlyList<(string Id, string Title, string Reason)> Fallbacks, IReadOnlyList<DataRow> Rows);

public static class DataSummary
{
    /// <summary>ORIGIN_TITLES of src/core/datasets.ts.</summary>
    public static string OriginTitle(DatasetOrigin o) => o switch
    {
        DatasetOrigin.Live => "Downloaded now",
        DatasetOrigin.Cache => "Stored copy",
        DatasetOrigin.AreaPack => "Saved area pack",
        DatasetOrigin.Bundled => "Bundled with the app",
        DatasetOrigin.Synthetic => "Made up by the app",
        DatasetOrigin.Preset => "Designed by the app",
        DatasetOrigin.User => "Entered by you",
        DatasetOrigin.Derived => "Worked out from other data",
        _ => "Not obtained",
    };

    public static string OriginBar(DatasetOrigin o) => o switch
    {
        DatasetOrigin.Live => "ok",
        DatasetOrigin.Cache => "s4",
        DatasetOrigin.AreaPack => "s1",
        DatasetOrigin.Bundled => "s3",
        DatasetOrigin.Synthetic or DatasetOrigin.Preset => "watch",
        DatasetOrigin.User => "s2",
        DatasetOrigin.Derived => "neutral",
        _ => "danger",
    };

    // ROLE_ORDER of src/core/datasets.ts.
    private static readonly string[] RoleOrder = ["terrain", "imagery", "vegetation", "canopy", "fuel", "fireHistory", "weather", "upperAir", "context", "derived", "user", "bundle", "pack"];

    private static string Word<T>(T value)
        where T : struct, Enum
    {
        var s = value.ToString();
        return char.ToLowerInvariant(s[0]) + s[1..];
    }

    private static bool Substitute(DatasetRecord r) => Word(r.Status) is "fallback" or "unavailable" or "partial";

    /// <summary>Summarise an inventory; null when the scenario carries none.</summary>
    public static DataUsedInfo? DataUsed(IReadOnlyList<DatasetRecord>? datasets, DatasetSummary? summary, int top = 5)
    {
        if (datasets is null || datasets.Count == 0) return null;
        var t = summary?.Totals;
        double network = 0, unmeasured = 0, transferred = 0, memory = 0;
        foreach (var r in datasets)
        {
            network += r.Sizes.NetworkBytes;
            unmeasured += r.Sizes.NetworkUnmeasuredBytes ?? 0;
            transferred += r.Sizes.TransferredBytes;
            memory += r.Sizes.MemoryBytes ?? 0;
        }

        // The summary is the authority when it exists (it is what the Data sets screen shows).
        if (t is not null)
        {
            network = t.NetworkBytes;
            unmeasured = t.NetworkUnmeasuredBytes ?? 0;
            transferred = t.TransferredBytes;
            memory = t.MemoryBytes;
        }

        var download = network <= 0 ? "None" : unmeasured > 0 ? $"up to {Datasets.FormatBytes(network)}" : Datasets.FormatBytes(network);
        var note = network <= 0
            ? "Nothing was downloaded: every data set came with the app or from this device."
            : unmeasured > 0
                ? "Downloaded for this build. Some answers came compressed without a reported size, so their uncompressed size is counted: the real download was this much or less."
                : "Downloaded for this build, as measured on the network.";
        var origins = (t?.CellShareByOrigin ?? [])
            .Where(p => p.Value > 0)
            .OrderByDescending(p => p.Value)
            .Select(p => new OriginShare(p.Key, p.Value, OriginTitle(p.Key), Format.FormatPercent(p.Value), OriginBar(p.Key)))
            .ToList();
        var fallbacks = summary?.Fallbacks is { } f
            ? f.Select(x => (x.Id, x.Title, x.Reason)).ToList()
            : datasets.Where(Substitute).Select(r => (r.Id, r.Title, Reason: r.FallbackReason ?? "")).ToList();
        int Order(DatasetRecord r)
        {
            var i = Array.IndexOf(RoleOrder, Word(r.Role));
            return i < 0 ? RoleOrder.Length : i;
        }

        var rows = datasets
            .Where(r => Word(r.Role) is not ("bundle" or "pack"))
            .OrderByDescending(r => r.Sizes.TransferredBytes)
            .ThenBy(Order)
            .Take(Math.Max(0, top))
            .Select(r => new DataRow(r.Id, r.Title, OriginTitle(r.Origin), Datasets.FormatBytes(r.Sizes.TransferredBytes), r.Sizes.TransferredBytes, Substitute(r)))
            .ToList();
        return new DataUsedInfo(t is not null ? (int)t.Count : datasets.Count, download, note, Datasets.FormatBytes(Math.Max(0, transferred - network)),
            memory > 0 ? Datasets.FormatBytes(memory) : "", origins, fallbacks, rows);
    }
}
