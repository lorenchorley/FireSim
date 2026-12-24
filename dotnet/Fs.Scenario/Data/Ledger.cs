// src/data/ledger.ts: the record of every request a scenario build made, per data set.
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum LedgerSource
{
    [Wire("network")] Network,
    [Wire("cache")] Cache,
    [Wire("stale")] Stale,
    [Wire("pack")] Pack,
    [Wire("bundled")] Bundled,
}

public class TraceOptions
{
    /// <summary>Data set the request is for. Without <see cref="Ledger"/> nothing is measured.</summary>
    public string? Tag { get; set; }
    public DatasetLedger? Ledger { get; set; }
    public string? Note { get; set; }
}

public sealed class LedgerEntry
{
    public required int Seq { get; set; }
    public required string Tag { get; set; }
    public required string Host { get; set; }
    public required string Path { get; set; }
    public required string Method { get; set; }
    public required int Status { get; set; }
    public required bool Ok { get; set; }
    public required LedgerSource Source { get; set; }
    public required double Bytes { get; set; }
    public bool? WireUnknown { get; set; }
    public required double BodyBytes { get; set; }
    public required double DurationMs { get; set; }
    public required int Retries { get; set; }
    public required double At { get; set; }
    public double? CachedAt { get; set; }
    public string? Note { get; set; }
    public string? Error { get; set; }
    public LedgerEntry Copy() => (LedgerEntry)MemberwiseClone();
}

public sealed class LedgerInput
{
    public string Tag { get; set; } = "";
    public string? Url { get; set; }
    public string? Host { get; set; }
    public string? Path { get; set; }
    public string? Method { get; set; }
    public double? Status { get; set; }
    public LedgerSource? Source { get; set; }
    public double? Bytes { get; set; }
    public double? BodyBytes { get; set; }
    public double? DurationMs { get; set; }
    public double? Retries { get; set; }
    public double? At { get; set; }
    public double? CachedAt { get; set; }
    public bool WireUnknown { get; set; }
    public string? Note { get; set; }
    public string? Error { get; set; }
}

public sealed class LedgerBySource
{
    public int Network { get; set; }
    public int Cache { get; set; }
    public int Stale { get; set; }
    public int Pack { get; set; }
    public int Bundled { get; set; }
    public LedgerBySource Copy() => (LedgerBySource)MemberwiseClone();
}

public sealed class LedgerTotals
{
    public int Requests { get; set; }
    public int Failures { get; set; }
    public double Bytes { get; set; }
    public double BodyBytes { get; set; }
    public double NetworkBytes { get; set; }
    public double NetworkBodyBytes { get; set; }
    public double NetworkUnmeasuredBytes { get; set; }
    public double CacheBytes { get; set; }
    public double PackBytes { get; set; }
    public double BundledBytes { get; set; }
    public LedgerBySource BySource { get; set; } = new();
    public int Retries { get; set; }
    public double SumMs { get; set; }
    public double WallMs { get; set; }
    public double FirstAt { get; set; }
    public double LastEndAt { get; set; }
    public double OldestCachedAt { get; set; }
    public double NewestCachedAt { get; set; }
    public double NewestNetworkAt { get; set; }
    public double StoredBytes { get; set; }

    public LedgerTotals Copy()
    {
        var t = (LedgerTotals)MemberwiseClone();
        t.BySource = BySource.Copy();
        return t;
    }
}

public sealed class LedgerEndpoint
{
    public required string Host { get; set; }
    public required string Path { get; set; }
    public int Requests { get; set; }
    public double Bytes { get; set; }
}

public sealed class LedgerOptions
{
    public int? MaxEntries { get; set; }
    /// <summary>Epoch milliseconds (tests).</summary>
    public Func<double>? Clock { get; set; }
}

