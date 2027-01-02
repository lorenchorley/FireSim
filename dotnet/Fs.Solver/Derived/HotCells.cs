// The cells that release heat in a step: few among many, so they are listed once for both fields.
using System.Runtime.InteropServices;

namespace Fs.Solver.Derived;

public sealed class HotCells
{
    int[] _cells = new int[256];

    public int Count { get; private set; }
    public ReadOnlySpan<int> Cells => _cells.AsSpan(0, Count);
    /// <summary>Sum of the heat of the cells (kW/m²), added one by one in cell order.</summary>
    public double Sum { get; private set; }

    public HotCells Read(float[] heat)
    {
        Count = 0;
        Sum = 0;
        // Nearly all cells hold zero. The search looks at their bits: on whole numbers it skips many at once, on floats one by one.
        ReadOnlySpan<int> bits = MemoryMarshal.Cast<float, int>(heat);
        for (int k = 0; k < heat.Length; k++)
        {
            if (bits[k] == 0)
            {
                int skip = bits[k..].IndexOfAnyExcept(0);
                if (skip < 0) break;
                k += skip;
            }
            if (!(heat[k] > 0)) continue;
            if (Count == _cells.Length) Array.Resize(ref _cells, 2 * _cells.Length);
            _cells[Count++] = k;
            Sum += FsConv.D(heat[k]);
        }
        return this;
    }
}
