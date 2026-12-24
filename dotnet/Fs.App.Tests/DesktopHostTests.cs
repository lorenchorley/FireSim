// The desktop host object. Carried over from src/ui/desktopHost.test.ts.
using Fs.Solver.Sim.Remote;

namespace Fs.App.Tests;

[TestClass]
public sealed class DesktopHostStartTests
{
    /// <summary>
    /// What:  a code in the fragment of the address is read and made into the host's form.
    /// Why:   a code that a phone splits with a dash or writes small would be refused by the desktop.
    /// ELI18: The app reads the code in the address. It removes spaces and dashes and uses capital letters.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("#code=ABCD2345", "ABCD2345")]
    [DataRow("#a=1&code=abcd-2345", "ABCD2345")]
    [DataRow("", "")]
    [DataRow("#other=1", "")]
    public void CodeFromHash_Fragment_GivesTheCodeInTheHostsForm(string hash, string expected)
    {
        // Arrange
        // Act
        var code = DesktopHost.CodeFromHash(hash);
        // Assert
        Assert.AreEqual(expected, code);
    }

    /// <summary>
    /// What:  what stays in the fragment once the code is taken out.
    /// Why:   the code would stay in the history, or the rest of the fragment would be lost.
    /// ELI18: The app removes the code from the address and keeps the other parts.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("#code=ABCD2345", "")]
    [DataRow("#a=1&code=ABCD2345", "#a=1")]
    [DataRow("#other=1", "#other=1")]
    public void HashWithoutCode_Fragment_KeepsTheRest(string hash, string expected)
    {
        // Arrange
        // Act
        var rest = DesktopHost.HashWithoutCode(hash);
        // Assert
        Assert.AreEqual(expected, rest);
    }

    /// <summary>
    /// What:  which first answers of a host the app believes.
    /// Why:   another service at the address would be taken for a desktop, or a real one refused.
    /// ELI18: The app believes a host that says the right name and a whole version number.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("firesim-desktop-host", 2.0, true)]
    [DataRow("firesim-desktop-host", 1.0, true)]
    [DataRow("firesim-desktop-host", 3.0, true)]
    [DataRow("firesim-desktop-host", 0.0, false)]
    [DataRow("firesim-desktop-host", 2.5, false)]
    [DataRow("something-else", 2.0, false)]
    public void IsHostProbe_Answer_BelievesOnlyARightAppAndAWholeVersion(string app, double protocol, bool expected)
    {
        // Arrange
        var probe = new HostProbe(app, protocol, true);
        // Act
        var believed = DesktopHost.IsHostProbe(probe);
        // Assert
        Assert.AreEqual(expected, believed);
    }

    /// <summary>
    /// What:  start-up asks the app's own origin once, with 800 ms.
    /// Why:   the app could ask another address, ask twice, or wait for a long time.
    /// ELI18: At the start the app asks its own computer one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task StartDesktopHost_ServedPage_AsksItsOwnOriginOnce()
    {
        // Arrange
        var rig = new Rig();
        // Act
        await rig.Host();
        // Assert
        Assert.AreSequenceEqual([new DetectRequest(Rig.ORIGIN, 800)], rig.Detects);
    }

    /// <summary>
    /// What:  a shell of its own, or a page that is not http or https, asks nobody.
    /// Why:   the app would send requests that nobody answers, on every start.
    /// ELI18: The installed app does not look for a host when it starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(true, "http:")]
    [DataRow(false, "file:")]
    [DataRow(false, "capacitor:")]
    [DataRow(false, "blob:")]
    public async Task StartDesktopHost_NotAServedPage_AsksNobody(bool native, string protocol)
    {
        // Arrange
        var rig = new Rig { Native = native, Protocol = protocol };
        // Act
        var host = await DesktopHost.StartDesktopHost(rig.Env());
        // Assert
        Assert.IsTrue(host is null && rig.Detects.Count == 0);
    }

    /// <summary>
    /// What:  a null answer, an answer of another app and a failed request give no host.
    /// Why:   Setup would show an Engine row for a computer that is not a desktop host.
    /// ELI18: When no host answers, the app shows nothing about a desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("nothing")]
    [DataRow("another app")]
    [DataRow("a failure")]
    public async Task StartDesktopHost_NoHost_GivesNull(string answer)
    {
        // Arrange
        var rig = new Rig
        {
            Detect = _ => answer switch
            {
                "nothing" => Task.FromResult<HostProbe?>(null),
                "another app" => Task.FromResult<HostProbe?>(Rig.PROBE with { App = "an-other-app" }),
                _ => Task.FromException<HostProbe?>(new HttpRequestException("refused")),
            },
        };
        // Act
        var host = await DesktopHost.StartDesktopHost(rig.Env());
        // Assert
        Assert.IsNull(host);
    }

