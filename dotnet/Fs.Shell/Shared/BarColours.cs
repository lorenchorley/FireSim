// The colours behind the status bar and the navigation bar (ThemeChrome of the screens, src/ui/settings.ts).
using Fs.App;

namespace Fs.Shell;

public sealed record BarColours(int StatusBar, int NavigationBar, int Background, bool DarkStatusIcons, bool DarkNavigationIcons)
{
    public static BarColours Of(Settings settings, bool systemDark)
    {
        var c = SettingsModel.ResolveAppearance(settings, systemDark).Chrome;
        return new(Argb(c.StatusBar), Argb(c.NavigationBar), Argb(c.Background), c.StatusBarIcons == "dark", c.NavigationBarIcons == "dark");
    }

    /// <summary>"#rrggbb" as an opaque Android colour.</summary>
    public static int Argb(string hex) => unchecked((int)(0xff000000u | Convert.ToUInt32(hex.TrimStart('#'), 16)));
}
