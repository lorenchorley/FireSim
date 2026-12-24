// The one-use link of --open: a random token, valid 60 s and once, kept as a digest. Port of desktop/openToken.ts.
using System.Security.Cryptography;
using System.Text;

namespace Fs.Host;

public sealed class OpenTokens(double ttlMs = OpenTokens.TtlMs, Func<double>? now = null, Func<string>? random = null, int capacity = 8)
{
    public const string Path = "/__firesim/open";
    public const double TtlMs = 60_000;

    private readonly Func<double> _now = now ?? Clock.NowMs;
    private readonly Func<string> _random = random ?? (() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));
    private readonly OrderedDictionary<string, double> _live = new(StringComparer.Ordinal);
    private readonly Lock _sync = new();

    /// <summary>The digests that are kept (tests).</summary>
    internal IReadOnlyCollection<string> Digests => [.. _live.Keys];

    public int Size
    {
        get
        {
            lock (_sync)
            {
                Sweep();
                return _live.Count;
            }
        }
    }

    public string Issue()
    {
        lock (_sync)
        {
            Sweep();
            while (_live.Count >= capacity && _live.Count > 0) _live.RemoveAt(0);
            var token = _random();
            _live[Digest(token)] = _now() + ttlMs;
            return token;
        }
    }

    /// <summary>True once for a token that was issued, not used and not run out. A token that is tried is spent.</summary>
    public bool Redeem(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 256) return false;
        lock (_sync)
        {
            var key = Digest(token);
            if (!_live.TryGetValue(key, out var until)) return false;
            _live.Remove(key);
            return until >= _now();
        }
    }

    public static string OpenUrl(string baseUrl, string token) => $"{(baseUrl.EndsWith('/') ? baseUrl[..^1] : baseUrl)}{Path}?t={token}";

    private static string Digest(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private void Sweep()
    {
        var t = _now();
        foreach (var k in _live.Where(p => p.Value < t).Select(p => p.Key).ToList()) _live.Remove(k);
    }
}

/// <summary>Date.now() of the TypeScript.</summary>
public static class Clock
{
    public static double NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