    /// <summary>
    /// What:  a question that is never answered is given up 700 ms after its own limit, not before.
    /// Why:   the start of the app would wait for ever on a silent network.
    /// ELI18: When the host says nothing, the app stops waiting after one and a half seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(1400, false)]
    [DataRow(1600, true)]
    public async Task StartDesktopHost_SilentHost_IsGivenUpAfterTheGuard(int afterMs, bool given)
    {
        // Arrange
        var time = new ManualTime();
        var rig = new Rig { Time = time, Detect = _ => new TaskCompletionSource<HostProbe?>().Task };
        var done = DesktopHost.StartDesktopHost(rig.Env());
        // Act
        time.Advance(TimeSpan.FromMilliseconds(afterMs));
        if (given) await done;
        // Assert
        Assert.AreEqual(given, done.IsCompleted);
    }

    /// <summary>
    /// What:  the code leaves the address at once, whatever the app is and whether a host answers.
    /// Why:   the code would stay in the history or in a bookmark.
    /// ELI18: The app removes the code from the address immediately.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false, false, "#code=ABCD2345", "")]
    [DataRow(true, false, "#code=ABCD2345", "")]
    [DataRow(false, true, "#code=ABCD2345", "")]
    [DataRow(false, false, "#a=1&code=ABCD2345", "#a=1")]
    public async Task StartDesktopHost_CodeInTheAddress_TakesItOut(bool native, bool noHost, string hash, string left)
    {
        // Arrange
        var rig = new Rig { Native = native, Hash = hash, Answer = noHost ? null : Rig.PROBE };
        // Act
        await DesktopHost.StartDesktopHost(rig.Env());
        // Assert
        Assert.AreSequenceEqual([left], rig.Replaced);
    }

    /// <summary>
    /// What:  Desktop is chosen at the start only when a code came with the address.
    /// Why:   a run would go to the desktop when the person did not ask for it, or the link's code would be ignored.
    /// ELI18: The app selects the desktop only when the address has a code.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("#code=ABCD2345", EngineChoice.Desktop)]
    [DataRow("", EngineChoice.Device)]
    [DataRow("#code=", EngineChoice.Device)]
    public async Task StartDesktopHost_Code_DecidesTheFirstChoice(string hash, EngineChoice expected)
    {
        // Arrange
        var rig = new Rig { Hash = hash };
        // Act
        var host = await rig.Host();
        // Assert
        Assert.AreEqual(expected, host.State.Get().Engine);
    }
}

[TestClass]
public sealed class DesktopHostRunTests
{
    /// <summary>
    /// What:  on This device a Build goes on and nothing is opened.
    /// Why:   a run on this device would depend on the network.
    /// ELI18: With "This device" the app does not contact the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_ThisDevice_OpensNothing()
    {
        // Arrange
        var rig = new Rig();
        var host = await rig.Host();
        // Act
        var go = await host.BeforeBuild();
        var controller = host.Take();
        // Assert
        Assert.IsTrue(go && rig.Connects.Count == 0 && controller is null);
    }

    /// <summary>
    /// What:  Desktop with no code asks for the code and opens nothing.
    /// Why:   the app would try to connect with an empty code and count a wrong try on the desktop.
    /// ELI18: With no code, the app asks you to type the code.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_DesktopWithoutACode_AsksForIt()
    {
        // Arrange
        var rig = new Rig();
        var host = await rig.Host();
        host.Choose(EngineChoice.Desktop);
        // Act
        var go = await host.BeforeBuild();
        // Assert
        Assert.IsTrue(!go && rig.Connects.Count == 0 && host.State.Get().Problem == EngineProblem.NeedsCode);
    }

    /// <summary>
    /// What:  a typed code goes to the page's own origin in the host's form, with what the host said at start-up.
    /// Why:   the desktop would refuse a right code, or a host of another version would get the code.
    /// ELI18: The app sends the code to the host that served it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_TypedCode_ConnectsToTheOriginWithIt()
    {
        // Arrange
        var rig = new Rig();
        var host = await rig.Host();
        host.Choose(EngineChoice.Desktop);
        host.TypeCode("ab cd-2345");
        // Act
        await host.BeforeBuild();
        // Assert
        Assert.AreSequenceEqual([new ConnectRequest(Rig.ORIGIN, "ABCD2345", Rig.PROBE)], rig.Connects);
    }

    /// <summary>
    /// What:  a code that came with the address is never shown back and never in the state the row reads.
    /// Why:   the code would be visible to a person who looks at the screen.
    /// ELI18: The app does not show the code that came in the link.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task TypedCode_CodeFromTheLink_IsNeverShownBack()
    {
        // Arrange
        var host = await Rig.Linked().Host();
        // Act
        var shown = host.TypedCode() + host.State.Get();
        // Assert
        Assert.DoesNotContain("ABCD2345", shown);
    }

