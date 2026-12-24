// What guards the engine: the pairing code and its comparison, the limit on wrong codes, and the checks of the Host and
// Origin headers. Port of desktop/security.ts.
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Fs.Host;

public static partial class Security
{
    /// <summary>No I, O, 0 or 1: a code is read aloud and typed on a phone.</summary>
    public const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 8;

    /// <summary>The origins of the Android and iOS apps (<c>--allow-app</c>).</summary>
    public static readonly IReadOnlyList<string> AppOrigins = ["https://localhost", "capacitor://localhost"];

    public static string GenerateCode(Func<int, int>? pick = null)
    {
        pick ??= RandomNumberGenerator.GetInt32;
        var s = new char[CodeLength];
        for (var i = 0; i < CodeLength; i++) s[i] = CodeAlphabet[pick(CodeAlphabet.Length)];
        return new string(s);
    }

    /// <summary>A code as typed (trimmed, in capitals), or null when it cannot be one (8 to 32 letters and digits).</summary>
    public static string? NormaliseCode(string? s)
    {
        if (s is null) return null;
        var t = s.Trim().ToUpperInvariant();
        return CodePattern().IsMatch(t) ? t : null;
    }

    /// <summary>Constant time: both sides are hashed to 32 bytes first, so the length is not a signal either.</summary>
    public static bool CodesMatch(string? given, string expected)
    {
        var g = NormaliseCode(given);
        var same = CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(g ?? "")), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
        return same && g is not null;
    }

    /// <summary>An origin as <c>--allow-origin</c> takes it and as a browser writes it, or null.</summary>
    public static string? NormaliseOrigin(string? s)
    {
        if (s is null || s.Length > 300) return null;
        var m = OriginPattern().Match(s.Trim());
        if (!m.Success) return null;
        var scheme = m.Groups[1].Value.ToLowerInvariant();
        var host = m.Groups[2].Value.ToLowerInvariant();
        if (host.StartsWith('['))
        {
            var groups = Ip.Ipv6Groups(host[1..^1]);
            if (groups is null) return null;
            // The way a browser writes it (compressed). The app scheme writes it as given.
            if (scheme != "capacitor") host = $"[{Ip.WriteIpv6(groups)}]";
        }
        int? port = null;
        if (m.Groups[3].Success)
        {
            port = int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (port < 1 || port > 65535) return null;
        }
        var isDefault = port is null || (scheme == "http" && port == 80) || (scheme == "https" && port == 443);
        return isDefault ? $"{scheme}://{host}" : $"{scheme}://{host}:{port}";
    }

    /// <summary>The listed origin that <paramref name="origin"/> is, as <c>Access-Control-Allow-Origin</c> wants it, or null.</summary>
    public static string? ListedOrigin(string? origin, IReadOnlyList<string> allowed)
    {
        var o = NormaliseOrigin(origin);
        return o is not null && allowed.Contains(o) ? o : null;
    }

    /// <summary>No Origin (not a browser page), a listed origin, or the origin of the page this host served (same host and port
    /// as the Host header). Stricter than the TypeScript: a path, a query or credentials in the Origin are refused.</summary>
    public static bool OriginAllowed(string? origin, string? host, IReadOnlyList<string>? allowed = null)
    {
        if (origin is null) return true;
        allowed ??= [];
        if (ListedOrigin(origin, allowed) is not null) return true;
        if (string.IsNullOrEmpty(host)) return false;
        var o = NormaliseOrigin(origin);
        if (o is null || o.StartsWith("capacitor:", StringComparison.Ordinal)) return false;
        return string.Equals(o[(o.IndexOf("//", StringComparison.Ordinal) + 2)..], host.ToLowerInvariant(), StringComparison.Ordinal);
    }

    /// <summary>The Host header of every request and handshake (DNS rebinding): an IPv4 literal, a bracketed IPv6 literal,
    /// <c>localhost</c> or one of <paramref name="names"/>, with an optional port.</summary>
    public static bool HostAllowed(string? header, IReadOnlyList<string> names)
    {
        if (string.IsNullOrEmpty(header) || header.Length > 255) return false;
        var m = HostPattern().Match(header);
        if (!m.Success) return false;
        if (m.Groups[2].Success && int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) > 65535) return false;
        var host = m.Groups[1].Value.ToLowerInvariant();
        if (host.StartsWith('[')) return Ip.IsIpv6(host[1..^1]);
        return Ip.IsIpv4(host) || host == "localhost" || names.Contains(host);
    }

    /// <summary>This computer's names: its host name, the same with <c>.local</c>, and the extra names, in lower case.</summary>
    public static IReadOnlyList<string> AllowedHostNames(string hostname, IReadOnlyList<string>? extra = null)
    {
        var own = hostname.Trim().ToLowerInvariant();
        var names = new List<string>();
        if (own.Length > 0)
        {
            names.Add(own);
            if (!own.EndsWith(".local", StringComparison.Ordinal)) names.Add($"{own}.local");
        }
        foreach (var x in extra ?? []) names.Add(x.ToLowerInvariant());
        return [.. names.Distinct()];
    }

    public static string? NormaliseHostName(string? s)
    {
        if (s is null) return null;
        var t = s.Trim().ToLowerInvariant();
        return t.Length <= 253 && HostNamePattern().IsMatch(t) ? t : null;
    }

    /// <summary>An IPv4-mapped IPv6 address counts as the IPv4 address.</summary>
    public static string AddressKey(string? address)
    {
        if (string.IsNullOrEmpty(address)) return "unknown";
        var a = address.ToLowerInvariant();
        return a.StartsWith("::ffff:", StringComparison.Ordinal) ? a[7..] : a;
    }

    /// <summary>Whom the limits count an address as: an IPv6 /64 is one (a computer picks any address within it).</summary>
    public static string LimitKey(string address)
    {
        var percent = address.IndexOf('%');
        var groups = Ip.Ipv6Groups(percent < 0 ? address : address[..percent]);
        if (groups is null) return address;
        return string.Join(':', groups.Take(4).Select(x => x.ToString("x", System.Globalization.CultureInfo.InvariantCulture))) + "::/64";
    }

    [GeneratedRegex(@"^[A-Z0-9]{8,32}\z")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"^([Hh][Tt][Tt][Pp][Ss]?|[Cc][Aa][Pp][Aa][Cc][Ii][Tt][Oo][Rr])://(\[[0-9a-fA-F:.]+\]|[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?)(?::([0-9]{1,5}))?\z")]
    private static partial Regex OriginPattern();

    [GeneratedRegex(@"^(\[[0-9a-fA-F:.]+\]|[A-Za-z0-9._-]+)(?::([0-9]{1,5}))?\z")]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9.-]*[a-z0-9])?\z")]
    private static partial Regex HostNamePattern();
}

