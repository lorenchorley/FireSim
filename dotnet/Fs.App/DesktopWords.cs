// The words of the desktop engine: the Setup row, the label of a run on the desktop, the closed link. From src/ui/desktopWords.ts.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fs.App;

public static partial class DesktopWords
{
    public const string ENGINE_LABEL = "Engine";
    public const string ENGINE_THIS_DEVICE = "This device";
    public const string CODE_LABEL = "Desktop code";
    public const string CODE_PLACEHOLDER = "The code the desktop shows";
    public const string ADDRESS_LABEL = "Desktop address";
    public const string ADDRESS_PLACEHOLDER = "192.168.1.20";
    /// <summary>The second chip before the desktop has said who it is.</summary>
    public const string ENGINE_DESKTOP = "Desktop";
    public const string ENGINE_ANOTHER_COMPUTER = "Desktop (another computer)";

    public const string RUNNING_ON_DESKTOP = "Running on the desktop";
    public const string CLOSED_LINK = "The desktop connection closed.";

    public const string CONTINUE_HERE = "Continue on this device";
    /// <summary>The same action while a finer Desktop detail is chosen: this device would build the standard detail.</summary>
    public const string CONTINUE_STANDARD = "Continue at the standard detail";
    public static string ContinueStandardNote(DesktopDetailLevel level) =>
        $"This device would not build the {(level == DesktopDetailLevel.Finer ? "Finer" : "Finest")} level: it runs the standard detail.";
    public const string RESTARTED_HERE = "Running on this device again, from the start.";
    public const string CONTINUE_BUSY = "Starting on this device…";
    public static string CONTINUE_FAILED => $"This device could not start the run. {ThisDevice.TapTitle} to try again.";
    public static string CLOSED_LINK_HELP =>
        $"{ThisDevice.TapTitle} “Continue on this device” to run this scenario again here, from the start, with the fires and changes you marked. If this device cannot run the finer grid of this run, the button offers the standard detail instead. Until then the view keeps what the desktop had computed. Or open the menu (top left) and start a new scenario.";

    /// <summary>The sentence under the Engine chips.</summary>
    public static class ENGINE_HINT
    {
        public const string Device = "The simulation runs on this device.";
        public const string DesktopLink = "The simulation runs on the desktop computer. The code came with the link you opened.";
        public const string DesktopCode = "The simulation runs on the desktop computer. Type the code the desktop shows.";
        public const string DesktopAddress = "The simulation runs on another computer on this network. Type the address and the code the desktop shows. The link is not encrypted: use a network you trust.";
        public const string Connecting = "Connecting to the desktop…";
    }

    /// <summary>What went wrong, said next to the code box.</summary>
    public static class ENGINE_PROBLEM
    {
        public const string NeedsCode = "Type the code the desktop shows, then build again.";
        public const string Refused = "The desktop did not accept that code. Check the code it shows and type it again. After several wrong tries it waits about a minute.";
        public const string RateLimited = "The desktop is waiting before it takes another code. Try again in about a minute.";
        public const string Unreachable = "Could not reach the desktop. Check that it is still running, then try again.";
        public const string NoLink = "The desktop connection is not open. Go back to Setup and try again.";
        public const string NeedsAddress = "Type the desktop’s address, for example 192.168.1.20, then build again.";
        public const string NoAnswer = "No desktop answered at that address. Check that it is running with --lan and --allow-app, and that this device is on the same network.";
        public const string NotAllowed = "The desktop is there but did not let this app connect. Start it with --allow-app (or with --allow-origin for this page), then try again.";
        public const string NoSession = "The desktop has no free session. Close a run on it, or start it with more --max-sessions, then try again.";
    }

    /// <summary>What is wrong with a typed address, said next to the box.</summary>
    public static readonly IReadOnlyDictionary<AddressProblem, string> ADDRESS_PROBLEM = new Dictionary<AddressProblem, string>
    {
        [AddressProblem.Empty] = ENGINE_PROBLEM.NeedsAddress,
        [AddressProblem.Scheme] = "The address can start with http:// or with nothing at all. Other kinds of address do not work here.",
        [AddressProblem.Https] = "The desktop does not take an https:// address. Leave that part out, for example 192.168.1.20.",
        [AddressProblem.Linklocal] = "An address that starts with fe80 cannot be used here. Use an address like 192.168.1.20, or the computer’s name.",
        [AddressProblem.Credentials] = "Leave out any user name and password. Type only the address, for example 192.168.1.20.",
        [AddressProblem.Path] = "Type only the address and, if it has one, the port, for example 192.168.1.20:4300. Leave out anything after it.",
        [AddressProblem.Host] = "That does not look like a computer’s address. Use numbers like 192.168.1.20, or the computer’s name.",
        [AddressProblem.Ipv6] = "Put an IPv6 address in square brackets, for example [fd00::20].",
        [AddressProblem.Port] = "The port must be a number from 1 to 65535. The desktop uses 4300 unless it was started with another.",
    };

    /// <summary>The app and the desktop speak different versions of the link.</summary>
    public static string VersionProblem(int? page, int? host)
    {
        var numbers = page is not null && host is not null ? Inv($" (this app speaks version {page}, the desktop version {host})") : "";
        return $"This app and the desktop do not speak the same version of the link{numbers}. Update the app or the desktop host.";
    }

    private const int NAME_MAX = 40;
    private const int CHIP_NAME_MAX = 24;

    [GeneratedRegex(@"[\u0000-\u001f\u007f-\u009f]")]
    private static partial Regex Controls();

    [GeneratedRegex(@"[\s\uFEFF]+")]
    private static partial Regex Spaces();

    /// <summary>A computer name the app can show: no control characters, one line, not too long.</summary>
    public static string CleanName(string name, int max = NAME_MAX)
    {
        var t = Spaces().Replace(Controls().Replace(name, " "), " ").Trim(' ');
        if (t.Length == 0) return "this computer";
        return t.Length > max ? $"{t[..(max - 1)].TrimEnd(' ')}…" : t;
    }

    public static string CoresWords(int n) => Inv($"{n} {(n == 1 ? "core" : "cores")}");

    /// <summary>The second chip: "Desktop" until the desktop has welcomed the app, then its name and cores.</summary>
    public static string DesktopChoiceLabel(HostName? h, bool typed = false) =>
        h is null ? (typed ? ENGINE_ANOTHER_COMPUTER : ENGINE_DESKTOP) : $"Desktop ({CleanName(h.Name, CHIP_NAME_MAX)}, {CoresWords(h.Cores)})";

    /// <summary>The engine row of the debug statistics for a run on the desktop.</summary>
    public static string EngineWhereText(string name, int cores, string node, double? rttMs, bool closed, bool restarted = false)
    {
        // The old host sends the version of Node alone ("v22.11.0"); the C# host sends ".NET 11.0.1", which says it all.
        var runtime = CleanName(node, 20);
        if (!runtime.StartsWith(".NET", StringComparison.Ordinal)) runtime = $"Node {runtime}";
        var who = $"Desktop {CleanName(name)}, {CoresWords(cores)}, {runtime}";
        if (restarted) return "This device (the run was started again here, from the start, after the desktop connection closed)";
        if (closed) return $"{who} (the connection closed)";
        var link = rttMs is double rtt && double.IsFinite(rtt)
            ? (rtt < 10 ? rtt.ToString("F1", CultureInfo.InvariantCulture) : Math.Floor(rtt + 0.5).ToString(CultureInfo.InvariantCulture)) + " ms"
            : "not measured yet";
        return $"{who}, link {link}";
    }

    private static string Inv(FormattableString s) => FormattableString.Invariant(s);
}
