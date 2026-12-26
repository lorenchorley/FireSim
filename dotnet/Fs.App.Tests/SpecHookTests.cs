// The browser specs' hook on a run (SpecHook.cs): the frame it sends to the page.
using Fs.App.Screens.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.App.Tests;

[TestClass]
public class SpecHookTests
{
    /// <summary>
    /// What:  the edits of a run in the frame that goes to the page.
    /// Why:   the browser specs that read the edits would find none, or could not tell what they are.
    /// ELI18: An edit in the frame says what kind of edit it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Records_WithAWindChange_SayItsKind()
    {
        // Arrange
        var session = new SimSession(Make.Scenario(), new FakeEngine { Duration = 7200 }, new FakeView(), new ManualFrames(), new SimSessionOptions { MaxBytes = 1e9 });
        await session.Start();
        session.SetWindDirection("w1", 90, 0);
        var hook = new SpecHook(session, _ => { });

        // Act
        var frame = (OrderedDictionary<string, object?>)Codec.DecodeValue(new FrameEncoder().Encode(hook.Records()))!;

        // Assert
        var entry = (OrderedDictionary<string, object?>)((List<object?>)frame["edits"]!)[0]!;
        Assert.AreEqual("windDirection", ((OrderedDictionary<string, object?>)entry["edit"]!)["kind"]);
    }
}
