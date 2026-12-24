using System.Runtime.InteropServices;

namespace Fs.Reference;

/// <summary>Arrays of doubles in a restart file: the length, then the 64-bit values as this computer holds them.</summary>
static class Binary
{
    const int Part = 1 << 20;

    public static void Write(BinaryWriter to, double[] a)
    {
        to.Write(a.Length);
        for (int n = 0; n < a.Length; n += Part) to.Write(MemoryMarshal.AsBytes(a.AsSpan(n, Math.Min(Part, a.Length - n))));
    }

    public static void Read(BinaryReader from, double[] a)
    {
        if (from.ReadInt32() != a.Length) throw new InvalidDataException("the restart file has an array of another size");
        for (int n = 0; n < a.Length; n += Part) from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan(n, Math.Min(Part, a.Length - n))));
    }
}
