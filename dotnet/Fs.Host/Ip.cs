// Reading and writing IP address literals as Node's net.isIPv4/isIPv6 and the URL parser do (desktop/security.ts, cli.ts,
// lan.ts use them). System.Net.IPAddress takes more spellings ("1", "[::1]"), so it is not used to validate.
using System.Globalization;
using System.Text;

namespace Fs.Host;

internal static class Ip
{
    public static bool IsIpv4(string s)
    {
        var parts = s.Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
        {
            if (p.Length is 0 or > 3 || p.Any(c => !char.IsAsciiDigit(c))) return false;
            if (p.Length > 1 && p[0] == '0') return false;
            if (int.Parse(p, CultureInfo.InvariantCulture) > 255) return false;
        }
        return true;
    }

    /// <summary>An IPv6 address, with or without a zone (<c>%eth0</c>).</summary>
    public static bool IsIpv6(string s)
    {
        var percent = s.IndexOf('%');
        if (percent >= 0)
        {
            var zone = s[(percent + 1)..];
            if (zone.Length == 0 || zone.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.' or ':'))) return false;
            s = s[..percent];
        }
        return Ipv6Groups(s) is not null;
    }

    public static bool IsIp(string s) => IsIpv4(s) || IsIpv6(s);

    /// <summary>The eight groups of an IPv6 address without a zone, or null when it is not one.</summary>
    public static int[]? Ipv6Groups(string s)
    {
        var gap = s.IndexOf("::", StringComparison.Ordinal);
        if (gap >= 0 && s.IndexOf("::", gap + 1, StringComparison.Ordinal) >= 0) return null;
        var head = gap < 0 ? s : s[..gap];
        var tail = gap < 0 ? null : s[(gap + 2)..];
        var left = Groups(head, tail is null);
        var right = tail is null ? [] : Groups(tail, true);
        if (left is null || right is null) return null;
        var n = left.Count + right.Count;
        if (gap < 0 ? n != 8 : n > 7) return null;
        var all = new int[8];
        left.CopyTo(all, 0);
        right.CopyTo(all, 8 - right.Count);
        return all;
    }

    private static List<int>? Groups(string part, bool endsAddress)
    {
        var result = new List<int>(8);
        if (part.Length == 0) return result;
        var pieces = part.Split(':');
        for (var i = 0; i < pieces.Length; i++)
        {
            var g = pieces[i];
            if (g.Contains('.'))
            {
                // The last 32 bits written as an IPv4 address.
                if (!endsAddress || i != pieces.Length - 1 || !IsIpv4(g)) return null;
                var b = g.Split('.').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                result.Add(b[0] * 256 + b[1]);
                result.Add(b[2] * 256 + b[3]);
                continue;
            }
            if (g.Length is 0 or > 4 || g.Any(c => !char.IsAsciiHexDigit(c))) return null;
            result.Add(int.Parse(g, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        return result;
    }

    /// <summary>The compressed form of the URL standard: the first longest run of two or more zero groups is "::".</summary>
    public static string WriteIpv6(int[] g)
    {
        int best = -1, length = 1;
        for (var i = 0; i < 8;)
        {
            var j = i;
            while (j < 8 && g[j] == 0) j++;
            if (j - i > length)
            {
                best = i;
                length = j - i;
            }
            i = j == i ? i + 1 : j;
        }
        var s = new StringBuilder();
        for (var i = 0; i < 8; i++)
        {
            if (i == best)
            {
                s.Append(i == 0 ? "::" : ":");
                i += length - 1;
                continue;
            }
            s.Append(g[i].ToString("x", CultureInfo.InvariantCulture));
            if (i < 7) s.Append(':');
        }
        return s.ToString();
    }
}
