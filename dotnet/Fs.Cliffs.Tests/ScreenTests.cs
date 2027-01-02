// The logic of the screen (Fs.Cliffs.App): one run at a time, the question before a photo leaves, stop, save and remove.
using Fs.Cliffs;
using Fs.Cliffs.App;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class ScreenTests
{
    static readonly GeoPoint Eye = new(-33.6286, 150.3116);
    const double Bearing = 146;
    static byte[]? _photo;

    /// <summary>A picture drawn from the terrain itself at the lookout of the study's fit: free to use, and the camera is known.</summary>
    static byte[] Photo()
    {
        var t = Scene.Site("grose");
        var (x, y) = new LocalFrame(t.Grid.Origin).ToLocal(Eye);
        var c = new Camera(new(x, y, t.Height(x, y) + 2), Bearing, -4, 0, 600 / Math.Tan(33 * Math.PI / 180), 1200, 630);
        return _photo ??= Preview.Clay(t, null, c).ToPng();
    }

    sealed class MemoryStore : ICliffStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public readonly Dictionary<string, byte[]> Lines = [];
        public (byte[] Surface, byte[] Walls)? Load(string area) => Files.TryGetValue(area, out var f) ? (f, Lines[area]) : null;
        public void Save(string area, byte[] surface, byte[] walls) => (Files[area], Lines[area]) = (surface, walls);
        public void Remove(string area) => Files.Remove(area);
    }

    sealed class CountingReader : IPhotoReader
    {
        public int Calls;
        public string Name => "recorded answer";
        public string Destination => "a test";

        public Task<PhotoReading> ReadAsync(byte[] png, CancellationToken stop)
        {
            Calls++;
            return Task.FromResult(PhotoReading.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "reading-kanangra-1.json")), Name));
        }
    }

    sealed class Shell : ICliffShell
    {
        public readonly MemoryStore Memory = new();
        public readonly CountingReader Claude = new();
        public ICliffStore Store => Memory;
        public IPhotoReader? Reader() => Claude;
        public IDepthNetwork? Network() => null;
        public DownloadQuestion? NetworkOffer() => null;
        public Task FetchNetwork(Func<DownloadQuestion, Task<bool>> agree, IProgress<double> progress, CancellationToken stop) => Task.CompletedTask;
    }

    static async Task<CliffSession> Ready(Shell shell)
    {
        var s = new CliffSession(Scene.Site("grose"), shell);
        await s.SetPhoto(Photo());
        var (x, y) = new LocalFrame(s.Terrain.Grid.Origin).ToLocal(Eye);
        s.Pick(Picking.Eye);
        s.TapMap(x, y);
        s.Pick(Picking.LookAt);
        s.TapMap(x + 900 * Math.Sin(Bearing * Math.PI / 180), y + 900 * Math.Cos(Bearing * Math.PI / 180));
        s.Source = "drawn by the test";
        s.TakenOn = "2026-01-15";
        return s;
    }

    static async Task<SendQuestion> Question(CliffSession s, Task run)
    {
        for (var i = 0; i < 1200 && s.Send is null && !run.IsCompleted; i++) await Task.Delay(100);
        return s.Send ?? throw new AssertFailedException("No question was asked. " + s.Error);
    }

    static async Task Read(CliffSession s)
    {
        var run = s.Run(true);
        await Question(s, run);
        s.Answer(true);
        await run;
    }

    /// <summary>
    /// What:  a run without the language model finds the camera and puts nothing on the walls.
    /// Why:   the screen would claim detail that no reading of the photo gave.
    /// ELI18: Without Claude the program finds the camera. It does not draw on the walls.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_WithoutReader_FindsCameraAndDrawsNothing()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);

        // Act
        await s.Run(false);

        // Assert
        Assert.AreEqual((true, false, 0), (s.Result is not null, s.Walls is not null, shell.Claude.Calls), s.Error);
    }

    /// <summary>
    /// What:  the reader is not called while the question waits, and is called once after a yes.
    /// Why:   a photo would leave the computer before the user agrees.
    /// ELI18: The program asks first. It sends the photo only after you say yes.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_Asking_CallsTheReaderOnlyAfterYes()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);
        var run = s.Run(true);
        await Question(s, run);
        var before = shell.Claude.Calls;

        // Act
        s.Answer(true);
        await run;

        // Assert
        Assert.AreEqual((0, 1, "recorded answer"), (before, shell.Claude.Calls, s.Current?.Header.Reading), s.Error);
    }

    /// <summary>
    /// What:  after a no, nothing is sent and the camera is still found.
    /// Why:   a no would be read as a yes, or would lose the whole result.
    /// ELI18: You can say no. The program does not send the photo. It still finds the camera.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_AnsweredNo_SendsNothingAndFindsCamera()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);
        var run = s.Run(true);
        await Question(s, run);

        // Act
        s.Answer(false);
        await run;

        // Assert
        Assert.AreEqual((0, true), (shell.Claude.Calls, s.Result is not null), s.Error);
    }

    /// <summary>
    /// What:  a yes is not remembered: the next run asks again.
    /// Why:   one yes would let every later photo leave without a question.
    /// ELI18: The program asks each time.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_AfterAYes_AsksAgain()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);
        var first = s.Run(true);
        await Question(s, first);
        s.Answer(true);
        await first;

        // Act
        var second = s.Run(true);
        var question = await Question(s, second);

        // Assert
        Assert.AreEqual(("a test", 1), (question.Destination, shell.Claude.Calls));
        s.Answer(false);
        await second;
    }

    /// <summary>
    /// What:  a stop while the question waits ends the run with no surface.
    /// Why:   the screen would wait for ever.
    /// ELI18: The Stop button stops the work.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Stop_WhileAsking_EndsWithoutSurface()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);
        var run = s.Run(true);
        await Question(s, run);

        // Act
        s.Stop();
        await run;

        // Assert
        Assert.AreEqual((false, null, 0, "Stopped. Nothing was changed."), (s.Busy, s.Current, shell.Claude.Calls, s.Error));
    }

    /// <summary>
    /// What:  a saved surface comes back for the same area, and is gone after remove.
    /// Why:   the walls would be lost at the next run, or could not be taken away.
    /// ELI18: Save keeps the walls for this area. Remove deletes them.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task SaveAndRemove_OfASurface_ComesBackThenIsGone()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);
        await Read(s);
        s.Save();
        using var again = new CliffSession(Scene.Site("grose"), shell);
        again.LoadSaved();
        var loaded = again.Current?.Header.PayloadSha256;

        // Act
        again.Remove();

        // Assert
        Assert.AreEqual((s.Current?.Header.PayloadSha256, 0, null), (loaded, shell.Memory.Files.Count, again.Current));
    }

    /// <summary>A camera that looks at the study's cliff, and one overhang line across the upper band.</summary>
    static WallLines Lines()
    {
        var t = Scene.Site("grose");
        var (x, y) = new LocalFrame(t.Grid.Origin).ToLocal(Eye);
        var camera = new Camera(new(x, y, t.Height(x, y) + 2), Bearing, -4, 0, 600 / Math.Tan(33 * Math.PI / 180), 1200, 630);
        return new(camera, [], [new([(0.05, 0.5), (0.95, 0.5)], 0.5)], [], []);
    }

    /// <summary>
    /// What:  a line of the reading darkens pixels of the marks where the camera sees ground.
    /// Why:   the walls would show nothing of the photo.
    /// ELI18: A line that Claude reads in the photo appears in the picture of marks.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Make_WithAnOverhang_PaintsMarks()
    {
        // Arrange
        var lines = Lines();

        // Act
        var paint = WallPaint.Make(Scene.Site("grose"), lines);

        // Assert
        Assert.IsGreaterThan(200, paint.Painted);
    }

    /// <summary>
    /// What:  above an overhang of the reading, the wall is asked to stand out.
    /// Why:   without it the photo changes colour only and the outline stays flat.
    /// ELI18: Where the photo has a roof of rock, the wall sticks out.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Make_WithAnOverhang_MovesTheWallOut()
    {
        // Arrange
        var lines = Lines();

        // Act
        var paint = WallPaint.Make(Scene.Site("grose"), lines);

        // Assert
        Assert.IsGreaterThan(128 + 20, paint.Relief.Max());
    }

    /// <summary>
    /// What:  under an overhang of the reading, the wall is asked to go in.
    /// Why:   without it an overhang is a step outward with no hollow under it.
    /// ELI18: Under a roof of rock, the wall goes back.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Make_WithAnOverhang_GoesInUnderIt()
    {
        // Arrange
        var lines = Lines();

        // Act
        var paint = WallPaint.Make(Scene.Site("grose"), lines);

        // Assert
        Assert.IsLessThan(128 - 10, paint.Relief.Min());
    }

    /// <summary>
    /// What:  no mark stands where the camera sees the sky.
    /// Why:   a ridge behind the photo's sky line would get lines that the photo does not show.
    /// ELI18: The program does not draw on the sky.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Make_OverTheSky_PaintsNothing()
    {
        // Arrange
        var lines = Lines() with { Overhangs = [new([(0.05, 0.02), (0.95, 0.02)], 0.5)] };

        // Act
        var paint = WallPaint.Make(Scene.Site("grose"), lines);

        // Assert
        Assert.AreEqual(0, paint.Painted);
    }

    /// <summary>
    /// What:  the saved lines are read back as they were written.
    /// Why:   saved walls would show other detail at the next start, or none.
    /// ELI18: Save and load give the same lines.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Read_OfWrittenLines_GivesTheSameBytes()
    {
        // Arrange
        var bytes = Lines().ToBytes();

        // Act
        var again = WallLines.Read(bytes).ToBytes();

        // Assert
        CollectionAssert.AreEqual(bytes, again);
    }

    /// <summary>
    /// What:  a file that is cut short is refused.
    /// Why:   a damaged file would stop the screen with an unknown error.
    /// ELI18: The program says that a broken file is broken.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Read_OfACutFile_IsRefused()
    {
        // Arrange
        var bytes = Lines().ToBytes()[..^3];

        // Act
        var read = () => { _ = WallLines.Read(bytes); };

        // Assert
        Assert.ThrowsExactly<CliffException>(read);
    }

    /// <summary>
    /// What:  a reading without any line or patch gives nothing to draw.
    /// Why:   the screen would save and announce detail that does not exist.
    /// ELI18: If Claude finds nothing, the walls stay as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void From_AnEmptyReading_IsNull()
    {
        // Arrange
        var reading = new PhotoReading("test", [], [], [], [], "unknown", 0.5);

        // Act
        var lines = WallLines.From(Lines().Camera, reading);

        // Assert
        Assert.IsNull(lines);
    }

    /// <summary>
    /// What:  the mark on the map says that the detail is a likeness, and names the source and the date.
    /// Why:   a learner would take the detail for a measurement.
    /// ELI18: The text on the map says that the lines on the walls are a guess from a photo.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public void Mark_OfAPhoto_SaysGuessSourceAndDate()
    {
        // Arrange
        var photo = new PhotoHeader("A. Walker", "2026-01-15", "unknown", new string('0', 64));

        // Act
        var lines = CliffWords.Mark(photo);

        // Assert
        CollectionAssert.AreEqual(new[] { "Cliff detail read from a photo", "A likeness: places from the photo, depths guessed. The fire does not use it.", "Photo: A. Walker, 2026-01-15" }, lines);
    }
}
