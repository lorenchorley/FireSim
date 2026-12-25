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
        public byte[]? Load(string area) => Files.GetValueOrDefault(area);
        public void Save(string area, byte[] file) => Files[area] = file;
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

    /// <summary>
    /// What:  a run without the language model gives a surface with the photo's source and date.
    /// Why:   the feature would need Claude, against the contract.
    /// ELI18: The program makes the walls with its own methods only. It keeps who took the photo and when.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_WithoutReader_GivesSurfaceWithCredit()
    {
        // Arrange
        var shell = new Shell();
        using var s = await Ready(shell);

        // Act
        await s.Run(false);

        // Assert
        Assert.AreEqual(("drawn by the test", "2026-01-15", "none", 0),
            (s.Current?.Header.Photo.Source, s.Current?.Header.Photo.TakenOn, s.Current?.Header.Reading, shell.Claude.Calls), s.Error);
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
    /// What:  after a no, nothing is sent and the surface is still made.
    /// Why:   a no would be read as a yes, or would lose the whole result.
    /// ELI18: You can say no. The program does not send the photo. It still makes the walls.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Run_AnsweredNo_SendsNothingAndGivesSurface()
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
        Assert.AreEqual((0, "none"), (shell.Claude.Calls, s.Current?.Header.Reading), s.Error);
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
        await s.Run(false);
        s.Save();
        using var again = new CliffSession(Scene.Site("grose"), shell);
        again.LoadSaved();
        var loaded = again.Current?.Header.PayloadSha256;

        // Act
        again.Remove();

        // Assert
        Assert.AreEqual((s.Current?.Header.PayloadSha256, 0, null), (loaded, shell.Memory.Files.Count, again.Current));
    }

    /// <summary>
    /// What:  the map gets, under each rim point, the height of the 10 m ground there.
    /// Why:   the rim would be moved by a wrong amount and float.
    /// ELI18: The map needs to know the ground height under the border of the wall.
    /// </summary>
    [TestMethod]
    [TestCategory("Cliffs")]
    public async Task Arrays_OfASurface_HoldTheGroundUnderTheRim()
    {
        // Arrange
        using var s = await Ready(new Shell());
        await s.Run(false);
        var file = s.Current ?? throw new AssertFailedException(s.Error ?? "no surface");

        // Act
        var arrays = CliffArea.Arrays(file, s.Terrain);

        // Assert
        var v = Array.FindIndex(file.Mesh.RimWeight, w => w == 255);
        var under = BitConverter.ToSingle(arrays.Base, v * 4);
        Assert.AreEqual((float)s.Terrain.Height(file.Mesh.Positions[v * 3], file.Mesh.Positions[v * 3 + 1]), under);
    }

    /// <summary>
    /// What:  the mark on the map says that the walls are guessed, and names the source and the date.
    /// Why:   a learner would take the walls for a measurement.
    /// ELI18: The text on the map says that the walls are a guess from a photo.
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
        CollectionAssert.AreEqual(new[] { "Walls guessed from a photo", "A likeness, not a measurement. The fire does not use it.", "Photo: A. Walker, 2026-01-15" }, lines);
    }
}
