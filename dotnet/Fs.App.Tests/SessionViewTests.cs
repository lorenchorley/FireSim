// The session's view of the map (SessionView of Fs.App/Screens/Sim/SimContext.cs): what it tells the Air slice recorder of
// the page, against a page that only notes what it is asked.
using Fs.App.Screens.Sim;
using Fs.Map;
using Microsoft.JSInterop;

namespace Fs.App.Tests;

[TestClass]
public sealed class SessionViewTests
{
    private static readonly LayerState Held = new() { CrossSection = new CrossSection { Enabled = true, A = (0, 0), B = (100, 0) } };

    private static async Task<(ISliceRecording Recording, List<string> Asked)> Make(LayerState layers)
    {
        var page = new Page();
        var view = await SceneView.Create(page, new object(), new MapOptions());
        ISessionView session = new SessionView(view, new FrameEncoder(), () => layers);
        return (session.SliceRecording!, page.Asked);
    }

    /// <summary>
    /// What:  a picture of the engine goes to the recorder of the page while a line is held.
    /// Why:   "Keep this line" would record nothing: the status would wait for the next picture for ever.
    /// ELI18: You keep a line. The program gives each new picture to the recorder.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Record_LineHeld_SendsThePictureToTheRecorder()
    {
        // Arrange
        var (recording, asked) = await Make(Held);

        // Act
        recording.Record(global::Fs.App.Tests.Make.Snapshot(60));

        // Assert
        CollectionAssert.Contains(asked, "recordSlice");
    }

    /// <summary>
    /// What:  nothing is sent to the recorder while a preset sets the line.
    /// Why:   every picture would cross to the page twice, for a recording that the map never makes.
    /// ELI18: The line moves with the wind. The program does not record it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Record_LivePreset_SendsNothing()
    {
        // Arrange
        var (recording, asked) = await Make(Held with { CrossSection = Held.CrossSection with { Preset = "along" } });

        // Act
        recording.Record(global::Fs.App.Tests.Make.Snapshot(60));

        // Assert
        CollectionAssert.DoesNotContain(asked, "recordSlice");
    }

    /// <summary>
    /// What:  nothing is sent to the recorder while the slice is off.
    /// Why:   every picture would cross to the page twice although nobody looks at a slice.
    /// ELI18: The slice is off. The program does not record it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Record_SliceOff_SendsNothing()
    {
        // Arrange
        var (recording, asked) = await Make(Held with { CrossSection = Held.CrossSection with { Enabled = false } });

        // Act
        recording.Record(global::Fs.App.Tests.Make.Snapshot(60));

        // Assert
        CollectionAssert.DoesNotContain(asked, "recordSlice");
    }

    /// <summary>
    /// What:  a cut of the history reaches the recorder.
    /// Why:   after an edit of the past the slice would show air from a run that no longer exists.
    /// ELI18: You change the past. The recorder forgets the pictures that came after.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task TruncateAfter_ATime_TellsTheRecorder()
    {
        // Arrange
        var (recording, asked) = await Make(Held);

        // Act
        recording.TruncateAfter(60);

        // Assert
        CollectionAssert.Contains(asked, "truncateSliceRecording");
    }

    /// <summary>
    /// What:  a new run empties the recorder.
    /// Why:   the slice of the new run would show the air of the old one.
    /// ELI18: You start again. The recorder starts empty.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Clear_ARecording_TellsTheRecorder()
    {
        // Arrange
        var (recording, asked) = await Make(Held);

        // Act
        recording.Clear();

        // Assert
        CollectionAssert.Contains(asked, "clearSliceRecording");
    }

