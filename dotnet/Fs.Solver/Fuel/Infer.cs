// src/fuel/infer.ts: fuel types inferred from terrain and canopy where no vegetation map exists.
namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class CanopyInput
{
    public required float[] Height { get; set; }
    public required float[] Cover { get; set; }
    public byte[]? Valid { get; set; }
}

public static class Infer
{
    public static bool SouthernAspect(double a) => throw new NotImplementedException();
    public static byte[] InferFuelTypes(Terrain terrain, CanopyInput? canopy = null, byte[]? mask = null, Action<FuelParams>? @params = null) => throw new NotImplementedException();
    public static FuelType InferCell(double z, double slope, double aspect, int landform, double cliffFraction, double h, double c, FuelParams P) => throw new NotImplementedException();
}