public sealed class DatasetLedger
{
    private readonly int max;
    private readonly Func<double> clock;
    private readonly Lock gate = new();
    private readonly List<LedgerEntry> list = [];
    private int seq;
    // Insertion order is the first-seen order of the tags; "*" holds the totals of everything.
    private readonly OrderedDictionary<string, LedgerTotals> agg = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OrderedDictionary<string, LedgerEndpoint>> ends = new(StringComparer.Ordinal);

    public DatasetLedger(LedgerOptions? opts = null)
    {
        max = Math.Max(1, opts?.MaxEntries ?? 4000);
        clock = opts?.Clock ?? SystemNow;
    }

    /// <summary>Errors swallowed (a test can check that the ledger lost nothing in silence).</summary>
    public int Swallowed { get; private set; }

    private static double SystemNow() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public double Now()
    {
        try
        {
            return clock();
        }
        catch (Exception)
        {
            return SystemNow();
        }
    }

    private static double Num(double? v, double d = 0) => v is double x && double.IsFinite(x) && x >= 0 ? x : d;

    private static int Int(double v) => FsConv.ToInt32(FsConv.Round(v));

    /// <summary>Records one request. Never throws.</summary>
    public void Record(LedgerInput input)
    {
        try
        {
            var (host, path) = input.Host != null || input.Path != null
                ? (input.Host ?? "", (input.Path ?? "").Split('?')[0].Split('#')[0])
                : Ledger.EndpointOf(input.Url ?? "");
            var source = input.Source ?? LedgerSource.Network;
            int status = Int(Num(input.Status, source == LedgerSource.Network ? 0 : 200));
            double at = Num(input.At, Now());
            lock (gate)
            {
                var entry = new LedgerEntry
                {
                    Seq = ++seq,
                    Tag = string.IsNullOrEmpty(input.Tag) ? "other" : input.Tag,
                    Host = host,
                    Path = path,
                    Method = input.Method == "POST" ? "POST" : "GET",
                    Status = status,
                    Ok = source != LedgerSource.Network || (status >= 200 && status < 300),
                    Source = source,
                    Bytes = FsConv.Round(Num(input.Bytes, Num(input.BodyBytes))),
                    BodyBytes = FsConv.Round(Num(input.BodyBytes, Num(input.Bytes))),
                    DurationMs = FsConv.Round(Num(input.DurationMs) * 10) / 10,
                    Retries = Int(Num(input.Retries)),
                    At = at,
                };
                if (input.CachedAt is double c && double.IsFinite(c)) entry.CachedAt = c;
                if (input.WireUnknown && source == LedgerSource.Network) entry.WireUnknown = true;
                if (!string.IsNullOrEmpty(input.Note)) entry.Note = Head(input.Note, 120);
                if (!string.IsNullOrEmpty(input.Error)) entry.Error = Head(input.Error, 40);
                if (entry.Error != null) entry.Ok = false;
                list.Add(entry);
                // Trimmed in chunks so a very long build stays O(1) per request.
                if (list.Count > max + Math.Max(16, max >> 3)) list.RemoveRange(0, list.Count - max);
                Add(entry);
            }
        }
        catch (Exception)
        {
            Swallowed++;
        }
    }

    private static string Head(string s, int n) => s.Length > n ? s[..n] : s;

    private LedgerTotals Aggregate(string key)
    {
        if (!agg.TryGetValue(key, out var t)) agg.Add(key, t = new LedgerTotals());
        return t;
    }

