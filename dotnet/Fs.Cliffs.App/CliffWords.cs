// Every sentence of the screen that must stay true (CONTRACT.md section 7; Fs.Cliffs/DESIGN.md section 7: marks M5 and M6 were missed).
using System.Globalization;

namespace Fs.Cliffs.App;

public static class CliffWords
{
    public const string Title = "Cliffs from a photo";

    public const string Likeness = "The ledges and cracks that a photo adds to the walls are a likeness. They are not a measurement.";

    public const string Tests =
        "In tests against cliffs of known shape, what was read from a photo did not make the walls reliably truer than the plain 10 m ground.";

    public const string DrawingOnly =
        "It changes the drawing only: on the walls that the photo sees, ledges stick out and cracks go in by a few metres. " +
        "The fire is calculated on its own 10 m ground, without the photo.";

    public const string MeasuredAndGuessed =
        "Measured: the walls, their height and their lean, from the 10 m height data. Read from the photo: where the ledges, overhangs, " +
        "cracks and plants are. Guessed: how far they stick out or go in, how strong they look, and each shrub.";

    public const string MarkTitle = "Cliff detail read from a photo";

    /// <summary>Said when the photo gives nothing to draw: the map's wall stays.</summary>
    public const string Nothing = "This photo adds nothing to the walls: the map draws them as before.";

    /// <summary>What of the reading is drawn.</summary>
    public static string Drawn(WallLines w) =>
        $"Drawn from the photo, where its camera sees a wall: {Count(w.Ledges.Count, "ledge")}, {Count(w.Overhangs.Count, "overhang")}, " +
        $"{Count(w.Cracks.Count, "crack")}, {Count(w.Regions.Count, "patch of plants or water", "patches of plants or water")}. " +
        "Their places come from the photo; how far they stick out or go in is a guess.";

    private static string Count(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>The lines of the mark on the map.</summary>
    public static string[] Mark(PhotoHeader photo) =>
    [
        MarkTitle,
        "A likeness: places from the photo, depths guessed. The fire does not use it.",
        $"Photo: {(photo.Source == "unknown" ? "source not given" : photo.Source)}, {(photo.TakenOn == "unknown" ? "date not known" : photo.TakenOn)}",
    ];

    /// <summary>The question before a photo leaves the computer.</summary>
    public static string Send(SendQuestion q) =>
        $"This photo will leave this computer. A copy of {q.Width} × {q.Height} pixels ({q.Bytes / 1024:N0} KB), made from the picture alone " +
        $"(no place, date or camera details), goes to {q.Destination}.";

    public static string Fetch(DownloadQuestion q) =>
        $"The depth model {q.ModelId} ({Megabytes(q.Bytes)} MB, licence {q.Licence}) will be downloaded from {q.Host}. " +
        "It then runs on this computer: no photo is sent to it.";

    private static string Megabytes(long bytes) => (bytes / 1e6).ToString("0", CultureInfo.InvariantCulture);

    public static string Camera(CameraHeader c)
    {
        var fit = c.SkylineRmsPx is { } px ? $" The skyline fits to {px.ToString("0.0", CultureInfo.InvariantCulture)} pixels." : "";
        return $"Camera: looks to {c.YawDeg:0}° from north, tilted {c.PitchDeg:0}°, {2 * Math.Atan(c.Width / 2.0 / c.FocalPx) * 180 / Math.PI:0}° wide.{fit}";
    }
}
