// The oldest System WebView the screens work in (android.minWebViewVersion of capacitor.config.ts).
namespace Fs.Shell;

public static class WebViewVersion
{
    public const int MINIMUM = 108;

    public const string TOO_OLD = "FireSim needs a newer version of \"Android System WebView\". Update it in the Play Store, then open FireSim again.";

    /// <summary>False only when the version says it is older: a version that cannot be read is let through.</summary>
    public static bool IsTooOld(string? versionName) =>
        int.TryParse(versionName?.Split('.')[0], out var major) && major < MINIMUM;
}