    /// <summary>
    /// What:  a wrong code keeps Setup, forgets the code and says that it was refused.
    /// Why:   the same wrong code would be sent again and the desktop would stop taking codes.
    /// ELI18: When the desktop refuses the code, the app removes it and tells you.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_RefusedCode_ForgetsItAndSaysSo()
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new CodeRefused());
        var host = await rig.Host();
        // Act
        var go = await host.BeforeBuild();
        // Assert
        var v = host.State.Get();
        Assert.IsTrue(!go && v.Problem == EngineProblem.Refused && !v.HasCode && !v.FromLink && !v.Busy);
    }

    /// <summary>
    /// What:  after a refusal, the next Build with no new code does not try the old one.
    /// Why:   repeated wrong tries make the desktop wait.
    /// ELI18: The app does not send a refused code again.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_AfterARefusal_DoesNotSendTheOldCode()
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new CodeRefused());
        var host = await rig.Host();
        await host.BeforeBuild();
        // Act
        await host.BeforeBuild();
        // Assert
        Assert.IsTrue(rig.Connects.Count == 1 && host.State.Get().Problem == EngineProblem.NeedsCode);
    }

    /// <summary>
    /// What:  a refusal "for a while" has its own words and keeps the code.
    /// Why:   the person would have to type a right code again.
    /// ELI18: When the desktop tells the app to wait, the app keeps the code.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_RateLimited_KeepsTheCode()
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new CodeRefused(RemoteAuthReason.RateLimited));
        var host = await rig.Host();
        // Act
        await host.BeforeBuild();
        // Assert
        var v = host.State.Get();
        Assert.IsTrue(v.Problem == EngineProblem.RateLimited && v.HasCode && v.FromLink && !v.Busy);
    }

    /// <summary>
    /// What:  another failure is "could not reach" (no free session has its own words), and the code stays.
    /// Why:   the person would get wrong words and would not know what to do.
    /// ELI18: The app says if it cannot reach the desktop, or if the desktop is full.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("socket hang up", EngineProblem.Unreachable)]
    [DataRow("The desktop has no free session.", EngineProblem.NoSession)]
    public async Task BeforeBuild_FailedConnection_SaysWhichAndKeepsTheCode(string message, EngineProblem expected)
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new InvalidOperationException(message));
        var host = await rig.Host();
        // Act
        await host.BeforeBuild();
        // Assert
        var v = host.State.Get();
        Assert.IsTrue(v.Problem == expected && v.HasCode && v.FromLink);
    }

    /// <summary>
    /// What:  a second Build while the link is being opened does nothing.
    /// Why:   two links would be opened and one would stay on the desktop.
    /// ELI18: While the app connects, a second tap has no effect.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_WhileConnecting_DoesNothing()
    {
        // Arrange
        var rig = Rig.Linked();
        var open = new TaskCompletionSource<DesktopLink>();
        rig.Next.Enqueue(() => open.Task);
        var host = await rig.Host();
        var first = host.BeforeBuild();
        // Act
        var second = await host.BeforeBuild();
        open.SetResult(new FakeLink().Link);
        await first;
        // Assert
        Assert.IsTrue(!second && rig.Connects.Count == 1 && !host.State.Get().Busy);
    }

    /// <summary>
    /// What:  Take gives the run the link's controller inside the switchable one.
    /// Why:   "Continue on this device" could not move the run to this device.
    /// ELI18: The run uses the desktop through a part that can change the engine later.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_OpenLink_GivesItsControllerInASwitchableOne()
    {
        // Arrange
        var link = new FakeLink();
        var host = await Rig.Linked(link).Host();
        await host.BeforeBuild();
        // Act
        var taken = host.Take();
        // Assert
        Assert.AreSame(link.Controller, ((SwitchableController)taken!).Inner);
    }

    /// <summary>
    /// What:  Take publishes the run with the host's name, cores, version, round trip and words.
    /// Why:   the simulation screen would not say where the run computes.
    /// ELI18: The app tells the screens that the run is on the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_OpenLink_PublishesTheRun()
    {
        // Arrange
        var rig = Rig.Linked(new FakeLink(12.6));
        var host = await rig.Host();
        await host.BeforeBuild();
        // Act
        host.Take();
        // Assert
        var run = rig.Runs[^1]!;
        Assert.IsTrue(run is { Name: "Studio PC", Cores: 8, Node: "v22.11.0", Closed: false, Label: "Running on the desktop" });
        Assert.AreEqual(12.6, run.RttMs());
        Assert.StartsWith("Tap “Continue on this device”", run.Help!);
    }

    /// <summary>
    /// What:  Desktop chosen with no open link throws at Take.
    /// Why:   the run would start on this device without a word.
    /// ELI18: If the connection is not open, the app says it. It does not start on this device.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Take_NoOpenLink_Throws(bool takenOnce)
    {
        // Arrange
        var host = await Rig.Linked().Host();
        if (takenOnce)
        {
            await host.BeforeBuild();
            host.Take();
        }

        // Act
        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => host.Take());
        // Assert
        Assert.Contains("not open", thrown.Message);
    }

    /// <summary>
    /// What:  a link that ended while the model was built is said at Take, and closed.
    /// Why:   the run would wait for a desktop that is gone.
    /// ELI18: If the connection ends during the build, the app says it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Take_LinkEndedDuringTheBuild_ThrowsItsSentence(bool withOnClosed)
    {
        // Arrange
        var link = new FakeLink(withOnClosed: withOnClosed);
        var host = await Rig.Linked(link).Host();
        await host.BeforeBuild();
        if (withOnClosed) link.End("The desktop connection closed.");
        else link.Controller.Emit("The desktop connection closed.");
        // Act
        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => host.Take());
        // Assert
        Assert.AreEqual("The desktop connection closed.", thrown.Message);
        Assert.AreEqual(1, link.Closed);
    }

    /// <summary>
    /// What:  a link that closes during the run marks the run closed with the link's sentence, and the choice goes back to This device.
    /// Why:   the screen would show a desktop run that no longer computes.
    /// ELI18: When the connection ends, the app marks the run and selects "This device".
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(true, "The link ended.", "The link ended.")]
    [DataRow(true, "", "The desktop connection closed.")]
    [DataRow(false, "The link ended.", "The link ended.")]
    public async Task Take_LinkEndsDuringTheRun_MarksTheRunClosed(bool withOnClosed, string reason, string said)
    {
        // Arrange
        var link = new FakeLink(withOnClosed: withOnClosed);
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        host.Take();
        // Act
        if (withOnClosed) link.End(reason);
        else link.Controller.Emit(reason);
        // Assert
        Assert.IsTrue(rig.Runs[^1] is { Closed: true });
        Assert.AreEqual(said, rig.Runs[^1]!.ClosedReason);
        Assert.AreEqual(EngineChoice.Device, host.State.Get().Engine);
    }

    /// <summary>
    /// What:  with a link that says its own end, an engine error is only a message.
    /// Why:   one engine message would end a run that still computes.
    /// ELI18: An error from the engine does not close the connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_EngineErrorWithTheLinkOpen_KeepsTheRunOpen()
    {
        // Arrange
        var link = new FakeLink(withOnClosed: true);
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        host.Take();
        // Act
        link.Controller.Emit("The engine had a problem.");
        // Assert
        Assert.IsTrue(rig.Runs[^1] is { Closed: false });
        Assert.AreEqual(EngineChoice.Desktop, host.State.Get().Engine);
    }

    /// <summary>
    /// What:  Release closes a link nobody took and forgets the run.
    /// Why:   a session would stay open on the desktop after Cancel.
    /// ELI18: When you go back to Setup, the app closes the connection that it does not use.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Release_PendingLink_ClosesIt()
    {
        // Arrange
        var link = new FakeLink();
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        // Act
        host.Release();
        // Assert
        Assert.IsTrue(link.Closed == 1 && rig.Runs[^1] is null);
    }

    /// <summary>
    /// What:  Release after a run closes its link and stops listening to it.
    /// Why:   an old link would change the state of the next run.
    /// ELI18: When you leave a run, the app stops listening to its connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Release_AfterARun_ClosesItsLinkAndStopsListening()
    {
        // Arrange
        var link = new FakeLink();
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        host.Take()!.Dispose(); // the session does this when the run is left
        // Act
        host.Release();
        // Assert
        Assert.IsTrue(link.Closed == 1 && link.Controller.Listeners == 0 && rig.Runs[^1] is null);
    }

    /// <summary>
    /// What:  Leave closes the link, gives the run's controller, selects This device and marks the run started again.
    /// Why:   the desktop would keep a session, or the screen would keep the help for a lost desktop.
    /// ELI18: After "Continue on this device" the app closes the connection and marks the run.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Leave_RunOnTheDesktop_ClosesTheLinkAndMarksTheRun()
    {
        // Arrange
        var link = new FakeLink(withOnClosed: true);
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        var proxy = host.Take();
        link.End("The desktop connection closed.");
        // Act
        var left = host.Leave();
        // Assert
        Assert.AreSame(proxy, left);
        Assert.AreEqual(1, link.Closed);
        Assert.AreEqual(EngineChoice.Device, host.State.Get().Engine);
        Assert.IsTrue(rig.Runs[^1] is { Closed: true, Restarted: true, Help: null });
        Assert.IsNull(host.Proxy());
    }

    /// <summary>
    /// What:  a closed link is not yet a run that was started again.
    /// Why:   the screen would say the run was moved before the person asked.
    /// ELI18: The run is marked "started again" only after the move.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_LinkEnds_DoesNotMarkTheRunRestarted()
    {
        // Arrange
        var link = new FakeLink(withOnClosed: true);
        var rig = Rig.Linked(link);
        var host = await rig.Host();
        await host.BeforeBuild();
        host.Take();
        // Act
        link.End("The desktop connection closed.");
        // Assert
        Assert.IsTrue(rig.Runs[^1] is { Closed: true, Restarted: false } && link.Closed == 0);
    }

    /// <summary>
    /// What:  Leave with no run on the desktop does nothing.
    /// Why:   a second tap would change the choice the person made.
    /// ELI18: With no desktop run, "leave" changes nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Leave_NoRun_DoesNothing()
    {
        // Arrange
        var rig = Rig.Linked();
        var host = await rig.Host();
        var published = rig.Runs.Count;
        // Act
        var left = host.Leave();
        // Assert
        Assert.IsTrue(left is null && host.State.Get().Engine == EngineChoice.Desktop && rig.Runs.Count == published);
    }

    /// <summary>
    /// What:  Setup shown again does not repeat the last problem.
    /// Why:   an old error would stay next to the code box.
    /// ELI18: When you go back to Setup, the old message is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Release_AfterAFailure_ClearsTheWords()
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new InvalidOperationException("socket hang up"));
        var host = await rig.Host();
        await host.BeforeBuild();
        // Act
        host.Release();
        // Assert
        Assert.IsNull(host.State.Get().Problem);
    }

    /// <summary>
    /// What:  a new Build closes the link of the first try.
    /// Why:   the desktop would hold two sessions for one app.
    /// ELI18: When you build again, the app closes the first connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_Again_ClosesTheFirstLink()
    {
        // Arrange
        var first = new FakeLink();
        var second = new FakeLink();
        var rig = Rig.Linked(first);
        rig.Then(second.Link);
        var host = await rig.Host();
        await host.BeforeBuild();
        // Act
        await host.BeforeBuild();
        // Assert
        Assert.AreEqual(1, first.Closed);
        Assert.AreSame(second.Controller, ((SwitchableController)host.Take()!).Inner);
    }

    /// <summary>
    /// What:  choosing This device after a link was opened closes it at the next Build.
    /// Why:   the desktop would hold a session that no run uses.
    /// ELI18: When you select "This device", the app closes the connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_BackToThisDevice_ClosesTheLink()
    {
        // Arrange
        var link = new FakeLink();
        var host = await Rig.Linked(link).Host();
        await host.BeforeBuild();
        host.Choose(EngineChoice.Device);
        // Act
        var go = await host.BeforeBuild();
        // Assert
        Assert.IsTrue(go && link.Closed == 1 && host.Take() is null);
    }

    /// <summary>
    /// What:  the desktop's name and cores are known only after its welcome, cleaned, and stay.
    /// Why:   the chip would show a raw name, or lose it when Setup is shown again.
    /// ELI18: The app knows the name of the desktop after it accepts the code.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_Welcome_SaysWhoTheDesktopIs()
    {
        // Arrange
        var rig = Rig.Linked(new FakeLink(info: Rig.INFO with { Name = "  Studio\n PC ", Cores = 12 }));
        var host = await rig.Host();
        var before = host.State.Get().Host;
        // Act
        await host.BeforeBuild();
        host.Release();
        // Assert
        Assert.IsNull(before);
        Assert.AreEqual(new HostName("Studio PC", 12), host.State.Get().Host);
    }

    /// <summary>
    /// What:  a refused code tells nothing of the host.
    /// Why:   a person without the code would learn the computer's name.
    /// ELI18: With a wrong code the app does not get the name of the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_RefusedCode_LearnsNothingOfTheHost()
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(new CodeRefused());
        var host = await rig.Host();
        // Act
        await host.BeforeBuild();
        // Assert
        Assert.IsNull(host.State.Get().Host);
    }

    /// <summary>
    /// What:  a version mismatch is its own problem, with the two numbers when known.
    /// Why:   the person would check the code or the network when only an update helps.
    /// ELI18: When the versions differ, the app tells you to update.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(2, 3, "This app and the desktop do not speak the same version of the link (this app speaks version 2, the desktop version 3). Update the app or the desktop host.")]
    [DataRow(-1, -1, "This app and the desktop do not speak the same version of the link. Update the app or the desktop host.")]
    public async Task BeforeBuild_VersionMismatch_SaysSoAndKeepsTheCode(int page, int hostVersion, string words)
    {
        // Arrange
        var rig = Rig.Linked();
        rig.Fails(page < 0 ? new VersionMismatch() : new VersionMismatch(page, hostVersion));
        var host = await rig.Host();
        // Act
        await host.BeforeBuild();
        // Assert
        var v = host.State.Get();
        Assert.IsTrue(v.Problem == EngineProblem.Version && v.HasCode && !v.Busy);
        Assert.AreEqual(words, v.Note);
    }
}

