// src/fire/spread/fuelCache.ts: the fuel of each cell in flat arrays for the spread model.
namespace Fs.Solver.Fire.Spread;

public sealed class FuelCache
{
    public const int FamNone = 0;
    public const int FamVesta2 = 1;
    public const int FamGrass = 2;
    public const int FamHeath = 3;
    public const int FamPine = 4;
    public static IReadOnlyList<FuelFamily> Families => throw new NotImplementedException();
    public static IReadOnlyList<MoistureFamily> MoistureFamilies => throw new NotImplementedException();
    public static IReadOnlyList<GrassState> GrassStates => throw new NotImplementedException();
    public static IReadOnlyList<BarkClass> BarkClasses => throw new NotImplementedException();

    public int N { get; }
    public byte[] Type => throw new NotImplementedException();
    public byte[] FuelClass => throw new NotImplementedException();
    public byte[] Family => throw new NotImplementedException();
    public byte[] MoistureFamily => throw new NotImplementedException();
    public byte[] GrassState => throw new NotImplementedException();
    public byte[] BarkClass => throw new NotImplementedException();
    public byte[] Bits => throw new NotImplementedException();
    public ushort[] Flags => throw new NotImplementedException();
    public float[] SurfaceLoad => throw new NotImplementedException();
    public float[] NearSurfaceLoad => throw new NotImplementedException();
    public float[] ElevatedLoad => throw new NotImplementedException();
    public float[] CanopyLoad => throw new NotImplementedException();
    public float[] FhsS => throw new NotImplementedException();
    public float[] FhsEl => throw new NotImplementedException();
    public float[] BarkHazard => throw new NotImplementedException();
    public float[] HEl => throw new NotImplementedException();
    public float[] HO => throw new NotImplementedException();
    public float[] HOEff => throw new NotImplementedException();
    public float[] Cover => throw new NotImplementedException();
    public float[] Wrf => throw new NotImplementedException();
    public float[] GrassWaf => throw new NotImplementedException();
    public float[] Curing => throw new NotImplementedException();
    public float[] TauF => throw new NotImplementedException();
    public float[] Receptivity => throw new NotImplementedException();
    public byte[] Spreadable => throw new NotImplementedException();

    public FuelCache(FuelMap fuel) => throw new NotImplementedException();

    public void Refresh(FuelMap fuel, int k) => throw new NotImplementedException();
    public FuelFamily FamilyOf(int k) => throw new NotImplementedException();
    public CellFuelParams Load(int k, CellFuelParams @out) => throw new NotImplementedException();
}
