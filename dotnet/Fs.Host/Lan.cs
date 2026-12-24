// Where the host listens and which addresses it prints. Port of desktop/lan.ts; the interfaces are passed in.
using System.Globalization;

namespace Fs.Host;

/// <summary>One address of a network interface, as os.networkInterfaces() tells it.</summary>
public sealed record NetworkAddress(string Address, bool Ipv6, bool Internal);

public static class Lan
{
    public static string BindAddress(bool lan = false, bool lan6 = false, string? bind = null)
    {
        if (!string.IsNullOrEmpty(bind)) return bind;
        if (lan6) return "::";
        return lan ? "0.0.0.0" : "127.0.0.1";
    }

    public static bool IsLoopback(string address) => address.StartsWith("127.", StringComparison.Ordinal) || address == "::1";

    public static bool IsWildcard(string address) => address is "0.0.0.0" or "::";

    public static IReadOnlyList<string> LanAddresses(IReadOnlyDictionary<string, IReadOnlyList<NetworkAddress>> interfaces) =>
        [.. interfaces.SelectMany(p => p.Value.Where(i => !i.Internal && !i.Ipv6).Select(i => (Name: p.Key, i.Address)))
            .OrderBy(x => x.Name, Names).ThenBy(x => x.Address, Numeric).Select(x => x.Address)];

    /// <summary>Not the link-local ones: a browser's address cannot carry their zone.</summary>
    public static IReadOnlyList<string> LanAddresses6(IReadOnlyDictionary<string, IReadOnlyList<NetworkAddress>> interfaces) =>
        [.. interfaces.SelectMany(p => p.Value.Where(i => !i.Internal && i.Ipv6 && !IsLinkLocal(i.Address)).Select(i => (Name: p.Key, Address: i.Address.ToLowerInvariant())))
            .OrderBy(x => x.Name, Names).ThenBy(x => x.Address, Names).Select(x => x.Address)];

    public static string UrlHost(string address) => Ip.IsIpv6(address) ? $"[{address}]" : address;

    public static IReadOnlyList<string> PageUrls(string bind, int port, string code, IReadOnlyDictionary<string, IReadOnlyList<NetworkAddress>> interfaces)
    {
        IEnumerable<string> hosts = bind switch
        {
            "0.0.0.0" => LanAddresses(interfaces),
            "::" => LanAddresses(interfaces).Concat(LanAddresses6(interfaces)),
            _ => [bind],
        };
        return [.. hosts.Select(h => string.Create(CultureInfo.InvariantCulture, $"http://{UrlHost(h)}:{port}/#code={code}"))];
    }

    private static bool IsLinkLocal(string a) => a.Length >= 3 && a.StartsWith("fe", StringComparison.OrdinalIgnoreCase) && "89abAB".Contains(a[2]);

    // InvariantGlobalization has no collation: letters compare without case first, then by code.
    private static readonly Comparer<string> Names = Comparer<string>.Create((a, b) =>
    {
        var c = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : string.CompareOrdinal(a, b);
    });

    private static readonly Comparer<string> Numeric = Comparer<string>.Create((a, b) =>
    {
        int[] Parts(string s) => [.. s.Split('.').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)];
        var (x, y) = (Parts(a), Parts(b));
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return x.Length.CompareTo(y.Length);
    });
}