    private void Add(LedgerEntry e)
    {
        foreach (string key in (string[])[e.Tag, "*"])
        {
            var t = Aggregate(key);
            t.Requests++;
            if (!e.Ok) t.Failures++;
            // A failed request delivered nothing usable: its bytes are not "obtained".
            if (e.Ok)
            {
                t.Bytes += e.Bytes;
                t.BodyBytes += e.BodyBytes;
                if (e.Source == LedgerSource.Network)
                {
                    t.NetworkBytes += e.Bytes;
                    t.NetworkBodyBytes += e.BodyBytes;
                    if (e.WireUnknown == true) t.NetworkUnmeasuredBytes += e.Bytes;
                }
                else if (e.Source is LedgerSource.Cache or LedgerSource.Stale) t.CacheBytes += e.Bytes;
                else if (e.Source == LedgerSource.Pack) t.PackBytes += e.Bytes;
                else t.BundledBytes += e.Bytes;
            }
            else if (e.Source == LedgerSource.Network)
            {
                t.NetworkBytes += e.Bytes; // a rejected response still crossed the network
                if (e.WireUnknown == true) t.NetworkUnmeasuredBytes += e.Bytes;
            }
            var by = t.BySource;
            switch (e.Source)
            {
                case LedgerSource.Network: by.Network++; break;
                case LedgerSource.Cache: by.Cache++; break;
                case LedgerSource.Stale: by.Stale++; break;
                case LedgerSource.Pack: by.Pack++; break;
                default: by.Bundled++; break;
            }
            t.Retries += e.Retries;
            t.SumMs += e.DurationMs;
            double end = e.At + e.DurationMs;
            t.FirstAt = t.FirstAt != 0 ? Math.Min(t.FirstAt, e.At) : e.At;
            t.LastEndAt = Math.Max(t.LastEndAt, end);
            t.WallMs = t.LastEndAt - t.FirstAt;
            if (e.CachedAt is double c && c != 0)
            {
                t.OldestCachedAt = t.OldestCachedAt != 0 ? Math.Min(t.OldestCachedAt, c) : c;
                t.NewestCachedAt = Math.Max(t.NewestCachedAt, c);
            }
            if (e.Source == LedgerSource.Network && e.Ok) t.NewestNetworkAt = Math.Max(t.NewestNetworkAt, e.At);
        }
        if (!ends.TryGetValue(e.Tag, out var m)) ends.Add(e.Tag, m = new(StringComparer.Ordinal));
        string pattern = Ledger.PathPattern(e.Path);
        string k = e.Host + pattern;
        if (!m.TryGetValue(k, out var ep))
        {
            if (m.Count >= 40) return; // bounded: a pathological caller cannot grow it
            m.Add(k, ep = new LedgerEndpoint { Host = e.Host, Path = e.Path });
        }
        else if (ep.Path != e.Path) ep.Path = pattern; // a second file of the same pattern: show the pattern
        ep.Requests++;
        if (e.Ok) ep.Bytes += e.Bytes;
    }

    /// <summary>Totals of one tag, or of everything. A tag with no request gives zeros.</summary>
    public LedgerTotals Totals(string? tag = null)
    {
        lock (gate) return agg.TryGetValue(tag ?? "*", out var t) ? t.Copy() : new LedgerTotals();
    }

    /// <summary>Notes that this build stored <paramref name="bytes"/> on the device for <paramref name="tag"/>.</summary>
    public void Stored(string tag, double bytes)
    {
        if (!(bytes > 0)) return;
        lock (gate)
        {
            foreach (string key in (string[])[string.IsNullOrEmpty(tag) ? "other" : tag, "*"])
                Aggregate(key).StoredBytes += FsConv.Round(bytes);
        }
    }

    /// <summary>Distinct services and files a tag used, biggest first.</summary>
    public List<LedgerEndpoint> Endpoints(string tag)
    {
        lock (gate)
        {
            if (!ends.TryGetValue(tag, out var m)) return [];
            return m.Values
                .Select(e => new LedgerEndpoint { Host = e.Host, Path = e.Path, Requests = e.Requests, Bytes = e.Bytes })
                .OrderByDescending(e => e.Bytes)
                .ThenBy(e => e.Host, StringComparer.Ordinal)
                .ThenBy(e => e.Path, StringComparer.Ordinal)
                .ToList();
        }
    }

    /// <summary>The kept requests (newest last), of one tag or all.</summary>
    public IReadOnlyList<LedgerEntry> Entries(string? tag = null)
    {
        lock (gate)
        {
            var kept = list.Count > max ? list.Skip(list.Count - max) : list;
            return (tag == null ? kept : kept.Where(e => e.Tag == tag)).ToList();
        }
    }

