// The other ways to look at the open map (heat camera, heat lens, training lines, helicopter): which are offered, and the words of their key.
// They are looks of the map (MapLooks, LookControl.View) and change the picture only, or the place of the camera.
using Fs.Map;

namespace Fs.App.Screens.Sim;

public static class ViewKey
{
    public const string Heat = "h20";
    public const string Lens = "j19";
    public const string Lines = "j20";
    public const string Helicopter = "j18";

    /// <summary>The scale of bridge/looks/camera/heatGlsl.ts (heatColour), from cool to hot.</summary>
    public const string HeatRamp = "linear-gradient(to right,#000 0%,#383b3d 20%,#7f878d 45%,#a0a9ae 55%,#eebd4a 66%,#ff8a21 77%,#ffbf83 87%,#fff7e6 96%)";

    /// <summary>The colours of the lines in bridge/looks/camera/linesLook.ts.</summary>
    public const string NowColour = "#ff6b14";
    public const string PastColour = "#f2e6cc";

    /// <summary>The views that can be opened: on a computer with the 3-D map.</summary>
    public static IReadOnlyList<MapLook> Offered(bool computer, string mapKind) =>
        computer && mapKind != "2d" ? [.. MapLooks.All.Where(l => l.Built && l.Control == LookControl.View)] : [];

    public static string Icon(string id) => id switch { Heat => "flame", Lens => "crosshair", Helicopter => "compass", _ => "line" };

    private static readonly int[] Steps = [1, 2, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440];

    /// <summary>Minutes between two lines of the past at a time of the simulation (s): the same rule as lineStep in linesLook.ts.</summary>
    public static int LineStep(double time) => Steps.FirstOrDefault(m => time / 60 / m <= 6, Steps[^1]);

    public static string PastWords(double time)
    {
        var m = LineStep(time);
        return m < 60 ? $"Where it was, every {(m == 1 ? "minute" : $"{m} minutes")}" : $"Where it was, every {(m == 60 ? "hour" : $"{m / 60} hours")}";
    }

    /// <summary>The map does not draw this view now, because a coloured layer is on. The helicopter moves the camera only, so it flies over every layer.</summary>
    public static bool Hidden(string id, LayerState l) => id != Helicopter && ColoursShown(l);

    /// <summary>True while the map shows colours that have a key of their own: then no view is drawn (coloursShown in cameraInside.ts).</summary>
    public static bool ColoursShown(LayerState l) => l.Overlay != OverlayKind.None || l.CrossSection.Enabled || (l.Vegetation && l.CanopyStyle == "coded") || l.Zones;
}
