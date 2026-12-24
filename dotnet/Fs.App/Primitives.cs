// Pure helpers and words of the primitives. From src/ui/primitives.ts; the elements are in Components/.
using System.Globalization;
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record OriginInfo(string Label, string Icon, string Description);

public static class Primitives
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A CSS percentage of a 0..1 fraction, clamped, one decimal at most.</summary>
    public static string Pct(double fraction) =>
        !double.IsFinite(fraction) || fraction <= 0 ? "0%" : (JsRound(Math.Min(1, fraction) * 1000) / 10).ToString(Inv) + "%";

    public static double RangePercent(double value, double min, double max) =>
        !double.IsFinite(value) || !(max > min) ? 0 : Math.Max(0, Math.Min(100, (value - min) / (max - min) * 100));

    public static double[] SparkHeights(IReadOnlyList<double> values)
    {
        var max = values.Aggregate(0.0, (m, v) => double.IsFinite(v) && v > m ? v : m);
        return values.Select(v => max > 0 && double.IsFinite(v) && v > 0 ? v / max : 0).ToArray();
    }

    /// <summary>"live", "saved", "bundled", "synthetic" or "user".</summary>
    public static readonly IReadOnlyDictionary<string, OriginInfo> ORIGIN_INFO = new Dictionary<string, OriginInfo>
    {
        ["live"] = new("Live", "cloud", "Fetched from the internet just now"),
        ["saved"] = new("Saved on device", "smartphone", "Downloaded earlier and stored on this device"),
        ["bundled"] = new("Bundled", "database", "Ships inside the app"),
        ["synthetic"] = new("Estimated", "tune", "Generated or estimated by the app, not measured"),
        ["user"] = new("Entered by you", "edit", "Typed, drawn or chosen by the user"),
    };

    /// <summary>Join class names, leaving out the empty ones.</summary>
    public static string Css(params string?[] names) => string.Join(' ', names.Where(n => !string.IsNullOrEmpty(n)));

    private static long _ids;

    public static string UniqueId(string prefix) => $"{prefix}-{Interlocked.Increment(ref _ids).ToString(Inv)}";
}
