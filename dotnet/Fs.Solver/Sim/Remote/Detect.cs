// src/sim/remote/detect.ts: is there a FireSim desktop host.
namespace Fs.Solver.Sim.Remote;

public sealed class RemoteHostProbe
{
    /// <summary>Always "firesim-desktop-host".</summary>
    public required string App { get; set; }
    public required double Protocol { get; set; }
    public required bool RequiresCode { get; set; }
}

public sealed class RemoteHostInfo
{
    public required string App { get; set; }
    public required double Protocol { get; set; }
    public required string Name { get; set; }
    public required double Cores { get; set; }
    public required string Node { get; set; }
    public required double Sessions { get; set; }
    public required double MaxSessions { get; set; }
}

public sealed class DetectHostOptions
{
    public string? Base { get; set; }
    public HttpMessageHandler? Handler { get; set; }
    public double? TimeoutMs { get; set; }
}

public static class Detect
{
    public static Task<RemoteHostProbe?> DetectHost(DetectHostOptions? o = null) => throw new NotImplementedException();
}
