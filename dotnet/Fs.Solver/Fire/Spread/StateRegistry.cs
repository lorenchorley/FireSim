// src/fire/spread/stateRegistry.ts: the registry of the per-cell arrays, for checkpoints.
namespace Fs.Solver.Fire.Spread;

public sealed class PackedState
{
    public required int[] Touched { get; set; }
    /// <summary>Name to typed array (float[], double[], int[], byte[] or ushort[]), in registration order.</summary>
    public required OrderedDictionary<string, Array> Arrays { get; set; }
}

public sealed class StateRegistry
{
    public T[] Touched<T>(string name, T[] arr, T def) where T : unmanaged => throw new NotImplementedException();
    public T[] Full<T>(string name, T[] arr) where T : unmanaged => throw new NotImplementedException();
    public PackedState Pack(byte[] touchedFlags) => throw new NotImplementedException();
    public void Unpack(PackedState s, byte[] touchedFlags) => throw new NotImplementedException();
}
