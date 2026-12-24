// The engine of one session as the server sees it (port of desktop/engine.ts), and the two seams a simulation plugs into.
namespace Fs.Host;

/// <summary>What an engine tells the server. Every member may be called from any thread.</summary>
public interface IEngineEvents
{
    /// <summary>One codec frame for the client.</summary>
    void Frame(byte[] bytes);
    /// <summary>A line for the host's log (never a frame's content).</summary>
    void Note(string text);
    /// <summary>The engine is behind with the client's frames (true: read no more) or has caught up.</summary>
    void Busy(bool on);
    /// <summary>The engine failed: it is finished.</summary>
    void Failed(string message);
    /// <summary>The engine has ended, for whatever reason.</summary>
    void Exited();
}

public interface IEngineSession
{
    /// <summary>One frame from the client; the array belongs to the engine.</summary>
    void Receive(byte[] frame);
    /// <summary>Hold the run back while the link to the client is behind, and let it go again.</summary>
    void Hold(bool on);
    /// <summary>End it; completes when its thread is gone.</summary>
    Task TerminateAsync();
}

public delegate IEngineSession EngineFactory(IEngineEvents events);

/// <summary>The simulation of one session (SimHost of src/sim/host.ts). Every member is called on the session's own thread.</summary>
public interface IEngineCore : IDisposable
{
    /// <summary>The simulation exists and has spun up (<c>host.simulation?.isReady</c>).</summary>
    bool IsReady { get; }
    /// <summary>One message of the protocol that passed the guards; <paramref name="frame"/> is the whole codec frame.</summary>
    void Handle(string type, ReadOnlyMemory<byte> frame);
}

/// <summary>What the simulation says to its session.</summary>
public interface IEngineCorePort
{
    /// <summary>A codec frame for the client.</summary>
    void Post(byte[] frame);
    /// <summary>A failure to tell the client: only its first line is sent.</summary>
    void PostError(string message);
    /// <summary>Run <paramref name="next"/> after the messages that wait, and not while the link is behind (the next chunk of a run).</summary>
    void Schedule(Action next);
    /// <summary>Cancelled when the session ends: a long step must look at it and return.</summary>
    CancellationToken Stopping { get; }
}

public delegate IEngineCore EngineCoreFactory(IEngineCorePort port);

/// <summary>Stands where the simulation will: nothing of it is ported yet.</summary>
public sealed class NotPortedEngineCore : IEngineCore
{
    public bool IsReady => false;
    public void Handle(string type, ReadOnlyMemory<byte> frame) => throw new NotImplementedException("The simulation is not in this build yet.");
    public void Dispose() { }
}