    public List<string> Tags()
    {
        lock (gate) return agg.Keys.Where(k => k != "*").ToList();
    }

    public void Clear()
    {
        lock (gate)
        {
            list.Clear();
            agg.Clear();
            ends.Clear();
            seq = 0;
        }
    }
}

public sealed class LedgerWhere
{
    public string? Url { get; set; }
    public string? Host { get; set; }
    public string? Path { get; set; }
}

public sealed class TraceReadExtra
{
    public double? CachedAt { get; set; }
    public double? DurationMs { get; set; }
    public double? At { get; set; }
}

public static partial class Ledger
{
    private const RegexOptions Js = RegexOptions.ECMAScript | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^[a-z][a-z0-9+.-]*:\/\/([^/?#]*)(.*)\z", Js | RegexOptions.IgnoreCase)]
    private static partial Regex Absolute();

    // A path segment that looks like a secret: 24+ token characters with a digit, or 32+ hexadecimal characters.
    [GeneratedRegex(@"^(?=.*\d)[A-Za-z0-9_-]{24,}\z|^[A-Fa-f0-9]{32,}\z", Js)]
    private static partial Regex Tokenish();

    [GeneratedRegex(@"\d{3,}", Js)]
    private static partial Regex Digits();

    /// <summary>Host and path of a URL without query, fragment, credentials and token-like segments. Never throws.</summary>
    public static (string Host, string Path) EndpointOf(string? url)
    {
        string rest = (url ?? "").Trim();
        string host = "";
        var m = Absolute().Match(rest);
        if (m.Success)
        {
            host = m.Groups[1].Value;
            host = host[(host.LastIndexOf('@') + 1)..].ToLowerInvariant();
            rest = m.Groups[2].Value;
        }
        rest = rest.Split('#')[0].Split('?')[0];
        if (!rest.StartsWith('/')) rest = "/" + rest;
        string path = string.Join('/', rest.Split('/').Select(seg => Tokenish().IsMatch(seg) ? "…" : seg));
        return (host, path);
    }

    /// <summary>Path with runs of 3 digits or more replaced by {n}.</summary>
    public static string PathPattern(string path) => Digits().Replace(path, "{n}");

    /// <summary>Records a stored, bundled or pack read on an optional trace; safe without one.</summary>
    public static void TraceRead(TraceOptions? trace, LedgerSource source, LedgerWhere where, double bytes, TraceReadExtra? extra = null)
    {
        if (trace?.Ledger == null) return;
        trace.Ledger.Record(new LedgerInput
        {
            Tag = trace.Tag ?? "other",
            Url = where.Url,
            Host = where.Host,
            Path = where.Path,
            Source = source,
            Bytes = bytes,
            BodyBytes = bytes,
            Note = trace.Note,
            CachedAt = extra?.CachedAt,
            DurationMs = extra?.DurationMs,
            At = extra?.At,
        });
    }

    /// <summary>Trace options of a base and an override (the override wins).</summary>
    public static TraceOptions WithTrace(TraceOptions? @base, TraceOptions over) => new()
    {
        Tag = over.Tag ?? @base?.Tag,
        Ledger = over.Ledger ?? @base?.Ledger,
        Note = over.Note ?? @base?.Note,
    };

    /// <summary><c>{ ...into, ...traceFields(t) }</c>: copies the tag, ledger and note of <paramref name="t"/> that are set into <paramref name="into"/>.</summary>
    public static T TraceFields<T>(TraceOptions? t, T into) where T : TraceOptions
    {
        if (!string.IsNullOrEmpty(t?.Tag)) into.Tag = t.Tag;
        if (t?.Ledger != null) into.Ledger = t.Ledger;
        if (!string.IsNullOrEmpty(t?.Note)) into.Note = t.Note;
        return into;
    }
}