[TestClass]
public sealed class DesktopHostStandbyTests
{
    /// <summary>
    /// What:  this device's engine is made when the link opens, once, and the run's controller holds it idle.
    /// Why:   after the desktop is gone, the app could have no engine to continue with.
    /// ELI18: The app makes a spare engine while the desktop is there.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_LinkOpens_MakesTheStandbyOnce()
    {
        // Arrange
        var made = new List<FakeController>();
        var rig = new Rig { Hash = "#code=ABCD2345", Standby = () => { made.Add(new FakeController()); return made[^1]; } };
        var host = await rig.Host();
        var early = made.Count;
        // Act
        await host.BeforeBuild();
        var proxy = (SwitchableController)host.Take()!;
        // Assert
        Assert.AreEqual(0, early);
        Assert.AreSame(made.Single(), proxy.Standby);
        Assert.AreSame(proxy, host.Proxy());
    }

    /// <summary>
    /// What:  a link let go before a run took it disposes its standby.
    /// Why:   engines would stay alive and use memory.
    /// ELI18: When the app drops a connection, it also drops the spare engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Release_PendingLink_DisposesItsStandby()
    {
        // Arrange
        var first = new FakeController();
        var second = new FakeController();
        var engines = new Queue<FakeController>([first, second]);
        var rig = new Rig { Hash = "#code=ABCD2345", Standby = engines.Dequeue };
        var host = await rig.Host();
        await host.BeforeBuild();
        await host.BeforeBuild();
        // Act
        host.Release();
        // Assert
        Assert.IsTrue(first.Disposed == 1 && second.Disposed == 1);
    }

