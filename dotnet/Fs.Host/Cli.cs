// The flags of the desktop host. Port of desktop/cli.ts.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fs.Host;

public sealed record CliOptions
{
    public int Port { get; set; }
    /// <summary>--lan: every IPv4 interface.</summary>
    public bool Lan { get; set; }
    /// <summary>--lan6: every interface, IPv6 included.</summary>
    public bool Lan6 { get; set; }
    /// <summary>--bind ADDRESS. Null: not given.</summary>
    public string? Bind { get; set; }
    /// <summary>Null: a random code.</summary>
    public string? Code { get; set; }
    public int MaxSessions { get; set; }
    public bool Open { get; set; }
    public string Name { get; set; } = "";
    public List<string> AllowHosts { get; init; } = [];
    public List<string> AllowOrigins { get; init; } = [];
    /// <summary>--allow-app: the origins of the Android and iOS apps.</summary>
    public bool AllowApp { get; set; }
    public int MaxFrameMib { get; set; }
    /// <summary>Null: from the computer's memory and --max-sessions.</summary>
    public int? MaxSessionMib { get; set; }
    public int WorkerHeapMib { get; set; }
    public bool Help { get; set; }
}

public sealed class UsageException(string message) : Exception(message);

public static partial class Cli
{
    public const int DefaultPort = 4300;
    public const int DefaultMaxFrameMib = 128;
    public const int DefaultWorkerHeapMib = 4096;

    /// <summary>At most 4 sessions and always one core left for the host and the browser.</summary>
    public static int DefaultMaxSessions(int cores) => Math.Max(1, Math.Min(4, cores - 1));

    public static readonly string Usage = """
        Usage: Fs.Host.Cli [flags]

          --port N          port to listen on (default 4300; 0 picks a free one)
          --lan             listen on every network interface (IPv4), so a phone on the same network can open the page
                            (default: this computer only, 127.0.0.1)
          --lan6            the same, and over IPv6 too (listens on ::, which on most computers takes IPv4 as well)
          --bind ADDRESS    listen on this one address only (an IPv4 or IPv6 address, such as 192.168.1.20 or ::1);
                            give one of --lan, --lan6 and --bind
          --code CODE       pairing code, 8 to 32 letters and digits (default: a random one of 8)
          --max-sessions N  simulations that may run at once (default: cores - 1, at most 4, at least 1)
          --open            open the page in the default browser (the address it opens has a one-use link in place of the code)
          --name TEXT       the name users see (default: this computer's name)
          --allow-host NAME a name a browser may use to reach this computer, besides an IP address, localhost, this computer's
                            own name and its .local name (repeat it for more): a request that names the host any other way is
                            refused with 421 (DNS rebinding), so a router's name for this computer needs this
          --allow-origin ORIGIN  a page from this origin (scheme://host[:port], exactly: http, https or capacitor, no path) may
                            connect to the engine and read /__firesim/host, besides the page this host serves (repeat it for
                            more). The pairing code is still needed
          --allow-app       the same for the apps (Android: https://localhost, iOS: capacitor://localhost); any app on a phone with
                            that origin may then try the code, so keep the code to yourself. Add --lan for another device to reach this one
          --max-frame-mib N the largest message a page may send, in MiB (default 128; a 6 km scenario is 6.5 MB, a 9 km one at 10 m about 105 MB)
          --max-session-mib N  the most memory one simulation may be expected to need, in MiB: a scenario whose estimate is above it is
                            refused (default: 60% of this computer's memory divided by --max-sessions)
          --worker-heap-mib N  accepted as before and not used: .NET has no heap limit for one thread
          --dist DIR        the folder of the built app (default: dist beside the program)
          --help            this text

        """.ReplaceLineEndings("\n");

    private static int Integer(string flag, string? v, int min, int max)
    {
        if (v is null || !Digits().IsMatch(v)) throw new UsageException($"{flag} needs a whole number.");
        var n = double.Parse(v, CultureInfo.InvariantCulture);
        if (n < min || n > max) throw new UsageException($"{flag} must be from {min} to {max}.");
        return (int)n;
    }

