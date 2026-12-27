// The cells that release heat in a step: few among many, so they are listed once for both fields.
using System.Numerics;
using System.Runtime.InteropServices;

namespace Fs.Solver.Derived;

public sealed class HotCells
{
    /// <summary>Vectors, and with them floats, that are checked at once.</summary>
    const int Wide = 8;
    static readonly int Block = Wide * Vector<uint>.Count;
    int[] _cells = new int[256];

    public int Count { get; private set; }
    public ReadOnlySpan<int> Cells => _cells.AsSpan(0, Count);
    /// <summary>Sum of the heat of the cells (kW/m²), added one by one in cell order.</summary>
    public double Sum { get; private set; }

    public HotCells Read(float[] heat)
    {
        Count = 0;
        Sum = 0;
        // Nearly all blocks hold only zeros: their bits joined together stay zero. This only skips, so the width of a vector changes no result.
        ReadOnlySpan<Vector<uint>> bits = MemoryMarshal.Cast<float, Vector<uint>>(heat);
        int at = 0;
        for (int from = 0; from < heat.Length; from += Block)
        {
            int to = Math.Min(from + Block, heat.Length);
            if (at + Wide <= bits.Length)
            {
                ReadOnlySpan<Vector<uint>> b = bits.Slice(at, Wide);
                at += Wide;
                if ((b[0] | b[1] | b[2] | b[3] | b[4] | b[5] | b[6] | b[7]) == Vector<uint>.Zero) continue;
            }
            if (Count + Block > _cells.Length) Array.Resize(ref _cells, 2 * _cells.Length + Block);
            for (int k = from; k < to; k++)
            {
                if (!(heat[k] > 0)) continue;
                _cells[Count++] = k;
                Sum += FsConv.D(heat[k]);
            }
        }
        return this;
    }
}
