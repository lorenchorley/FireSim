// What a tap on a map icon says and does. From src/ui/screens/sim/markerWords.ts.
namespace Fs.App.Screens.Sim;

public sealed record MarkerIgnition(string Id, string Kind, string Origin, double Time);

public sealed record MarkerSpot(double Time, double Distance);

public sealed record MarkerInsight(string Id, string Kind, string Severity, string Title, double Time);

/// <summary>A MapMarker of src/render/api.ts as the map sends it: "you", "ignition", "spot", "insight" or "home".</summary>
public sealed record MapMarkerData
{
    public required string Kind { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Others { get; init; }
    public MarkerIgnition? Ignition { get; init; }
    public MarkerSpot? Spot { get; init; }
    public bool Marked { get; init; }
    public MarkerInsight? Insight { get; init; }
}

/// <summary>Icon is "user", "ignition", "spot", "danger", "watch", "info" (the map's atlas) or "home".</summary>
public sealed record MarkerPic(string Icon, string? Colour = null);

public sealed record MarkerRow(string Kind, MarkerPic Pic, string Name, string Detail, string? More);

public sealed record TapTarget((double X, double Y) Point, MapMarkerData? Marker);

public static class MarkerWords
{
    /// <summary>MARKER_COLOURS.home of src/render/palette.ts.</summary>
    public const string HomeColour = "#b9532a";

    public static string? StackedLine(double others)
    {
        var n = Math.Floor(others);
        if (!(n > 0)) return null;
        return $"+{n.ToString(System.Globalization.CultureInfo.InvariantCulture)} more {(n == 1 ? "icon" : "icons")} here, zoom in to tell them apart";
    }

    /// <param name="clock">A simulation time as the wall clock of the scenario.</param>
    public static MarkerRow Row(MapMarkerData m, Func<double, string> clock)
    {
        string At(double t) => $"{clock(t)} ({Format.FormatElapsedShort(t)})";
        var more = StackedLine(m.Others);
        switch (m.Kind)
        {
            case "you":
                return new(m.Kind, new("user"), "You are here", $"Your {ThisDevice.Noun}'s position", more);
            case "ignition":
            {
                var ig = m.Ignition!;
                if (ig.Origin == "spot") return new(m.Kind, new("spot"), "Spot fire", $"Spot fire you marked, lit at {At(ig.Time)}", more);
                // The pin of a line or an area stands on its first point, and that is the point the panel then asks about.
                var first = ig.Kind == "point" ? "" : ". The pin is at its first point";
                var name = ig.Kind == "line" ? "Ignition line" : ig.Kind == "area" ? "Ignition area" : "Ignition point";
                return new(m.Kind, new("ignition"), name, $"{(ig.Origin == "backburn" ? "Back-burn" : "Fire")} you marked, lit at {At(ig.Time)}{first}", more);
            }

            case "spot":
            {
                var spot = m.Spot!;
                if (m.Marked) return new(m.Kind, new("spot"), "Spot fire", $"Spot fire you marked, lit at {At(spot.Time)}", more);
                var ahead = spot.Distance >= 5 ? $", {Format.FormatDistance(spot.Distance)} ahead of the front" : "";
                return new(m.Kind, new("spot"), "Spot fire", $"Started by an ember at {At(spot.Time)}{ahead}", more);
            }

            case "insight":
            {
                var ins = m.Insight!;
                var severity = Enum.TryParse<InsightSeverity>(ins.Severity, true, out var s) ? s : InsightSeverity.Info;
                return new(m.Kind, new(ins.Severity), $"{Labels.SEVERITY_LABELS[severity]}: {InsightCardWords.KindLabel(ins.Kind)}", ins.Title, more);
            }

            default:
                return new(m.Kind, new("home", HomeColour), "Home", "One marker per address", more);
        }
    }

    public static double? MarkerTime(MapMarkerData m) => m.Kind switch
    {
        "ignition" => m.Ignition?.Time,
        "spot" => m.Spot?.Time,
        "insight" => m.Insight?.Time,
        _ => null,
    };

    /// <summary>Whether the icon is on the map at the view time. The forecast cards are always on it.</summary>
    public static bool MarkerShownAt(MapMarkerData m, double viewTime, IReadOnlyList<Insight>? forecast = null)
    {
        if (MarkerTime(m) is not { } t) return true;
        if (m.Kind == "insight" && forecast is not null && forecast.Any(f => f.Id != "" && f.Id == m.Insight!.Id)) return true;
        return t <= viewTime + 1;
    }

    /// <summary>In the Why tool an icon under the finger wins; the other tools keep the ground.</summary>
    public static TapTarget? TapTargetOf(ToolId tool, MapMarkerData? marker, (double X, double Y)? ground)
    {
        if (tool == ToolId.Why && marker is not null) return new TapTarget((marker.X, marker.Y), marker);
        return ground is { } g ? new TapTarget(g, null) : null;
    }
}
