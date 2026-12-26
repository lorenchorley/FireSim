// The cells that release heat in a step: few among many, so they are listed once for both fields.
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
        ReadOnlySpan<float> left = heat;
        int at = 0;
        while (true)
        {
            int next = left.IndexOfAnyExcept(0f);
            if (next < 0) return this;
            at += next;
            if (heat[at] > 0)
            {
                if (Count == _cells.Length) Array.Resize(ref _cells, 2 * Count);
                _cells[Count++] = at;
                Sum += FsConv.D(heat[at]);
            }
            at++;
            left = heat.AsSpan(at);
        }
    }
}