    /// <summary>
    /// What:  a standby that failed while the model was built is not given to the run.
    /// Why:   "Continue on this device" would wait for an engine that cannot answer.
    /// ELI18: A broken spare engine is thrown away.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_FailedStandby_IsDisposedNotHandedOver()
    {
        // Arrange
        var standby = new FakeController();
        var rig = new Rig { Hash = "#code=ABCD2345", Standby = () => standby };
        var host = await rig.Host();
        await host.BeforeBuild();
        standby.Emit("simulation worker failed");
        // Act
        var proxy = (SwitchableController)host.Take()!;
        // Assert
        Assert.IsTrue(proxy.Standby is null && standby.Disposed == 1 && standby.Listeners == 0);
    }

    /// <summary>
    /// What:  a standby that cannot be made does not stop the run.
    /// Why:   a run on the desktop would fail because this device has no engine.
    /// ELI18: The run starts also when the app cannot make a spare engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_StandbyThatThrows_StillStarts()
    {
        // Arrange
        var rig = new Rig { Hash = "#code=ABCD2345", Standby = () => throw new InvalidOperationException("no worker") };
        var host = await rig.Host();
        // Act
        var go = await host.BeforeBuild();
        // Assert
        Assert.IsTrue(go && ((SwitchableController)host.Take()!).Standby is null);
    }
}

