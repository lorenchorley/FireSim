// Port of src/ui/backStack.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class BackStackTests
{
    /// <summary>A history whose popstate arrives on Flush, as a browser's arrives later.</summary>
    private sealed class FakeHistory : IBackHistory
    {
        private readonly Queue<Action> _queue = new();
        public int Entries { get; private set; } = 1;
        public Action OnPop { get; set; } = () => { };

        public void PushState() => Entries++;

        public void Back() => _queue.Enqueue(() =>
        {
            if (Entries <= 1) return;
            Entries--;
            OnPop();
        });

        /// <summary>The user presses Back: false = the application would be left.</summary>
        public bool Press()
        {
            if (Entries <= 1) return false;
            Entries--;
            OnPop();
            Flush();
            return true;
        }

        public void Flush()
        {
            while (_queue.Count > 0) _queue.Dequeue()();
        }
    }

    private sealed class Screen
    {
        public bool Sim;
        public int Menus;
    }

    private static (FakeHistory History, BackStack Stack, List<string> Log, Screen Base) Setup()
    {
        var history = new FakeHistory();
        var stack = new BackStack(history);
        history.OnPop = stack.OnPopState;
        var log = new List<string>();
        var screen = new Screen();
        stack.SetBase(new BackBase(() =>
        {
            if (!screen.Sim) return false;
            if (screen.Menus > 0)
            {
                screen.Menus--;
                log.Add("close sim menu");
                return true;
            }

            log.Add("ask to leave");
            return true;
        }, () => screen.Sim));
        return (history, stack, log, screen);
    }

    /// <summary>
    /// What:  with nothing to close, Back leaves the application.
    /// Why:   a guard entry left on Setup makes the Android Back button do nothing.
    /// ELI18: On the first screen, the Back button must close the application.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Press_NothingOpen_LeavesTheApplication()
    {
        // Arrange
        var (history, _, _, _) = Setup();

        // Act
        var handled = history.Press();

        // Assert
        Assert.IsFalse(handled);
    }

    /// <summary>
    /// What:  Back closes the top-most thing first: detail page, data sets, settings, then the menus, then asks to leave.
    /// Why:   the wrong order loses a run when the user only wanted to close a screen.
    /// ELI18: Each press of Back closes one thing. The thing on top closes first.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Press_LayersOverARun_ClosesFromTheTopThenAsks()
    {
        // Arrange
        var (history, stack, log, screen) = Setup();
        screen.Sim = true;
        stack.Sync();
        screen.Menus = 2;
        var detail = true;
        stack.Push(new BackLayer("settings", () => log.Add("close settings")));
        stack.Push(new BackLayer("datasets", () => log.Add("close datasets"), () =>
        {
            if (!detail) return false;
            detail = false;
            log.Add("detail to list");
            return true;
        }));

        // Act
        for (var i = 0; i < 6; i++) history.Press();

        // Assert
        CollectionAssert.AreEqual(new[] { "detail to list", "close datasets", "close settings", "close sim menu", "close sim menu", "ask to leave" }, log);
    }

    /// <summary>
    /// What:  a layer closed by its own button removes the guard entry when nothing is left.
    /// Why:   a stale entry makes the next Back press do nothing.
    /// ELI18: After you close the last screen with its button, one Back press leaves the application.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Push_LayerRemovedByItself_DropsTheGuard()
    {
        // Arrange
        var (history, stack, _, _) = Setup();
        var remove = stack.Push(new BackLayer("settings", () => { }));

        // Act
        remove();
        history.Flush();

        // Assert
        Assert.AreEqual(1, history.Entries);
    }

    /// <summary>
    /// What:  the popstate of a removed guard closes nothing.
    /// Why:   a dialog opened just after a screen closed would close by itself.
    /// ELI18: When the program removes its own history entry, no screen must close.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void OnPopState_AfterGuardRemoval_ClosesNothing()
    {
        // Arrange
        var (history, stack, log, _) = Setup();
        var removeFirst = stack.Push(new BackLayer("a", () => log.Add("close a")));
        removeFirst();
        stack.Push(new BackLayer("b", () => log.Add("close b")));

        // Act
        history.Flush();

        // Assert
        Assert.AreEqual(0, log.Count);
    }

    /// <summary>
    /// What:  Back() called for the Escape key closes one layer and keeps the guard while a run shows.
    /// Why:   after Escape the next Back press would leave the application during a run.
    /// ELI18: Escape closes one screen. The simulation keeps its protection against Back.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Back_FromEscapeDuringARun_KeepsOneGuard()
    {
        // Arrange
        var (history, stack, _, screen) = Setup();
        screen.Sim = true;
        stack.Sync();
        stack.Push(new BackLayer("model-card", () => { }));

        // Act
        stack.Back();

        // Assert
        Assert.AreEqual(2, history.Entries);
    }
}