    /// <summary>
    /// What:  the recorder of the page holds the pictures of the history, from the moment the line is kept, in every order of events.
    /// Why:   a person who keeps a line and finds a part missing has lost the run: the engine does not make the pictures again.
    /// ELI18: You keep a line. You jump, you change the past, you play fast. The recorder still has every picture of the run.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("kept before the first picture")]
    [DataRow("kept between two pictures")]
    [DataRow("jump back, then play on")]
    [DataRow("the past changes, the engine runs again")]
    [DataRow("line kept while a past time is shown")]
    [DataRow("many pictures at once at 300 x")]
    [DataRow("pictures skipped by the engine")]
    public async Task Record_AnyOrderOfEvents_RecorderHoldsThePicturesOfTheHistory(string order)
    {
        // Arrange
        var (page, engine, session, keep) = await Run(1e9);
        var since = 0.0;
        void Kept(double next) => (since, _) = (next, keep());

        // Act
        switch (order)
        {
            case "kept before the first picture":
                Kept(0);
                engine.History(600);
                break;
            case "kept between two pictures":
                engine.History(600);
                engine.EmitStatus(630, true, 120, 1200);
                Kept(660);
                engine.Produced(660);
                engine.Produced(720);
                break;
            case "jump back, then play on":
                Kept(0);
                engine.History(1200);
                session.Seek(300);
                session.Play();
                engine.ProduceAll();
                break;
            case "the past changes, the engine runs again":
                Kept(0);
                engine.History(1200);
                session.Seek(630);
                session.Ignite(global::Fs.App.Tests.Make.Mark("late"));
                engine.Rewind(630);
                engine.Produced(660);
                engine.Produced(720);
                break;
            case "line kept while a past time is shown":
                engine.History(1200);
                session.Seek(300);
                Kept(1260);
                session.Play();
                engine.Produced(1260);
                engine.Produced(1320);
                break;
            case "many pictures at once at 300 x":
                Kept(0);
                engine.Produced(0);
                session.SetSpeed(300);
                session.Play();
                engine.ProduceAll();
                break;
            case "pictures skipped by the engine":
                Kept(0);
                foreach (var t in new double[] { 0, 60, 240, 300, 480, 600 }) engine.Produced(t);
                break;
        }

        // Assert
        var history = session.Snapshots.Times().Where(t => t >= since).ToArray();
        Assert.IsGreaterThan(1, history.Length, "the order made pictures after the line was kept");
        CollectionAssert.AreEqual(history, page.Recorded);
    }

    /// <summary>
    /// What:  the recorder keeps its pictures when the history drops every second one to save memory.
    /// Why:   the recording exists for the air between the pictures that the history keeps; it would go with them.
    /// ELI18: The history is full and throws pictures away. The recorder does not lose them.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Record_HistoryDropsPictures_RecorderKeepsThem()
    {
        // Arrange
        var (page, engine, session, keep) = await Run(20_000);
        keep();

        // Act
        engine.History(7200);

        // Assert
        Assert.IsGreaterThan(0, session.Snapshots.ThinnedCount, "the history dropped pictures");
        Assert.HasCount(121, page.Recorded);
    }

    /// <summary>A session with the scripted engine on the real view of the map; keep() holds the line.</summary>
    private static async Task<(Page Page, FakeEngine Engine, SimSession Session, Func<bool> Keep)> Run(double maxBytes)
    {
        var page = new Page();
        var layers = new LayerState();
        var engine = new FakeEngine();
        var view = new SessionView(await SceneView.Create(page, new object(), new MapOptions()), new TimeOnly(), () => layers);
        var session = new SimSession(global::Fs.App.Tests.Make.Scenario(), engine, view, new ManualFrames(), new SimSessionOptions { MaxBytes = maxBytes });
        await session.Start();
        return (page, engine, session, () => (layers = Held).CrossSection.Enabled);
    }

    /// <summary>A frame that holds only the time of the picture.</summary>
    private sealed class TimeOnly : IFrameEncoder
    {
        public byte[] Encode(object value) =>
            BitConverter.GetBytes((value.GetType().GetProperty("time") ?? value.GetType().GetProperty("Time"))?.GetValue(value) as double? ?? double.NaN);
    }

    private sealed class Page : IJSRuntime
    {
        public List<string> Asked { get; } = [];

        /// <summary>The times a recorder holds after these calls: a picture at t replaces every one at or after t.</summary>
        public List<double> Recorded { get; } = [];

        public void Ask(string identifier, object?[]? args)
        {
            Asked.Add(identifier);
            if (identifier == "recordSlice")
            {
                var t = BitConverter.ToDouble((byte[])args![0]!);
                Recorded.RemoveAll(x => x >= t);
                Recorded.Add(t);
            }
            else if (identifier == "truncateSliceRecording") Recorded.RemoveAll(x => x > (double)args![0]!);
            else if (identifier == "clearSliceRecording") Recorded.Clear();
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult((TValue)(object)new Reference(this));
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);
    }

    private sealed class Reference(Page page) : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            page.Ask(identifier, args);
            return identifier == "createMap" ? ValueTask.FromResult((TValue)(object)new Reference(page)) : ValueTask.FromResult<TValue>(default!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
