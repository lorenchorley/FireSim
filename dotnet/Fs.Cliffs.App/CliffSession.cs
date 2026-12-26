// The steps of the screen as logic without a page: the photo, the places shown on the map, one run of the finder at a time with
// its questions, and the surface of the area (kept, saved, removed). The component draws this.
using System.Globalization;

namespace Fs.Cliffs.App;

public enum Picking { None, Eye, LookAt, PhotoPoint, MapPoint }

public sealed class CliffSession(SiteTerrain terrain, ICliffShell shell, TimeProvider? clock = null) : IDisposable
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private CancellationTokenSource? _stop;
    private TaskCompletionSource<bool>? _answer;

    /// <summary>Something that the screen shows has changed. It may come on any thread.</summary>
    public event Action? Changed;

    public SiteTerrain Terrain { get; } = terrain;

    // The photo
    public byte[]? Photo { get; private set; }
    public PhotoFacts Facts { get; private set; } = PhotoFacts.None;
    /// <summary>The photo turned upright, small, as a PNG for the screen.</summary>
    public byte[]? PhotoView { get; private set; }
    public int PhotoWidth { get; private set; }
    public int PhotoHeight { get; private set; }

    // What the user says about it
    public GeoPoint? Eye { get; private set; }
    public GeoPoint? LookAt { get; private set; }
    public List<MarkedPoint> Points { get; } = [];
    /// <summary>A point clicked in the photo that waits for its place on the map (pixels of the whole photo).</summary>
    public (double U, double V)? PendingPoint { get; private set; }
    public Picking Picking { get; private set; }
    public string Source { get; set; } = "";
    public string Licence { get; set; } = "";
    public string TakenOn { get; set; } = "";
    public bool AcceptUnsure { get; set; }
    /// <summary>How wide the photo sees, in degrees, when the user knows it; else empty.</summary>
    public string Field { get; set; } = "";

    // The work
    public bool Busy { get; private set; }
    public string Progress { get; private set; } = "";
    public SendQuestion? Send { get; private set; }
    public DownloadQuestion? Fetch { get; private set; }
    public string? Error { get; private set; }
    public CliffResult? Result { get; private set; }
    /// <summary>The photo with the skyline that was found (red), the horizon of the terrain (blue) and the matched points.</summary>
    public byte[]? ResultView { get; private set; }

    // What is drawn on the area's walls: the file with the photo's credit, and the lines of its reading (null: nothing to draw).
    public CliffFile? Current { get; private set; }
    public WallLines? Walls { get; private set; }
    public bool Saved { get; private set; }

    /// <summary>Raised when <see cref="Current"/> changes: draw <see cref="Walls"/>, or take the marks away when null.</summary>
    public event Action? SurfaceChanged;

    /// <summary>The surface kept beside this area, if there is one and it still belongs to the ground.</summary>
    public void LoadSaved()
    {
        try
        {
            if (shell.Store.Load(Terrain.Site) is not var (surface, walls)) return;
            var file = CliffFile.Read(surface, Terrain);
            (Current, Walls) = (file, WallLines.Read(walls));
            Saved = true;
            SurfaceChanged?.Invoke();
        }
        catch (Exception e) when (e is CliffException or IOException or UnauthorizedAccessException)
        {
            Error = e is CliffException ? e.Message : "The saved surface could not be read.";
        }

        Changed?.Invoke();
    }

    public async Task SetPhoto(byte[] file)
    {
        Stop();
        (Photo, PhotoView, Result, ResultView, Error, Eye, LookAt, PendingPoint, AcceptUnsure) = (null, null, null, null, null, null, null, null, false);
        Points.Clear();
        Picking = Picking.None;
        try
        {
            var read = await Task.Run(() =>
            {
                var facts = Exif.Read(file);
                var full = Picture.Decode(file, facts.Orientation);
                return (facts, full.Width, full.Height, View: full.LimitedTo(900).ToPng());
            });
            (Photo, Facts, PhotoWidth, PhotoHeight, PhotoView) = (file, read.facts, read.Width, read.Height, read.View);
            // A new photo: nothing of the one before is kept.
            (Source, Licence, Field) = ("", "", "");
            TakenOn = read.facts.TakenOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        }
        catch (CliffException e)
        {
            Error = e.Message;
        }

        Changed?.Invoke();
    }

    public void Pick(Picking what)
    {
        Picking = what;
        if (what != Picking.MapPoint) PendingPoint = null;
        Changed?.Invoke();
    }

    /// <summary>A click in the photo, as parts of its width and height.</summary>
    public void TapPhoto(double across, double down)
    {
        if (Picking != Picking.PhotoPoint) return;
        PendingPoint = (Math.Clamp(across, 0, 1) * PhotoWidth, Math.Clamp(down, 0, 1) * PhotoHeight);
        Picking = Picking.MapPoint;
        Changed?.Invoke();
    }

    /// <summary>A tap on the map, in local metres of the area. False when no step waits for one.</summary>
    public bool TapMap(double x, double y)
    {
        if (Picking is Picking.None or Picking.PhotoPoint) return false;
        if (!Terrain.Grid.Contains(x, y))
        {
            Error = "That place is outside the area.";
        }
        else
        {
            Error = null;
            var place = new LocalFrame(Terrain.Grid.Origin).ToGeo(x, y);
            if (Picking == Picking.Eye) Eye = place;
            else if (Picking == Picking.LookAt) LookAt = place;
            else if (PendingPoint is { } p) Points.Add(new(p.U, p.V, x, y));
            (Picking, PendingPoint) = (Picking.None, null);
        }

        Changed?.Invoke();
        return true;
    }

    public void RemovePoint(int index)
    {
        Points.RemoveAt(index);
        Changed?.Invoke();
    }

    /// <summary>Where the photo was taken: shown by the user, else what the photo itself says.</summary>
    public GeoPoint? EyePlace => Eye ?? Facts.Place;

    /// <summary>What is still missing before the camera can be looked for.</summary>
    public string? Missing =>
        Photo is null ? "Choose a photo."
        : EyePlace is null ? "Show on the map where the photo was taken."
        : LookAt is null && Points.Count == 0 && Facts.DirectionDeg is null ? "Show on the map what the photo looks at, or match a point."
        : null;

    private CliffRequest Request()
    {
        var look = LookAt;
        if (look is null && Points.Count > 0) look = new LocalFrame(Terrain.Grid.Origin).ToGeo(Points.Average(p => p.X), Points.Average(p => p.Y));
        DateOnly? day = DateOnly.TryParseExact(TakenOn.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        double? field = double.TryParse(Field.Trim(), CultureInfo.InvariantCulture, out var f) && f is >= 5 and <= 150 ? f : null;
        return new(Terrain, Photo!, Eye, look, [.. Points], field, Source: Source, Licence: Licence, TakenOn: day) { AcceptUnsureCamera = AcceptUnsure };
    }

    /// <summary>
    /// Finds the camera and builds the surface. With <paramref name="ask"/>, the reading of the photo by the language model is part of
    /// it, and <see cref="Send"/> holds the question until <see cref="Answer"/> is called: nothing is sent before a yes.
    /// </summary>
    public async Task Run(bool ask)
    {
        if (Busy || Missing is not null) return;
        var request = Request();
        var reader = ask ? shell.Reader() : null;
        Begin();
        try
        {
            var stop = _stop!.Token;
            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
            var (result, view) = await Task.Run(async () =>
            {
                var network = shell.Network();
                try
                {
                    var maker = new CliffMaker(network, reader, reader is null ? null : q => Ask(() => Send = q, stop));
                    var made = await maker.MakeAsync(request, today, new Sink(Report), stop);
                    var horizon = PoseSolver.HorizonLine(Terrain, made.Pose.Camera);
                    var lines = Preview.PhotoWithLines(made.Photo, made.Sky, horizon, made.Points, made.Reading);
                    return (made, lines.LimitedTo(900).ToPng());
                }
                finally
                {
                    (network as IDisposable)?.Dispose();
                }
            }, stop);
            stop.ThrowIfCancellationRequested();
            (Result, ResultView) = (result, view);
            // A run that reads nothing leaves what is on the walls as it was.
            if (WallLines.From(result.Pose.Camera, result.Reading) is { } walls) (Current, Walls, Saved) = (result.File, walls, false);
            SurfaceChanged?.Invoke();
        }
        catch (OperationCanceledException)
        {
            Error = "Stopped. Nothing was changed.";
        }
        catch (CliffException e)
        {
            Error = e.Message;
        }
        finally
        {
            End();
        }
    }

    public async Task FetchNetwork()
    {
        if (Busy) return;
        Begin();
        try
        {
            var stop = _stop!.Token;
            await shell.FetchNetwork(q => Ask(() => Fetch = q, stop), new SinkShare(v => Report($"Downloading the depth model: {v:P0}")), stop);
        }
        catch (OperationCanceledException)
        {
            Error = "Stopped. The depth model was not kept.";
        }
        catch (CliffException e)
        {
            Error = e.Message;
        }
        finally
        {
            End();
        }
    }

    private Task<bool> Ask(Action show, CancellationToken stop)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answer = answer;
        stop.Register(() => answer.TrySetCanceled(stop));
        show();
        Changed?.Invoke();
        return answer.Task;
    }

    /// <summary>The user's answer to <see cref="Send"/> or <see cref="Fetch"/>.</summary>
    public void Answer(bool yes)
    {
        var answer = _answer;
        (_answer, Send, Fetch) = (null, null, null);
        answer?.TrySetResult(yes);
        Changed?.Invoke();
    }

    private void Begin()
    {
        _stop?.Dispose();
        _stop = new CancellationTokenSource();
        (Busy, Error, Progress, Picking, PendingPoint) = (true, null, "Starting", Picking.None, null);
        Changed?.Invoke();
    }

    private void Report(string step)
    {
        Progress = step;
        Changed?.Invoke();
    }

    private void End()
    {
        (Busy, Send, Fetch, _answer, Progress) = (false, null, null, null, "");
        Changed?.Invoke();
    }

    public void Stop() => _stop?.Cancel();

    public void Save()
    {
        if (Current is null || Walls is null) return;
        try
        {
            shell.Store.Save(Terrain.Site, Current.ToBytes(), Walls.ToBytes());
            (Saved, Error) = (true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = "The surface could not be saved.";
        }

        Changed?.Invoke();
    }

    /// <summary>Takes the surface off the map and away from the disk.</summary>
    public void Remove()
    {
        try
        {
            shell.Store.Remove(Terrain.Site);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = "The saved surface could not be removed.";
            Changed?.Invoke();
            return;
        }

        (Current, Walls, Result, ResultView, Saved) = (null, null, null, null, false);
        SurfaceChanged?.Invoke();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Stop();
        _stop?.Dispose();
        _stop = null;
    }

    /// <summary>Reports at once, on the thread that calls: Progress&lt;T&gt; would post, and a late step could overwrite the end.</summary>
    private sealed class Sink(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private sealed class SinkShare(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
