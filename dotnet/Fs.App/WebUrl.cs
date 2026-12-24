// The parts of the browser's URL and URLSearchParams that the pasted-link reading relies on (WHATWG URL), for http(s)
// and geo: addresses. System.Uri reads an address differently, and the link rules must be those of src/ui/mapsLink.ts.
// No TypeScript file.
using System.Globalization;
using System.Text;

namespace Fs.App;

public sealed class WebUrl
{
    public string Protocol { get; private init; } = "";
    public string Username { get; private init; } = "";
    public string Password { get; private init; } = "";
    public string Hostname { get; private init; } = "";
    public string Port { get; private init; } = "";
    public string Pathname { get; private init; } = "";
    public string Search { get; private init; } = "";
    public string Hash { get; private init; } = "";

    private bool Special => Protocol is "http:" or "https:";

    public string Href
    {
        get
        {
            if (!Special) return Protocol + Pathname + Search + Hash;
            var user = Username.Length == 0 && Password.Length == 0 ? "" : Username + (Password.Length == 0 ? "" : ":" + Password) + "@";
            return $"{Protocol}//{user}{Hostname}{(Port.Length == 0 ? "" : ":" + Port)}{Pathname}{Search}{Hash}";
        }
    }

    public override string ToString() => Href;

    /// <summary>null where <c>new URL(input, base)</c> throws.</summary>
    public static WebUrl? TryParse(string input, WebUrl? baseUrl = null)
    {
        var s = input.Trim(Controls).Replace("\t", "").Replace("\n", "").Replace("\r", "");
        var scheme = "";
        var colon = s.IndexOf(':');
        if (colon > 0 && char.IsAsciiLetter(s[0]) && s[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
        {
            scheme = s[..colon].ToLowerInvariant();
            s = s[(colon + 1)..];
        }
        else if (baseUrl is null)
        {
            return null;
        }

        var protocol = scheme.Length > 0 ? scheme + ":" : baseUrl!.Protocol;
        var special = protocol is "http:" or "https:";
        string hash = "", query = "";
        var at = s.IndexOf('#');
        if (at >= 0) (s, hash) = (s[..at], s[(at + 1)..]);
        at = s.IndexOf('?');
        var hasQuery = at >= 0;
        if (hasQuery) (s, query) = (s[..at], s[(at + 1)..]);
        var search = query.Length == 0 ? "" : "?" + Encode(query, special ? QueryExtraSpecial : QueryExtra);
        var fragment = hash.Length == 0 ? "" : "#" + Encode(hash, FragmentExtra);

        if (!special)
        {
            // geo: and other schemes keep their text as an opaque path.
            return new WebUrl { Protocol = protocol, Pathname = Encode(s, "", keepSpace: true), Search = search, Hash = fragment };
        }

        s = s.Replace('\\', '/');
        var relative = baseUrl is not null && (scheme.Length == 0 || protocol == baseUrl.Protocol) && !s.StartsWith("//", StringComparison.Ordinal);
        if (relative)
        {
            var segments = s.StartsWith('/')
                ? s[1..].Split('/').ToList()
                : s.Length == 0 ? null : baseUrl!.Pathname[1..].Split('/').SkipLast(1).Concat(s.Split('/')).ToList();
            return new WebUrl
            {
                Protocol = protocol,
                Username = baseUrl!.Username,
                Password = baseUrl.Password,
                Hostname = baseUrl.Hostname,
                Port = baseUrl.Port,
                Pathname = segments is null ? baseUrl.Pathname : Path(segments),
                Search = segments is null && !hasQuery ? baseUrl.Search : search,
                Hash = fragment,
            };
        }

        s = s.TrimStart('/');
        var slash = s.IndexOf('/');
        var authority = slash < 0 ? s : s[..slash];
        var path = slash < 0 ? "" : s[(slash + 1)..];
        string user = "", password = "";
        var ampersat = authority.LastIndexOf('@');
        if (ampersat >= 0)
        {
            var info = authority[..ampersat];
            authority = authority[(ampersat + 1)..];
            var c = info.IndexOf(':');
            user = Encode(c < 0 ? info : info[..c], UserExtra);
            password = c < 0 ? "" : Encode(info[(c + 1)..], UserExtra);
        }

        var port = "";
        var portAt = authority.LastIndexOf(':');
        if (portAt >= 0 && portAt > authority.LastIndexOf(']'))
        {
            var digits = authority[(portAt + 1)..];
            authority = authority[..portAt];
            if (digits.Length > 0)
            {
                if (!digits.All(char.IsAsciiDigit) || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n > 65535) return null;
                if (n != (protocol == "https:" ? 443 : 80)) port = n.ToString(CultureInfo.InvariantCulture);
            }
        }

        if (Host(authority) is not { } host) return null;
        return new WebUrl
        {
            Protocol = protocol,
            Username = user,
            Password = password,
            Hostname = host,
            Port = port,
            Pathname = Path(path.Split('/').ToList()),
            Search = search,
            Hash = fragment,
        };
    }

    private static readonly char[] Controls = Enumerable.Range(0, 33).Select(i => (char)i).ToArray();
    private const string QueryExtra = "\"<>";
    private const string QueryExtraSpecial = "\"<>'";
    private const string FragmentExtra = "\"<>`";
    private const string PathExtra = "\"<>`{}^";
    private const string UserExtra = "\"<>`{}^/:;=@[\\]|";
    private const string Forbidden = " #/:<>?@[\\]^|%";

    private static string Path(List<string> segments)
    {
        var output = new List<string>();
        for (var i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            var dots = s.Replace("%2e", ".", StringComparison.OrdinalIgnoreCase);
            var last = i == segments.Count - 1;
            if (dots == "..")
            {
                if (output.Count > 0) output.RemoveAt(output.Count - 1);
                if (last) output.Add("");
            }
            else if (dots == ".")
            {
                if (last) output.Add("");
            }
            else
            {
                output.Add(Encode(s, PathExtra));
            }
        }

        return "/" + string.Join('/', output);
    }

    private static string? Host(string raw)
    {
        if (raw.StartsWith('['))
        {
            return raw.EndsWith(']') && System.Net.IPAddress.TryParse(raw[1..^1], out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                ? $"[{ip}]"
                : null;
        }

        var decoded = Encoding.UTF8.GetString(PercentBytes(raw));
        string host;
        try
        {
            host = decoded.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            if (host.Any(c => c > 0x7F)) host = new IdnMapping().GetAscii(host).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (host.Length == 0 || host.Any(c => c <= 0x20 || c == 0x7F || Forbidden.Contains(c))) return null;
        var labels = host.TrimEnd('.').Split('.');
        return IsNumber(labels[^1]) ? Ipv4(labels) : host;
    }

    private static bool IsNumber(string label) =>
        label.Length > 0 && (label.All(char.IsAsciiDigit) || (label.StartsWith("0x", StringComparison.Ordinal) && label[2..].All(char.IsAsciiHexDigit)));

    private static string? Ipv4(string[] labels)
    {
        if (labels.Length > 4) return null;
        var parts = new List<long>();
        foreach (var label in labels)
        {
            if (!IsNumber(label)) return null;
            try
            {
                parts.Add(label.StartsWith("0x", StringComparison.Ordinal)
                    ? label.Length == 2 ? 0 : Convert.ToInt64(label[2..], 16)
                    : label.Length > 1 && label[0] == '0' ? Convert.ToInt64(label, 8) : long.Parse(label, CultureInfo.InvariantCulture));
            }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
            {
                return null;
            }
        }

        var bytes = 4 - (parts.Count - 1);
        if (parts.SkipLast(1).Any(p => p > 255) || parts[^1] >= 1L << (8 * bytes)) return null;
        var value = parts[^1];
        for (var i = 0; i < parts.Count - 1; i++) value += parts[i] << (8 * (3 - i));
        return $"{(value >> 24) & 255}.{(value >> 16) & 255}.{(value >> 8) & 255}.{value & 255}";
    }

    private static string Encode(string s, string extra, bool keepSpace = false)
    {
        var sb = new StringBuilder(s.Length);
        Span<byte> utf8 = stackalloc byte[4];
        foreach (var rune in s.EnumerateRunes())
        {
            var v = rune.Value;
            if (v > 0x20 && v < 0x7F && !extra.Contains((char)v) || keepSpace && v == 0x20)
            {
                sb.Append((char)v);
                continue;
            }

            var n = rune.EncodeToUtf8(utf8);
            for (var i = 0; i < n; i++) sb.Append('%').Append(utf8[i].ToString("X2", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    // Percent-escapes as bytes; a bad escape stays as typed.
    private static byte[] PercentBytes(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        var output = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == '%' && i + 2 < bytes.Length && char.IsAsciiHexDigit((char)bytes[i + 1]) && char.IsAsciiHexDigit((char)bytes[i + 2]))
            {
                output.Add((byte)(Uri.FromHex((char)bytes[i + 1]) * 16 + Uri.FromHex((char)bytes[i + 2])));
                i += 2;
            }
            else
            {
                output.Add(bytes[i]);
            }
        }

        return output.ToArray();
    }

    /// <summary>The URLSearchParams of a query ("?" optional): "+" is a space, escapes are UTF-8.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Params(string query)
    {
        var list = new List<KeyValuePair<string, string>>();
        foreach (var pair in (query.StartsWith('?') ? query[1..] : query).Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            static string Decode(string x) => Encoding.UTF8.GetString(PercentBytes(x.Replace('+', ' ')));
            list.Add(new(Decode(eq < 0 ? pair : pair[..eq]), eq < 0 ? "" : Decode(pair[(eq + 1)..])));
        }

        return list;
    }

    /// <summary>decodeURIComponent: null where it throws (a bad escape or bytes that are not UTF-8).</summary>
    public static string? DecodeComponent(string s)
    {
        var strict = new UTF8Encoding(false, true);
        var sb = new StringBuilder(s.Length);
        var bytes = new List<byte>();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '%')
            {
                if (!Flush()) return null;
                sb.Append(s[i]);
                continue;
            }

            if (i + 2 >= s.Length || !char.IsAsciiHexDigit(s[i + 1]) || !char.IsAsciiHexDigit(s[i + 2])) return null;
            bytes.Add((byte)(Uri.FromHex(s[i + 1]) * 16 + Uri.FromHex(s[i + 2])));
            i += 2;
        }

        return Flush() ? sb.ToString() : null;

        bool Flush()
        {
            if (bytes.Count == 0) return true;
            try
            {
                sb.Append(strict.GetString(bytes.ToArray()));
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            bytes.Clear();
            return true;
        }
    }
}
