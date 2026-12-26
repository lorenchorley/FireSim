// The address of a desktop host that the person types: parse it, and remember it (never the code). From src/ui/desktopAddress.ts.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Fs.App;

/// <summary>Which part of the typed text is wrong.</summary>
public enum AddressProblem { Empty, Scheme, Https, Linklocal, Credentials, Path, Host, Ipv6, Port }

/// <summary>Ok: <see cref="Base"/> is "http://host:port", what the link takes. Otherwise <see cref="Problem"/> says what is wrong.</summary>
public sealed record ParsedAddress
{
    public bool Ok => Problem is null;
    public AddressProblem? Problem { get; init; }
    public string Base { get; init; } = "";
    public string Scheme { get; init; } = "";
    /// <summary>Lower case; an IPv6 address in square brackets.</summary>
    public string Host { get; init; } = "";
    public int Port { get; init; }
    /// <summary>"host:port".</summary>
    public string Shown { get; init; } = "";
}

public static partial class DesktopAddress
{
    /// <summary>The port the desktop host listens on unless it was started with another.</summary>
    public const int DEFAULT_PORT = 4300;

    /// <summary>The preference that holds the address (not the code).</summary>
    public const string ADDRESS_PREF = "desktopAddress";

    // Dot-separated labels of letters, digits and hyphens (none starting or ending with a hyphen).
    [GeneratedRegex(@"^(?=.{1,253}\z)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\z")]
    private static partial Regex Name();

    [GeneratedRegex(@"^([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\z")]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"^([0-9]+|0x[0-9a-f]*)\z")]
    private static partial Regex NumberLabel();

    [GeneratedRegex(@"^[0-9a-f:.]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ipv6Characters();

    [GeneratedRegex(@"^([a-z][a-z0-9+.-]*)://", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GivenScheme();

    [GeneratedRegex(@"^[0-9.]+\z")]
    private static partial Regex DigitsAndDots();

    [GeneratedRegex(@"^[0-9]{1,5}\z")]
    private static partial Regex PortDigits();

    [GeneratedRegex(@"^\[fe[89ab][0-9a-f]:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkLocal();

    [GeneratedRegex(@"[\s\uFEFF]")]
    private static partial Regex Space();

    /// <summary>Four numbers of 0 to 255, none with a leading zero (a browser reads "010" as octal).</summary>
    private static bool ValidIpv4(string host)
    {
        var m = Ipv4().Match(host);
        return m.Success && m.Groups.Values.Skip(1).All(g => (g.Value == "0" || !g.Value.StartsWith('0')) && int.Parse(g.Value, CultureInfo.InvariantCulture) <= 255);
    }

    /// <summary>A name whose last part is a number is read as an IPv4 address by a browser; an "xn--" part may not be a name.</summary>
    private static bool ValidName(string host)
    {
        var labels = host.Split('.');
        return Name().IsMatch(host) && !NumberLabel().IsMatch(labels[^1]) && !labels.Any(l => l.StartsWith("xn--", StringComparison.Ordinal));
    }

    private static bool ValidIpv6(string bracketed)
    {
        var inner = bracketed[1..^1];
        if (!Ipv6Characters().IsMatch(inner) || inner.Count(c => c == ':') < 2) return false;
        return IPAddress.TryParse(inner, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && ValidDotted(inner);
    }

    /// <summary>An IPv4 tail ("::ffff:192.168.1.20") is held to the rule of a browser: four decimal numbers without a leading zero.</summary>
    private static bool ValidDotted(string inner) => !inner.Contains('.') || ValidIpv4(inner[(inner.LastIndexOf(':') + 1)..]);

    private static ParsedAddress Fail(AddressProblem problem) => new() { Problem = problem };

    public static ParsedAddress ParseDesktopAddress(string input)
    {
        var text = input.Trim().Trim('\uFEFF').Trim();
        if (text.Length == 0) return Fail(AddressProblem.Empty);
        if (Space().IsMatch(text)) return Fail(AddressProblem.Host);
        if (text.Contains('@')) return Fail(AddressProblem.Credentials);
        var rest = text;
        const string scheme = "http";
        var given = GivenScheme().Match(rest);
        if (given.Success)
        {
            var s = given.Groups[1].Value.ToLowerInvariant();
            if (s == "https") return Fail(AddressProblem.Https);
            if (s != "http") return Fail(AddressProblem.Scheme);
            rest = rest[given.Length..];
        }

        // The authority ends at the first / ? or #. Only one slash after it is let through.
        var end = rest.AsSpan().IndexOfAny('/', '?', '#');
        var authority = end == -1 ? rest : rest[..end];
        var tail = end == -1 ? "" : rest[end..];
        if (tail != "" && tail != "/") return Fail(AddressProblem.Path);

        string host;
        string? portText = null;
        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']');
            if (close == -1) return Fail(AddressProblem.Host);
            host = authority[..(close + 1)];
            var after = authority[(close + 1)..];
            if (after != "")
            {
                if (!after.StartsWith(':')) return Fail(AddressProblem.Host);
                portText = after[1..];
            }

            if (!ValidIpv6(host)) return Fail(AddressProblem.Host);
            if (LinkLocal().IsMatch(host)) return Fail(AddressProblem.Linklocal);
        }
        else
        {
            if (authority.Count(c => c == ':') > 1) return Fail(AddressProblem.Ipv6); // without brackets it cannot be told from a host and a port
            var i = authority.IndexOf(':');
            host = i == -1 ? authority : authority[..i];
            portText = i == -1 ? null : authority[(i + 1)..];
            if (host.Length == 0) return Fail(AddressProblem.Host);
            if (DigitsAndDots().IsMatch(host))
            {
                if (!ValidIpv4(host)) return Fail(AddressProblem.Host);
            }
            else if (!ValidName(host.ToLowerInvariant())) return Fail(AddressProblem.Host);
        }

        host = host.ToLowerInvariant();

        var port = DEFAULT_PORT;
        if (portText is not null)
        {
            if (!PortDigits().IsMatch(portText)) return Fail(AddressProblem.Port);
            port = int.Parse(portText, CultureInfo.InvariantCulture);
            if (port < 1 || port > 65535) return Fail(AddressProblem.Port);
        }

        var shown = string.Create(CultureInfo.InvariantCulture, $"{host}:{port}");
        return new ParsedAddress { Base = $"{scheme}://{shown}", Scheme = scheme, Host = host, Port = port, Shown = shown };
    }

    /// <summary>The address typed last time, or "". Never throws.</summary>
    public static string LoadAddress(Prefs prefs)
    {
        var v = prefs.GetPref(ADDRESS_PREF, "");
        return ParseDesktopAddress(v).Ok ? v : "";
    }

    /// <summary>Only an address that parses is stored, and never the code.</summary>
    public static void SaveAddress(Prefs prefs, string text)
    {
        var t = text.Trim();
        if (ParseDesktopAddress(t).Ok) prefs.SetPref(ADDRESS_PREF, t);
    }
}
