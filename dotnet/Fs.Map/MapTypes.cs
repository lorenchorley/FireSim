// The values of the map calls. From src/render/api.ts.
namespace Fs.Map;

public sealed record MapOptions
{
    /// <summary>"3d" (src/render) or "2d" (the map of "?mock=1").</summary>
    public string Kind { get; init; } = "3d";
    /// <summary>"low", "medium", "high" or null to let the view guess.</summary>
    public string? Quality { get; init; }
    public string AssetBase { get; init; } = "_content/Fs.Map/dist/";
    public bool Debug { get; init; }
    /// <summary>The graphical looks to start with (<see cref="MapLooks"/>); none: today's drawing.</summary>
    public string[] Looks { get; init; } = [];
    /// <summary>How to draw; null: today's drawing.</summary>
    public MapPicture? Picture { get; init; }
}

/// <summary>A tap on the map: the screen point and the ground point [x, y] under it (null off the map).</summary>
public sealed record MapTap(double ClientX, double ClientY, double[]? Ground);

public sealed record CameraState(double[] Target, double Distance, double AzimuthDeg, double PolarDeg, double HeadingDeg, string Mode);

public sealed record ViewInsets(double Top = 0, double Right = 0, double Bottom = 0, double Left = 0);

public sealed record BrushPreview(double X, double Y, double Radius, string Colour);

public sealed record MapMarker(string Kind, double X, double Y, System.Text.Json.JsonElement? Others = null);

public sealed record MapStats(double Fps, int DrawCalls, int Triangles);
