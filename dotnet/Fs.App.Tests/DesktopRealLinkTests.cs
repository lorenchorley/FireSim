// The screens' own link against the desktop host itself (Fs.Host, started in-process on this computer), with no stand-in:
// ordinary use only. No run is started here: dotnet/conformance/real-session.mjs plays one. It covers part of e2e/desktop-real.spec.ts.
using Fs.Host;

namespace Fs.App.Tests;

[TestClass]
public sealed class DesktopRealLinkTests
{
    private const string Code = "ABCD2345";

    private sealed class Controllers : ISimControllerFactory
    {
        public ISimController CreateController() => new FakeController();
        public ISimController CreateLocalController() => new FakeController();
    }

    private static Task<HostServer> StartHost()
    {
        var dist = Directory.CreateTempSubdirectory("fs-link-").FullName;
        File.WriteAllText(Path.Combine(dist, "index.html"), "<!doctype html>");
        return HostServer.StartAsync(new HostOptions { DistDir = dist, Code = Code, Name = "Studio PC", Engines = WorkerEngines.Create(SimEngineCore.Create()) });
    }

    /// <summary>The host object of a phone application, with Desktop chosen and an address and a code typed.</summary>
    private static async Task<(DesktopSlot Slot, DesktopHost Desktop)> Typed(int port, string code)
    {
        var slot = new DesktopSlot();
        await Desktop.StartDesktop(new DesktopShell { DesktopAddr = true, Phone = false }, new Prefs(new MemoryPreferenceStore()), slot, new Controllers());
        var desktop = slot.Get().Host!;
        desktop.Choose(EngineChoice.Desktop);
        desktop.TypeAddress($"127.0.0.1:{port}");
        desktop.TypeCode(code);
        return (slot, desktop);
    }

    /// <summary>
    /// What:  with the host's address and code, the link opens and the run takes the name the welcome gives.
    /// Why:   the screens and the host would not understand each other, and no other test would say so.
    /// ELI18: The app connects to the real desktop program.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_RealHost_OpensTheLinkAndReadsTheWelcome()
    {
        // Arrange
        await using var server = await StartHost();
        var (slot, desktop) = await Typed(server.Port, Code);
        // Act
        var open = await desktop.BeforeBuild(null);
        desktop.Take();
        var name = slot.Get().Run?.Name;
        desktop.Release();
        // Assert
        Assert.IsTrue(open, desktop.State.Get().Problem?.ToString());
        Assert.AreEqual("Studio PC", name);
    }

    /// <summary>
    /// What:  one wrong code gets the screens' own words for a refused code.
    /// Why:   the person would be told that the desktop is not there.
    /// ELI18: The app says that the code is not correct.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_WrongCodeOnRealHost_SaysRefused()
    {
        // Arrange
        await using var server = await StartHost();
        var (_, desktop) = await Typed(server.Port, "WRNG2345");
        // Act
        var open = await desktop.BeforeBuild(null);
        // Assert
        Assert.IsFalse(open);
        Assert.AreEqual(EngineProblem.Refused, desktop.State.Get().Problem);
    }

    /// <summary>
    /// What:  an address where nothing listens gives the words for no answer.
    /// Why:   the app would wait without a word, or blame the code.
    /// ELI18: The app says that no desktop answered.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task BeforeBuild_NothingListening_SaysNoAnswer()
    {
        // Arrange
        var server = await StartHost();
        var port = server.Port;
        await server.DisposeAsync();
        var (_, desktop) = await Typed(port, Code);
        // Act
        var open = await desktop.BeforeBuild(null);
        // Assert
        Assert.IsFalse(open);
        Assert.AreEqual(EngineProblem.NoAnswer, desktop.State.Get().Problem);
    }
}
