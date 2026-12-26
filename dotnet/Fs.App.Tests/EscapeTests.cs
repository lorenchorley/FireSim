// Escape in a running simulation (FireSimApp.OnEscape, from the key handler of src/ui/app.ts): it never offers to leave.
using System.Reflection;
using System.Runtime.CompilerServices;
using Fs.Solver.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fs.App.Tests;

[TestClass]
public sealed class EscapeTests
{
    private sealed class NoHistory : IBackHistory
    {
        public void PushState() { }
        public void Back() { }
    }

    /// <summary>Gives the shell its render handle. A batch never completes, so the shell's start (after the first render) never runs.</summary>
    private sealed class Host() : Renderer(new ServiceCollection().BuildServiceProvider(), NullLoggerFactory.Instance)
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        public void Attach(IComponent component) => AssignRootComponentId(component);
        protected override void HandleException(Exception exception) => throw new InvalidOperationException("The shell failed", exception);
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => new TaskCompletionSource().Task;
    }

    private static void Set(FireSimApp app, string name, object value)
    {
        const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
        if (typeof(FireSimApp).GetProperty(name, own) is { } property) property.SetValue(app, value);
        else typeof(FireSimApp).GetField(name, own)!.SetValue(app, value);
    }

    /// <summary>
    /// What: Escape in a simulation with nothing open does not take the step back that asks to leave.
    /// Why: without this test, one press of Escape shows "Leave this simulation?" again, and no other unit test fails.
    /// ELI18: A run is on the screen. No panel is open. The user presses Escape. The application does not ask to leave the run.
    /// </summary>
    [TestMethod]
    [TestCategory("Navigation")]
    public async Task OnEscape_SimulationWithNothingOpen_DoesNotAskToLeave()
    {
        // Arrange
        var asked = 0;
        var back = new BackStack(new NoHistory());
        back.SetBase(new BackBase(() => { asked++; return true; }, () => true));
        var app = new FireSimApp();
        Set(app, "Back", back);
        Set(app, "_scenario", (ScenarioData)RuntimeHelpers.GetUninitializedObject(typeof(ScenarioData)));
        new Host().Attach(app);

        // Act
        await app.OnEscape();

        // Assert
        Assert.AreEqual(0, asked, "Escape reached the step that asks to leave the simulation");
    }
}
