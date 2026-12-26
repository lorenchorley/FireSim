// What the screens rely on of the desktop link (Fs.Solver.Sim.Remote), and the run that computes on the desktop. From src/ui/desktopTypes.ts.
namespace Fs.App;

/// <summary>What a host says to anyone, before the code.</summary>
public sealed record HostProbe(string App, double Protocol, bool RequiresCode);

/// <summary>What the host says of itself in its welcome, after the right code.</summary>
public sealed record HostInfo(string Name, int Cores, string Node, int Sessions = 0, int MaxSessions = 0);

/// <summary>An open engine session on the desktop.</summary>
public sealed class DesktopLink
{
    public required ISimController Controller { get; init; }
    public required HostInfo Info { get; init; }
    /// <summary>The round trip in ms, or null before the first ping came back.</summary>
    public required Func<double?> RttMs { get; init; }
    /// <summary>The app closes the link (this does not call <see cref="OnClosed"/>).</summary>
    public required Action Close { get; init; }
    /// <summary>
    /// The callback is called once when the link ends for any reason but Close(); gives back the way to stop listening.
    /// Null: an error of the controller is then taken for the link's end.
    /// </summary>
    public Func<Action<string>, Action>? OnClosed { get; init; }
}

public sealed record DetectRequest(string Base, int TimeoutMs);

public sealed record ConnectRequest(string Base, string Code, HostProbe? Probe = null);

public delegate Task<HostProbe?> DetectFn(DetectRequest request);

public delegate Task<DesktopLink> ConnectFn(ConnectRequest request);

/// <summary>The run that computes on the desktop, as the screens read it.</summary>
public sealed record DesktopRun
{
    /// <summary>The label on the map.</summary>
    public required string Label { get; init; }
    /// <summary>The help line of the Insights tab's error note (null once the run was started again on this device).</summary>
    public string? Help { get; init; }
    public required string Name { get; init; }
    public required int Cores { get; init; }
    public required string Node { get; init; }
    public required Func<double?> RttMs { get; init; }
    /// <summary>The link is gone: the run's engine is no longer there.</summary>
    public bool Closed { get; init; }
    /// <summary>The link's own sentence for it.</summary>
    public string? ClosedReason { get; init; }
    /// <summary>The person chose "Continue on this device".</summary>
    public bool Restarted { get; init; }
}
