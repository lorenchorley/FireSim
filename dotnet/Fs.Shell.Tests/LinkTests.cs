// The phone's side of the desktop link: the services that the application registers, and the desktop host itself
// (Fs.Host, started in-process), which must still ask for "allow the app".
using Fs.Host;
using Fs.Solver.Sim.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Fs.Shell.Tests;

[TestClass]
public sealed class LinkTests
{
    private const string Code = "ABCD2345";

    private sealed class Controllers : ISimControllerFactory
    {
        public ISimController CreateController() => new LocalEngine();
        public ISimController CreateLocalController() => new LocalEngine();
    }

    private static DesktopShell Shell()
    {
        var services = new ServiceCollection();
        services.AddPhoneShell();
        services.AddFireSimApp();
        return services.BuildServiceProvider().GetRequiredService<DesktopShell>();
    }

    private static async Task<(bool Open, EngineProblem? Problem)> Connect(bool allowApp)
    {
        var dist = Directory.CreateTempSubdirectory("fs-phone-").FullName;
        await File.WriteAllTextAsync(System.IO.Path.Combine(dist, "index.html"), "<!doctype html>");
        await using var server = await HostServer.StartAsync(new HostOptions
        {
            DistDir = dist, Code = Code, Name = "Studio PC", AllowedOrigins = allowApp ? Security.AppOrigins : [],
            Engines = WorkerEngines.Create(SimEngineCore.Create()),
        });
        var slot = new DesktopSlot();
        await Desktop.StartDesktop(Shell(), new Prefs(new MemoryPreferenceStore()), slot, new Controllers());
        var desktop = slot.Get().Host!;
        desktop.Choose(EngineChoice.Desktop);
        desktop.TypeAddress($"127.0.0.1:{server.Port}");
        desktop.TypeCode(Code);
        var open = await desktop.BeforeBuild(null);
        var problem = desktop.State.Get().Problem;
        desktop.Release();
        return (open, problem);
    }

    /// <summary>
    /// What:  the application gives the screens a shell of a phone, not the stand-in of AddFireSimApp.
    /// Why:   there would be no address box, and the computer could not be reached.
    /// ELI18: The program knows that it is on a phone.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void AddPhoneShell_BeforeTheScreens_GivesATypedPhoneShell()
    {
        // Arrange
        // Act
        var shell = Shell();
        // Assert
        Assert.AreEqual((true, true, ""), (shell.Phone, shell.Native, shell.Origin));
    }

    /// <summary>
    /// What:  a desktop that allows the app takes the phone; one that does not refuses it.
    /// Why:   the switch "allow the app" of the desktop would let every phone in, or none.
    /// ELI18: The computer lets the phone connect only when the owner permits the app.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(true, true, null)]
    [DataRow(false, false, EngineProblem.NotAllowed)]
    public async Task BeforeBuild_RealHost_FollowsAllowTheApp(bool allowApp, bool expected, EngineProblem? problem)
    {
        // Arrange
        // Act
        var (open, said) = await Connect(allowApp);
        // Assert
        Assert.AreEqual((expected, problem), (open, said));
    }
}