    /// <summary>The host's name as users see it: no control characters, at most 64 characters.</summary>
    public static string CleanName(string s)
    {
        var t = ControlCharacters().Replace(s, " ").Trim();
        return t.Length > 64 ? t[..64] : t;
    }

    public static CliOptions ParseArgs(IReadOnlyList<string> argv, int cores, string hostname)
    {
        var clean = CleanName(hostname);
        var o = new CliOptions
        {
            Port = DefaultPort,
            MaxSessions = DefaultMaxSessions(cores),
            Name = clean.Length > 0 ? clean : "FireSim desktop",
            MaxFrameMib = DefaultMaxFrameMib,
            WorkerHeapMib = DefaultWorkerHeapMib,
        };
        var i = 0;
        while (i < argv.Count)
        {
            var raw = argv[i++];
            var eq = raw.StartsWith("--", StringComparison.Ordinal) ? raw.IndexOf('=') : -1;
            var flag = eq > 0 ? raw[..eq] : raw;
            string? Value() => eq > 0 ? raw[(eq + 1)..] : i < argv.Count ? argv[i++] : null;
            switch (flag)
            {
                case "--port": o.Port = Integer(flag, Value(), 0, 65535); break;
                case "--lan": o.Lan = true; break;
                case "--lan6": o.Lan6 = true; break;
                case "--bind":
                    var v = Value()?.Trim();
                    if (v is { Length: >= 2 } && v[0] == '[' && v[^1] == ']') v = v[1..^1];
                    if (string.IsNullOrEmpty(v) || !Ip.IsIp(v))
                        throw new UsageException("--bind needs an IP address: 127.0.0.1, 0.0.0.0, ::1, :: or the address of one network interface.");
                    o.Bind = v.ToLowerInvariant();
                    break;
                case "--open": o.Open = true; break;
                case "--allow-app": o.AllowApp = true; break;
                case "--help" or "-h": o.Help = true; break;
                case "--max-sessions": o.MaxSessions = Integer(flag, Value(), 1, 256); break;
                case "--max-frame-mib": o.MaxFrameMib = Integer(flag, Value(), 1, 1024); break;
                case "--max-session-mib": o.MaxSessionMib = Integer(flag, Value(), 64, 1_048_576); break;
                case "--worker-heap-mib": o.WorkerHeapMib = Integer(flag, Value(), 64, 1_048_576); break;
                case "--allow-host":
                    o.AllowHosts.Add(Security.NormaliseHostName(Value()) ?? throw new UsageException("--allow-host needs a name of letters, digits, dots and hyphens (no port)."));
                    break;
                case "--allow-origin":
                    var origin = Security.NormaliseOrigin(Value()) ?? throw new UsageException("--allow-origin needs an origin written exactly as scheme://host or scheme://host:port, with the scheme http, https or capacitor, for example https://localhost or http://192.168.1.20:4173 (no path, no *).");
                    if (!o.AllowOrigins.Contains(origin)) o.AllowOrigins.Add(origin);
                    break;
                case "--code":
                    o.Code = Security.NormaliseCode(Value()) ?? throw new UsageException("--code must be 8 to 32 letters and digits.");
                    break;
                case "--name":
                    var name = CleanName(Value() ?? "");
                    if (name.Length == 0) throw new UsageException("--name needs a text.");
                    o.Name = name;
                    break;
                default: throw new UsageException($"Unknown flag {raw}.");
            }
        }
        if ((o.Lan ? 1 : 0) + (o.Lan6 ? 1 : 0) + (o.Bind is not null ? 1 : 0) > 1)
            throw new UsageException("--lan, --lan6 and --bind each say where to listen: give only one of them.");
        return o;
    }

    [GeneratedRegex(@"^[0-9]+\z")]
    private static partial Regex Digits();

    [GeneratedRegex(@"[\u0000-\u001f\u007f]")]
    private static partial Regex ControlCharacters();
}