/// <summary>At most <c>max</c> lines in a window, and how many were left out.</summary>
public sealed class LogLimiter(int max = 20, double windowMs = 60_000)
{
    private double _start = double.NegativeInfinity;
    private int _lines;
    private int _left;

    public bool Allow(double now)
    {
        if (now - _start >= windowMs)
        {
            _start = now;
            _lines = 0;
        }
        if (_lines < max)
        {
            _lines++;
            return true;
        }
        _left++;
        return false;
    }

    /// <summary>The lines left out, once their window is over (0 before that, and after it has been asked).</summary>
    public int LeftOut(double now)
    {
        if (_left == 0 || now - _start < windowMs) return 0;
        var n = _left;
        _left = 0;
        return n;
    }
}

public sealed record RateLimitOptions(int Max = 5, double BlockMs = 60_000, double ForgetMs = 600_000, int Capacity = 4096);

/// <summary>After <c>Max</c> wrong codes from one address, that address is refused for <c>BlockMs</c>. Not thread safe.</summary>
public sealed class RateLimiter(RateLimitOptions? options = null)
{
    private sealed class Entry
    {
        public int Fails;
        public double Last;
        public double BlockedUntil;
    }

    private readonly RateLimitOptions _o = options ?? new RateLimitOptions();
    private readonly OrderedDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public int Size => _entries.Count;

    public bool IsBlocked(string key, double now) => _entries.TryGetValue(key, out var e) && e.BlockedUntil > now;

    /// <summary>Count a wrong code; true when this one made the address refused.</summary>
    public bool RecordFailure(string key, double now)
    {
        Sweep(now);
        if (!_entries.TryGetValue(key, out var e) || (e.BlockedUntil > 0 && e.BlockedUntil <= now) || now - e.Last > _o.ForgetMs)
            _entries[key] = e = new Entry { Fails = 0, Last = now, BlockedUntil = 0 };
        e.Fails++;
        e.Last = now;
        if (e.Fails < _o.Max) return false;
        e.BlockedUntil = now + _o.BlockMs;
        return true;
    }

    public void RecordSuccess(string key, double now)
    {
        if (!IsBlocked(key, now)) _entries.Remove(key);
    }

    private void Sweep(double now)
    {
        if (_entries.Count < _o.Capacity) return;
        foreach (var k in _entries.Where(p => p.Value.BlockedUntil <= now && now - p.Value.Last > _o.ForgetMs).Select(p => p.Key).ToList()) _entries.Remove(k);
        // Still full of addresses that are refused or recent: the oldest go.
        while (_entries.Count >= _o.Capacity && _entries.Count > 0) _entries.RemoveAt(0);
    }
}

/// <summary>Counts events in windows of <c>windowMs</c>. Not thread safe.</summary>
public sealed class FixedWindowCounter(int limit, double windowMs = 1000)
{
    private double _start = double.NegativeInfinity;
    private long _count;

    public bool Exceeded(double now)
    {
        if (now - _start >= windowMs)
        {
            _start = now;
            _count = 0;
        }
        return ++_count > limit;
    }
}
