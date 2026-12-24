// src/core/airPack.ts: the 3-D wind of a view packed into 16-bit integers.
namespace Fs.Solver.Core;

public sealed class PackedWind
{
    public required int Count { get; set; }
    public required (double U, double V, double W) Scale { get; set; }
    public required short[] Q { get; set; }
}

public static class AirPack
{
    public const int WindPackLevels = 32767;
    public const int WindPackBytesPerValue = 2;
    public const int WindPackFixedBytes = 64;
    /// <summary>WIND_PACK_ERROR_PER_SCALE.</summary>
    public static double WindPackErrorPerScale => throw new NotImplementedException();

    public static PackedWind? PackWind(float[] u, float[] v, float[] w) => throw new NotImplementedException();
    public static (float[] U, float[] V, float[] W) UnpackWind(PackedWind p) => throw new NotImplementedException();
    public static double PackedWindBytes(PackedWind p) => throw new NotImplementedException();
    public static (double U, double V, double W) WindPackErrorBound(PackedWind p) => throw new NotImplementedException();
}
