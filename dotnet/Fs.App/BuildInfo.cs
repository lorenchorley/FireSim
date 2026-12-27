// What the About block shows about this build, read at build time: the version of package.json (the number the Android
// versionName is set from), the build mode and a build id. From src/ui/buildInfo.ts. The build id of .NET is the commit the
// SDK writes into the assembly, else the module version id.
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fs.App;

public static partial class BuildInfo
{
    public static readonly string APP_VERSION = ReadVersion();

#if DEBUG
    public const bool DEV = true;
#else
    public const bool DEV = false;
#endif

    /// <summary>"production" or "development".</summary>
    public const string BUILD_MODE = DEV ? "development" : "production";

    private static string ReadVersion()
    {
        using var stream = typeof(BuildInfo).Assembly.GetManifestResourceStream("FireSim.package.json")
            ?? throw new InvalidOperationException("package.json is not embedded");
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.GetProperty("version").GetString()!;
    }

    /// <summary>Number and day of a trial version, "beta 1, 27 December 2026", or null. The shell sets it at its start, before the first screen.</summary>
    public static string? Beta { get; set; }

    /// <summary>The version as a person reads it in About.</summary>
    public static string VersionText(string? beta) => beta is null ? APP_VERSION : $"{APP_VERSION} {beta}";

    /// <summary>The text of a trial version from its number and the day of its build (yyyy-MM-dd), null when it has no number.</summary>
    public static string? BetaText(string? number, string? day)
    {
        if (string.IsNullOrEmpty(number)) return null;
        return DateOnly.TryParseExact(day, "yyyy-MM-dd", out var d) ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"beta {number}, {d:d MMMM yyyy}") : $"beta {number}";
    }

    [GeneratedRegex(@"/assets/[^/?#]*-([A-Za-z0-9_-]{8})\.js(?:[?#].*)?\z")]
    private static partial Regex Bundle();

    /// <summary>The content hash in the name of a web bundle file, or null.</summary>
    public static string? BundleHash(string moduleUrl)
    {
        var m = Bundle().Match(moduleUrl);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The hash of a web bundle address, "development" on a development build.</summary>
    public static string BuildId(string moduleUrl, bool dev) => (dev ? null : BundleHash(moduleUrl)) ?? "development";

    /// <summary>The id of this build of the screens: eight characters of its commit, "development" on a Debug build.</summary>
    public static string BuildId()
    {
        if (DEV) return "development";
        var assembly = typeof(BuildInfo).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var plus = version.IndexOf('+');
        return plus >= 0 && version.Length >= plus + 9 ? version.Substring(plus + 1, 8) : assembly.ManifestModule.ModuleVersionId.ToString("N")[..8];
    }
}
