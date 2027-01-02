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

    private sealed class Page : IJSRuntime
    {
        public List<string> Asked { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult((TValue)(object)new Reference(this));
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);
    }

    private sealed class Reference(Page page) : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            page.Asked.Add(identifier);
            return identifier == "createMap" ? ValueTask.FromResult((TValue)(object)new Reference(page)) : ValueTask.FromResult<TValue>(default!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