[TestClass]
public sealed class DesktopHostTypedTests
{
    private static Rig TypedRig(Func<string, Task<bool>>? reach = null, string address = "", string hash = "") =>
        new() { Typed = true, Native = true, Protocol = "https:", Origin = "https://localhost", Reach = reach, Address = address, Hash = hash };

    private static async Task<DesktopHost> Ready(Rig rig, string address = "192.168.1.20")
    {
        var host = await rig.Host();
        host.Choose(EngineChoice.Desktop);
        host.TypeAddress(address);
        host.TypeCode("ABCD2345");
        return host;
    }

    /// <summary>
    /// What:  a typed app asks nobody at start-up and has the address of last time.
    /// Why:   the installed app would contact a computer before the person asked.
    /// ELI18: The app shows the last address and does not contact it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task StartDesktopHost_Typed_AsksNobodyAndKeepsTheAddress()
    {
        // Arrange
        var rig = TypedRig(address: "192.168.1.20");
        // Act
        var host = await rig.Host();
        // Assert
        Assert.IsTrue(rig.Detects.Count == 0 && rig.Connects.Count == 0);
        Assert.IsTrue(host.State.Get() is { Engine: EngineChoice.Device, Typed: true, Address: "192.168.1.20", Host: null, Problem: null });
    }

    /// <summary>
    /// What:  a code in the address of a typed app is removed and not used.
    /// Why:   a code from an unknown link would be sent to the typed computer.
    /// ELI18: The installed app does not use a code that comes in an address.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task StartDesktopHost_TypedWithACodeInTheAddress_DoesNotUseIt()
    {
        // Arrange
        var rig = TypedRig(hash: "#code=ABCD2345");
        // Act
        var host = await rig.Host();
        // Assert
        Assert.AreSequenceEqual([""], rig.Replaced);
        Assert.IsTrue(host.State.Get() is { Engine: EngineChoice.Device, HasCode: false, FromLink: false });
    }

