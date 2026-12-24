// src/data/ledger.ts: the record of every request a scenario build made, per data set.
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
    public LedgerTotals Copy() => (LedgerTotals)MemberwiseClone();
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
    public DatasetLedger(LedgerOptions? opts = null) => throw new NotImplementedException();
    public int Swallowed { get; private set; }
    public double Now() => throw new NotImplementedException();
    public void Record(LedgerInput input) => throw new NotImplementedException();
    public LedgerTotals Totals(string? tag = null) => throw new NotImplementedException();
    public void Stored(string tag, double bytes) => throw new NotImplementedException();
    public List<LedgerEndpoint> Endpoints(string tag) => throw new NotImplementedException();
    public IReadOnlyList<LedgerEntry> Entries(string? tag = null) => throw new NotImplementedException();
    public List<string> Tags() => throw new NotImplementedException();
    public void Clear() => throw new NotImplementedException();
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

public static class Ledger
{
    public static (string Host, string Path) EndpointOf(string? url) => throw new NotImplementedException();
    public static string PathPattern(string path) => throw new NotImplementedException();
    public static void TraceRead(TraceOptions? trace, LedgerSource source, LedgerWhere where, double bytes, TraceReadExtra? extra = null) => throw new NotImplementedException();
    public static TraceOptions WithTrace(TraceOptions? @base, TraceOptions over) => throw new NotImplementedException();
    /// <summary><c>{ ...into, ...traceFields(t) }</c>: copies the tag, ledger and note of <paramref name="t"/> that are set into <paramref name="into"/>.</summary>
    public static T TraceFields<T>(TraceOptions? t, T into) where T : TraceOptions => throw new NotImplementedException();
}
