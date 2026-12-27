// The whole chain, from a photo to a result file. The application calls this; it asks its questions through callbacks.
namespace Fs.Cliffs;

/// <summary>What the user is asked before a photo leaves the computer.</summary>
/// <param name="Destination">Where the photo goes, in words for the screen.</param>
/// <param name="Bytes">Size of the picture that is sent.</param>
public sealed record SendQuestion(string Destination, int Width, int Height, int Bytes);

public interface IPhotoReader
{
    string Name { get; }
    string Destination { get; }
    Task<PhotoReading> ReadAsync(byte[] png, CancellationToken stop);
}

/// <param name="Eye">Where the photo was taken (user), or null to use the photo's own position.</param>
/// <param name="LookAt">What the middle of the photo shows (user), or null to use the photo's own direction.</param>
/// <param name="HorizontalFieldDeg">Width of the view if the user knows it.</param>
/// <param name="Source">Credit for the photo, as the user typed it.</param>
public sealed record CliffRequest(SiteTerrain Terrain, byte[] PhotoFile, GeoPoint? Eye, GeoPoint? LookAt, IReadOnlyList<MarkedPoint> Points, double? HorizontalFieldDeg = null, double EyeErrorM = 30,
    double EyeHeightM = 2, string Source = "unknown", string Licence = "unknown", DateOnly? TakenOn = null)
{
    public bool AcceptUnsureCamera { get; init; }

    /// <summary>
    /// Also use the relief that the depth network sees. Off, because on drawn scenes with a known shape it made the walls less true, not more
    /// (DESIGN.md, section 7, M6). It gives walls a rough look; none of it is then called "seen".
    /// </summary>
    public bool NetworkRelief { get; init; }
}

public sealed record CliffResult(CliffFile File, PoseResult Pose, DepthFit? Fit, PhotoReading? Reading, IReadOnlyList<string> Notes, Picture Photo, Skyline Sky, IReadOnlyList<MarkedPoint> Points);

public sealed class CliffMaker(IDepthNetwork? network, IPhotoReader? reader = null, Func<SendQuestion, Task<bool>>? maySend = null)
{
    /// <summary>Longest side of the picture that the steps work on, and of the one that is sent to a reader.</summary>
    public const int WorkSide = 1400, SendSide = 1200;

    public async Task<CliffResult> MakeAsync(CliffRequest q, DateOnly today, IProgress<string>? progress = null, CancellationToken stop = default)
    {
        var notes = new List<string>();
        progress?.Report("Reading the photo");
        var facts = Exif.Read(q.PhotoFile);
        var full = Picture.Decode(q.PhotoFile, facts.Orientation);
        var photo = full.LimitedTo(WorkSide);
        double shrink = (double)photo.Width / full.Width;
        var points = q.Points.Select(m => m with { U = m.U * shrink, V = m.V * shrink }).ToList();

        Nearness? near = null;
        if (network is null) notes.Add("There is no depth network: the camera was found from the skyline and the marked points only.");
        else
        {
            progress?.Report("Estimating what is near and far");
            near = (await Task.Run(() => network.Estimate(photo, stop), stop)).ResizedTo(photo.Width, photo.Height);
        }

        progress?.Report("Finding the camera");
        var start = Start(q, facts, photo);
        var sky = Skyline.Find(photo);
        var pose = await Task.Run(() => PoseSolver.Solve(q.Terrain, sky, points, start, photo.Width, photo.Height, near, stop), stop);
        // Before anything is sent or drawn: detail on a wrong wall is worse than no detail.
        if (pose.Refused) throw new CliffException("Nothing was drawn: the camera of this photo could not be found. " + pose.Why);
        if (!pose.Sure)
        {
            if (!q.AcceptUnsureCamera) throw new CliffException("The place and direction of the photo could not be found well enough. " + pose.Why);
            notes.Add("The camera is not sure: " + pose.Why);
        }

        progress?.Report("Looking for cliffs");
        var seen = new DepthBuffer(photo.Width, photo.Height);
        seen.AddTerrain(pose.Camera, q.Terrain, PoseSolver.NearM);
        var cliffs = new CliffFinder(q.Terrain);
        var cells = CliffSurface.ChooseCells(q.Terrain, cliffs, pose.Camera, seen);
        if (cells.Length == 0) throw new CliffException("The photo shows no cliff that the terrain has, or it is too far away.");

        PhotoReading? reading = null;
        if (reader is not null)
        {
            progress?.Report("Asking about rock, plants and ledges");
            reading = await AskAsync(photo, notes, stop);
        }

        DepthFit? fit = null;
        if (near is not null && q.NetworkRelief)
        {
            progress?.Report("Fitting the relief to the terrain");
            fit = DepthFit.Make(near, seen, Usable(photo, sky, reading));
            if (fit.Correlation < DepthFit.MinCorrelation || fit.MedianError > DepthFit.MaxMedianError)
            {
                notes.Add($"The relief does not fit the terrain (correlation {fit.Correlation:0.00}, median error {fit.MedianError:P0}): it was not used.");
                fit = null;
            }
        }

        progress?.Report("Building the surface");
        var mesh = await Task.Run(() => CliffSurface.Build(q.Terrain, cliffs, cells, pose.Camera, seen, fit, reading, stop), stop);
        if (fit is not null) mesh = mesh with { Sure = Array.ConvertAll(mesh.Sure, v => v == Confidence.Seen ? Confidence.PartlySeen : v) };
        if (fit is null && reading is null) notes.Add("Nothing was added to the walls: the surface has the shape of the terrain.");
        var c = pose.Camera;
        static double? Known(double v) => double.IsFinite(v) ? Math.Round(v, 2) : null;
        var file = CliffFile.Create(q.Terrain, mesh,
            new(Clean(q.Source), (q.TakenOn ?? facts.TakenOn)?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "unknown", Clean(q.Licence), photo.PixelSha256()),
            new(c.Position.X, c.Position.Y, c.Position.Z, Camera.Angle360(c.YawDeg), c.PitchDeg, c.RollDeg, c.FocalPx, c.Width, c.Height, Known(pose.SkylineRmsPx), Known(pose.PointsRmsPx)),
            fit is null || near is null ? null : new(near.ModelId, near.Revision, near.Sha256), reading?.Reader ?? "none", today);
        return new(file, pose, fit, reading, notes, photo, sky, points);
    }