    /// <summary>
    /// What:  Build with no address, and with two bad addresses.
    /// Why:   the app could try to connect with an address that cannot work.
    /// ELI18: With a bad address the app says what is wrong and contacts nobody.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("", EngineProblem.NeedsAddress, null)]
    [DataRow("ws://192.168.1.20", EngineProblem.BadAddress, "The address can start with http:// or with nothing")]
    [DataRow("192.168.1.20/app", EngineProblem.BadAddress, "Leave out anything after it")]
    public async Task BeforeBuild_AddressThatCannotWork_SaysWhichPartIsWrong(string address, EngineProblem problem, string? words)
    {
        // Arrange
        var rig = TypedRig();
        var host = await Ready(rig, address);
        // Act
        var go = await host.BeforeBuild();
        // Assert
        Assert.IsTrue(!go && host.State.Get().Problem == problem && rig.Detects.Count == 0 && rig.Connects.Count == 0);
        if (words is null) Assert.IsNull(host.State.Get().Note);
        else Assert.Contains(words, host.State.Get().Note!);
    }

    /// <summary>
    /// What:  a good address is remembered as typed, asked first with 4 s, then connected with the code.
    /// Why:   the code could go to a computer that is not a desktop host, or be stored with the address.
    /// ELI18: The app asks the address first. Then it sends the code. It stores only the address.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_GoodAddress_ProbesThenConnectsAndRemembersTheAddress()
    {
        // Arrange
        var rig = TypedRig();
        var host = await Ready(rig, "  Desk.local ");
        // Act
        var go = await host.BeforeBuild();
        // Assert
        Assert.IsTrue(go);
        Assert.AreSequenceEqual(["Desk.local"], rig.Saved);
        Assert.AreSequenceEqual([new DetectRequest("http://desk.local:4300", DesktopHost.TYPED_DETECT_TIMEOUT_MS)], rig.Detects);
        Assert.AreSequenceEqual([new ConnectRequest("http://desk.local:4300", "ABCD2345", Rig.PROBE)], rig.Connects);
    }

    /// <summary>
    /// What:  silence at the address is "no answer"; something there that the app may not read is "not allowed".
    /// Why:   the person would not know if the desktop is off or if it refuses this app.
    /// ELI18: The app says if nothing is there, or if the desktop does not let the app in.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("no reach", EngineProblem.NoAnswer)]
    [DataRow("reached", EngineProblem.NotAllowed)]
    [DataRow("reach fails", EngineProblem.NoAnswer)]
    public async Task BeforeBuild_NoProbeAnswer_TellsSilenceFromRefusal(string reach, EngineProblem expected)
    {
        // Arrange
        var rig = TypedRig(reach == "no reach" ? null : _ => reach == "reached" ? Task.FromResult(true) : Task.FromException<bool>(new InvalidOperationException("boom")));
        rig.Answer = null;
        var host = await Ready(rig);
        // Act
        await host.BeforeBuild();
        // Assert
        var v = host.State.Get();
        Assert.IsTrue(v.Problem == expected && v.HasCode && !v.Busy && rig.Connects.Count == 0);
    }

    /// <summary>
    /// What:  a desktop that answered the question but then fails the link is "not allowed"; a refused code keeps its own words.
    /// Why:   the person would search a network fault when the desktop does not list the app.
    /// ELI18: When the desktop answers but the connection fails, the app says it does not let the app connect.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false, EngineProblem.NotAllowed)]
    [DataRow(true, EngineProblem.Refused)]
    public async Task BeforeBuild_ProbedThenFailed_KeepsTheRightWords(bool refused, EngineProblem expected)
    {
        // Arrange
        var rig = TypedRig();
        rig.Fails(refused ? new CodeRefused() : new InvalidOperationException("Could not reach the desktop."));
        var host = await Ready(rig);
        // Act
        await host.BeforeBuild();
        // Assert
        Assert.AreEqual(expected, host.State.Get().Problem);
    }

    /// <summary>
    /// What:  a typed app keeps no site files, even when it is given a keeper.
    /// Why:   the app would copy its own files into memory for nothing.
    /// ELI18: The installed app has its files. It does not keep a copy.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Site_Typed_KeepsNothing()
    {
        // Arrange
        var rig = TypedRig();
        var host = await Ready(rig);
        host.Site("katoomba");
        // Act
        await host.BeforeBuild("katoomba");
        // Assert
        Assert.IsEmpty(rig.Sites);
    }
}

[TestClass]
public sealed class DesktopHostKeptSiteTests
{
    private static Rig LinkedKeeping(string hash = "#code=ABCD2345") => new() { Hash = hash };

