// Every sentence of the screen that must stay true (CONTRACT.md section 7; Fs.Cliffs/DESIGN.md section 7: marks M5 and M6 were missed).
using System.Globalization;

namespace Fs.Cliffs.App;

public static class CliffWords
{
    public const string Title = "Cliffs from a photo";

    public const string Likeness = "The walls are a likeness guessed from a photo. They are not a measurement.";

    public const string Tests =
        "In tests against cliffs of known shape, the guessed ledges did not make the walls reliably truer than the plain 10 m ground.";

    public const string DrawingOnly = "It changes the drawing only. The fire is calculated on the 10 m ground, without these walls.";

    public const string MarkTitle = "Walls guessed from a photo";

    /// <summary>The lines of the mark on the map.</summary>
    public static string[] Mark(PhotoHeader photo) =>
    [
        MarkTitle,
        "A likeness, not a measurement. The fire does not use it.",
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

    /// <summary>What the surface holds, by how sure each part is.</summary>
    public static string Shares(SharesHeader s) =>
        s.Seen + s.PartlySeen + s.Invented <= 0
            ? "Nothing was added to the walls: they have the shape of the 10 m ground, drawn finer."
            : $"Of the reshaped points: seen {Percent(s.Seen)}, partly seen {Percent(s.PartlySeen)}, invented {Percent(s.Invented)}. " +
              "“Seen” means that the photo shows the place, not that its depth was measured.";

    private static string Percent(double share) => (share * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

    public static string Camera(CameraHeader c)
    {
        var fit = c.SkylineRmsPx is { } px ? $" The skyline fits to {px.ToString("0.0", CultureInfo.InvariantCulture)} pixels." : "";
        return $"Camera: looks to {c.YawDeg:0}° from north, tilted {c.PitchDeg:0}°, {2 * Math.Atan(c.Width / 2.0 / c.FocalPx) * 180 / Math.PI:0}° wide.{fit}";
    }
}