    static string Clean(string s) { s = new string([.. s.Where(ch => !char.IsControl(ch))]).Trim(); return s.Length == 0 ? "unknown" : s.Length > 300 ? s[..300] : s; }

    static PoseStart Start(CliffRequest q, PhotoFacts facts, Picture photo)
    {
        var frame = new LocalFrame(q.Terrain.Grid.Origin);
        var place = q.Eye ?? facts.Place ?? throw new CliffException("The photo does not say where it was taken. Show the place on the map.");
        var (x, y) = frame.ToLocal(place);
        if (!q.Terrain.Grid.Contains(x, y)) throw new CliffException("The photo was taken outside the area of this site.");
        Vec3 eye = new(x, y, q.Terrain.Height(x, y) + q.EyeHeightM);
        double? focal = q.HorizontalFieldDeg is { } f ? photo.Width / 2.0 / Math.Tan(f * Math.PI / 360) : facts.FocalPx(photo.Width, photo.Height);
        double yaw, pitch = 0;
        if (q.LookAt is { } at)
        {
            var (ax, ay) = frame.ToLocal(at);
            var c = Camera.LookAt(eye, new(ax, ay, q.Terrain.Height(ax, ay)), 1000, photo.Width, photo.Height);
            yaw = c.YawDeg; pitch = Math.Clamp(c.PitchDeg, -40, 40);
        }
        else yaw = facts.DirectionDeg ?? throw new CliffException("The photo does not say in which direction it looks. Show on the map what it looks at.");
        double error = q.Eye is null ? Math.Clamp(facts.PlaceErrorM ?? 15, 5, 100) : q.EyeErrorM;
        return new(eye, yaw, pitch, focal ?? photo.Width * 0.87, error, focal is not null);
    }

    async Task<PhotoReading?> AskAsync(Picture photo, List<string> notes, CancellationToken stop)
    {
        if (maySend is null) { notes.Add("Nobody was asked whether the photo may be sent, so it was not sent."); return null; }
        var p = photo.LimitedTo(SendSide);
        byte[] png = p.ToPng(); // made from the pixels: no metadata can be in it
        if (!await maySend(new(reader!.Destination, p.Width, p.Height, png.Length))) { notes.Add("The photo was not sent, as you chose."); return null; }
        try { return await reader.ReadAsync(png, stop); }
        catch (CliffException e) { notes.Add(e.Message + " The result was made without it."); return null; }
    }

    /// <summary>Pixels that can be compared with the terrain: below the skyline, and not called sky by the reader.</summary>
    static bool[] Usable(Picture photo, Skyline sky, PhotoReading? reading)
    {
        var use = new bool[photo.Width * photo.Height];
        var regions = reading?.Regions.Where(r => r.Kind == RegionKind.Sky && r.Confidence > 0.5).ToArray() ?? [];
        for (int x = 0; x < photo.Width; x++)
            for (int y = 0; y < photo.Height; y++)
                use[y * photo.Width + x] = !(y < sky.Row[x] + 2) && !regions.Any(r => r.Contains((x + 0.5) / photo.Width, (y + 0.5) / photo.Height));
        return use;
    }
}
