// The simulation of one session: SimHost behind IEngineCore, with codec frames on both sides. Port of the part of
// desktop/engineWorker.ts that holds the simulation; the guards in front of it are in EngineWorker.cs.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fs.Explain;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Host;

public sealed class SimEngineCore : IEngineCore, IHostPort
{
    public const string CannotSendMessage = "The desktop could not send a message of the simulation.";
    public const string CannotEncodeMessage = "The desktop could not encode a message of the simulation.";

    /// <summary>The messages of the protocol; the simulation says nothing to any other type.</summary>
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "init", "run", "pause", "ignite", "edit", "removeEdit", "removeIgnition", "explain", "rewind", "setOption", "setQuality",
    };

    private readonly IEngineCorePort _port;
    private readonly SimHost _host;

    /// <summary>The cores of one session. <paramref name="simulation"/>: extra options (threads, tests).</summary>
    public static EngineCoreFactory Create(SimulationOptions? simulation = null, double? chunkMs = null) => port => new SimEngineCore(port, simulation, chunkMs);

    private SimEngineCore(IEngineCorePort port, SimulationOptions? simulation, double? chunkMs)
    {
        _port = port;
        var options = simulation ?? new SimulationOptions();
        options.ExplainFactory ??= InsightEngine.Create;
        _host = new SimHost(this, new SimHostOptions { Schedule = port.Schedule, Clock = Clock, Simulation = options, ChunkMs = chunkMs });
    }

    /// <summary>
    /// The simulation reads its clock between the parts of a step and of the start. When the session has ended that is where it
    /// stops: the exception goes back to SimHost, which ends the run.
    /// </summary>
    private double Clock()
    {
        _port.Stopping.ThrowIfCancellationRequested();
        return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }

    public bool IsReady => _host.Simulation?.IsReady ?? false;

    public void Handle(string type, ReadOnlyMemory<byte> frame)
    {
        if (!Types.Contains(type)) return;
        ToWorker message;
        try
        {
            message = (ToWorker)Codec.DecodeMessage(Bytes(frame));
        }
        catch (Exception e)
        {
            _port.PostError(e is CodecError ? $"The desktop could not read a message: {e.Message}" : "The desktop could not read a message.");
            return;
        }
        _host.Handle(message);
    }

    private static byte[] Bytes(ReadOnlyMemory<byte> frame) =>
        MemoryMarshal.TryGetArray(frame, out var a) && a.Offset == 0 && a.Count == a.Array!.Length ? a.Array : frame.ToArray();

    void IHostPort.Post(FromWorker msg)
    {
        if (_port.Stopping.IsCancellationRequested) return;
        if (msg is FromWorker.Error error)
        {
            _port.PostError(error.Message);
            return;
        }
        byte[] frame;
        try
        {
            frame = Codec.EncodeMessage(msg);
        }
        catch (Exception e)
        {
            _port.PostError(e is CodecError ? CannotSendMessage : CannotEncodeMessage);
            return;
        }
        _port.Post(frame);
        PictureMemory.Shared.PictureMade();
    }

    public void Dispose() => _host.Dispose();
}
