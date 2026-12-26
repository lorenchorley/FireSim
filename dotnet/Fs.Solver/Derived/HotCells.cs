// The cells that release heat in a step: few among many, so they are listed once for both fields.
namespace Fs.Solver.Derived;

public sealed class HotCells
{
    const int Block = 64;
    int[] _cells = new int[256];

    public int Count { get; private set; }
    public ReadOnlySpan<int> Cells => _cells.AsSpan(0, Count);
    /// <summary>Sum of the heat of the cells (kW/m²), added one by one in cell order.</summary>
    public double Sum { get; private set; }

    public HotCells Read(float[] heat)
    {
        Count = 0;
        Sum = 0;
        // Nearly all blocks hold only zeros, and that check is quick.
        for (int from = 0; from < heat.Length; from += Block)
        {
            int to = Math.Min(from + Block, heat.Length);
            if (!heat.AsSpan(from, to - from).ContainsAnyExcept(0f)) continue;
            if (Count + Block > _cells.Length) Array.Resize(ref _cells, 2 * _cells.Length);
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
