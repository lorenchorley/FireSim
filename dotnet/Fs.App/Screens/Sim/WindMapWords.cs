// The words and the one rule of "Colour the map by speed". From src/ui/screens/sim/windMapWords.ts.
namespace Fs.App.Screens.Sim;

public sealed record WindMapChipState(bool Pressed, bool Disabled, string Reason);

public static class WindMapWords
{
    public const string ChipLabel = "Colour the map by speed";

    /// <summary>The Wind height the Wind speed map follows now, as it is really drawn.</summary>
    public static string HeightNow(LayerState l, SimSnapshot? snapshot) => WindHeights.Shown(WindHeights.MapHeight(l), snapshot?.FireWind is not null);

    /// <summary>A numeric height and a picture with no 3-D wind: the map is empty and its legend says so.</summary>
    public static bool NoDataNow(LayerState l, SimSnapshot? snapshot) =>
        snapshot is not null && WindHeights.MapNoData(HeightNow(l, snapshot), AirFacts.HasAirWind(snapshot.Atmosphere));

    public static string ReasonLine(string reason) => reason.Length > 0 ? $"{ChipLabel}. {reason}." : "";

    /// <summary>What pressing the chip writes: the one overlay key.</summary>
    public static LayerChange Patch(bool on) => new() { Overlay = on ? "windSpeed" : "none" };

    public static WindMapChipState ChipState(string overlay, bool ok, string? reason)
    {
        var pressed = overlay == "windSpeed";
        return new(pressed, !ok && !pressed, ok ? "" : reason ?? "Not available here");
    }

    public static string Subline(string line, string height) =>
        height == "fire" ? line : $"{line}, {(height == "felt" ? "the wind the fire feels" : $"at {GlyphWords.HeightLabel(height)}")}";
}