    /// <summary>
    /// What:  while Desktop is chosen the site Setup would build is kept, once, and replaced or let go with the choice of site.
    /// Why:   after the host died at the start, the build would have no data.
    /// ELI18: The app keeps the files of the selected demo site.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Site_DesktopChosen_KeepsTheChosenSite()
    {
        // Arrange
        var rig = LinkedKeeping();
        var host = await rig.Host();
        // Act
        host.Site("katoomba");
        host.Site("katoomba");
        host.Site("thredbo");
        host.Site(null);
        // Assert
        Assert.AreSequenceEqual(["katoomba", "thredbo", null], rig.Sites);
    }

    /// <summary>
    /// What:  on This device nothing is kept until Desktop is chosen.
    /// Why:   every device would hold files it does not need.
    /// ELI18: The app keeps the files only when you select the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Choose_Desktop_KeepsTheSiteNamedMeanwhile()
    {
        // Arrange
        var rig = LinkedKeeping("");
        var host = await rig.Host();
        host.Site("grose");
        var early = rig.Sites.Count;
        // Act
        host.Choose(EngineChoice.Desktop);
        // Assert
        Assert.AreEqual(0, early);
        Assert.AreSequenceEqual(["grose"], rig.Sites);
    }

    /// <summary>
    /// What:  choosing This device does not let the files go.
    /// Why:   "Continue on this device" chooses it and builds at once: the data would be gone.
    /// ELI18: When you select "This device", the app keeps the files.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Choose_Device_KeepsTheFiles()
    {
        // Arrange
        var rig = LinkedKeeping();
        var host = await rig.Host();
        host.Site("katoomba");
        // Act
        host.Choose(EngineChoice.Device);
        // Assert
        Assert.AreSequenceEqual(["katoomba"], rig.Sites);
    }

    /// <summary>
    /// What:  Build names the site again, and the files go when a run started on the desktop.
    /// Why:   the files would stay in memory during the run.
    /// ELI18: When the run starts on the desktop, the app removes the kept files.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Take_RunStarted_LetsTheSiteGo()
    {
        // Arrange
        var rig = LinkedKeeping();
        var host = await rig.Host();
        host.Site("katoomba");
        await host.BeforeBuild("tomah");
        host.Take();
        // Act
        host.Site("tomah");
        // Assert
        Assert.AreSequenceEqual(["katoomba", "tomah", null, "tomah"], rig.Sites);
    }

    /// <summary>
    /// What:  what would be asked of a dead host is loaded once, when Desktop is first chosen.
    /// Why:   screens could not open after the host is gone, or would load at each choice.
    /// ELI18: The app loads the extra parts one time, when you select the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Choose_DesktopSeveralTimes_WarmsOnce()
    {
        // Arrange
        var warmed = 0;
        var rig = new Rig { Warm = () => warmed++ };
        var host = await rig.Host();
        host.Site("katoomba");
        var early = warmed;
        // Act
        host.Choose(EngineChoice.Desktop);
        host.Choose(EngineChoice.Device);
        host.Choose(EngineChoice.Desktop);
        await host.BeforeBuild();
        // Assert
        Assert.AreEqual(0, early);
        Assert.AreEqual(1, warmed);
    }

    /// <summary>
    /// What:  a keeper or a warm-up that throws is no reason to fail.
    /// Why:   a help for a rare case would stop every run.
    /// ELI18: If the app cannot keep the files, the run starts all the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task Site_KeeperThatThrows_DoesNotFail()
    {
        // Arrange
        var rig = new Rig
        {
            Hash = "#code=ABCD2345",
            Warm = () => throw new InvalidOperationException("no idle"),
            KeepSite = _ => throw new InvalidOperationException("no memory"),
        };
        var host = await rig.Host();
        host.Site("katoomba");
        // Act
        var go = await host.BeforeBuild("katoomba");
        // Assert
        Assert.IsTrue(go);
    }
}

[TestClass]
public sealed class DesktopCodeStorageTests
{
    private static string AppFile(string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Fs.App", name));

    /// <summary>
    /// What:  the files that hold the code do not write to any storage or log.
    /// Why:   the code of the desktop would stay on the device after the app is closed.
    /// ELI18: The app does not save the code.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("Desktop.cs")]
    [DataRow("DesktopHost.cs")]
    [DataRow("DesktopSetup.cs")]
    [DataRow("DesktopSlot.cs")]
    [DataRow("DesktopTypes.cs")]
    [DataRow("DesktopWords.cs")]
    [DataRow("Screens/EngineRow.razor")]
    public void TheCode_DesktopFile_TouchesNoStorage(string file)
    {
        // Arrange
        var source = AppFile(file);
        // Act
        var found = System.Text.RegularExpressions.Regex.Match(source, @"localStorage|sessionStorage|indexedDB|document\.cookie|SetPref|GetPref|IPreferenceStore|File\.(Write|Append)|Console\.|ILogger|Debug\.Write|Trace\.");
        // Assert
        Assert.AreEqual("", found.Value);
    }
}
