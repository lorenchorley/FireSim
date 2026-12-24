// The desktop engine's wiring: the link's two calls (Fs.Solver.Sim.Remote), what this program knows of its own address, and the
// one start of the host object. From src/ui/desktop.ts.
//
// Differences that come from being a program and not a page: nothing has to be loaded ahead or kept for the day the host is
// gone (the screens, the engine and the demo sites are in the program), so there is no warm-up and no site keeper here.
using Fs.Solver.Sim.Remote;

namespace Fs.App;

/// <summary>What the program that holds the screens knows of itself. A phone application types the desktop's address.</summary>
public sealed record DesktopShell
{
    /// <summary>The app's own origin and its scheme with the colon; empty for a program that no host serves.</summary>
    public string Origin { get; init; } = "";
    public string Protocol { get; init; } = "";
    /// <summary>A shell with its own window: it never asks at start-up.</summary>
    public bool Native { get; init; } = true;
    /// <summary>The application on a phone.</summary>
    public bool Phone { get; init; } = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
    /// <summary>The test seam "?desktopaddr=1".</summary>
    public bool DesktopAddr { get; init; }
    /// <summary>The fragment of the address the app was opened with, and the way to change it.</summary>
    public string Hash { get; init; } = "";
    public Action<string> ReplaceHash { get; init; } = _ => { };
}

/// <summary>The test seam (<c>window.__firesimRemote</c>): replaces the link's calls and the reach question.</summary>
public sealed record RemoteSeam(DetectFn? DetectHost = null, ConnectFn? ConnectRemote = null, Func<string, Task<bool>>? Reach = null);

public static class Desktop
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false });

    private static async Task<HostProbe?> DetectHost(DetectRequest request)
    {
        var p = await Detect.DetectHost(new DetectHostOptions { Base = request.Base, TimeoutMs = request.TimeoutMs });
        return p is null ? null : new HostProbe(p.App, p.Protocol, p.RequiresCode);
    }

    private static async Task<DesktopLink> ConnectRemote(ConnectRequest request)
    {
        var c = await Remote.ConnectRemote(new ConnectRemoteOptions
        {
            Base = request.Base,
            Code = request.Code,
            Probe = request.Probe is { } p ? new RemoteHostProbe { App = p.App, Protocol = p.Protocol, RequiresCode = p.RequiresCode } : null,
        });
        return new DesktopLink
        {
            Controller = c.Controller,
            Info = new HostInfo(c.Info.Name, (int)c.Info.Cores, c.Info.Node, (int)c.Info.Sessions, (int)c.Info.MaxSessions),
            RttMs = c.RttMs,
            Close = c.Close,
            OnClosed = c.OnClosed,
        };
    }

    /// <summary>The link's errors in the words of the host object.</summary>
    public static ConnectFn Mapped(ConnectFn connect) => async request =>
    {
        try
        {
            return await connect(request);
        }
        catch (RemoteAuthError e)
        {
            throw new CodeRefused(e.Reason);
        }
        catch (RemoteVersionError e)
        {
            var n = DesktopHost.VersionNumbers(e);
            throw new VersionMismatch(n.Page ?? DesktopHost.HOST_PROTOCOL, n.Host); // the app knows its own version
        }
    };

    /// <summary>Is anything listening at the address? Any answer counts; a silence or a refused connection does not.</summary>
    public static async Task<bool> Reachable(string hostBase)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(3000));
            var url = (hostBase.EndsWith('/') ? hostBase[..^1] : hostBase) + "/__firesim/host";
            using var answer = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The environment of the host object for this program.</summary>
    public static HostEnv Env(DesktopShell shell, Prefs prefs, DesktopSlot slot, ISimControllerFactory controllers, RemoteSeam? seam = null, Action<Action>? post = null)
    {
        // A phone application, or a program asked to act like one (the test seam): the person types where the desktop is.
        var typed = shell.Phone || shell.DesktopAddr;
        return new HostEnv
        {
            Origin = shell.Origin,
            Protocol = shell.Protocol,
            Native = shell.Native,
            Typed = typed,
            Address = typed ? DesktopAddress.LoadAddress(prefs) : "",
            SaveAddress = text => DesktopAddress.SaveAddress(prefs, text),
            Reach = seam?.Reach ?? Reachable,
            Hash = shell.Hash,
            ReplaceHash = shell.ReplaceHash,
            Detect = seam?.DetectHost ?? DetectHost,
            Connect = Mapped(seam?.ConnectRemote ?? ConnectRemote),
            PublishRun = run => slot.State.Set(s => s with { Run = run }),
            // Only where a host serves the app: this device's engine is made while that host is up.
            Standby = typed ? null : controllers.CreateLocalController,
            Post = post ?? (a => a()),
        };
    }

    /// <summary>Puts the host object in the slot when there is one; nothing changes otherwise.</summary>
    public static async Task StartDesktop(DesktopShell shell, Prefs prefs, DesktopSlot slot, ISimControllerFactory controllers, RemoteSeam? seam = null, Action<Action>? post = null)
    {
        var host = await DesktopHost.StartDesktopHost(Env(shell, prefs, slot, controllers, seam, post));
        if (host is not null) slot.State.Set(s => s with { Host = host });
    }
}

/// <summary>Starts the desktop engine once for an application instance, on the screens' own thread.</summary>
public sealed class DesktopStarter(DesktopShell shell, Prefs prefs, DesktopSlot slot, IServiceProvider provided)
{
    private Task? _started;

    /// <summary>The test seams, read at the first <see cref="Start"/> only.</summary>
    public DesktopShell Shell { get; set; } = shell;
    public RemoteSeam? Seam { get; set; } = (RemoteSeam?)provided.GetService(typeof(RemoteSeam));

    public Task Start(ISimControllerFactory controllers)
    {
        if (_started is not null) return _started;
        // A link speaks from its socket's thread: what it says is brought back to the screens' thread.
        var screens = SynchronizationContext.Current;
        Action<Action>? post = screens is null ? null : a => screens.Post(_ => a(), null);
        return _started = Desktop.StartDesktop(Shell, prefs, slot, controllers, Seam, post);
    }
}

/// <summary>A new run takes the open desktop link when Desktop was chosen (<c>createController</c> of src/ui/modules.ts).</summary>
public sealed class DesktopControllerFactory(ISimControllerFactory inner, DesktopSlot slot) : ISimControllerFactory
{
    public ISimController CreateController() => slot.Get().Host?.Take() ?? inner.CreateController();

    public ISimController CreateLocalController() => inner.CreateLocalController();
}
