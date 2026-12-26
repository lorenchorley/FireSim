// src/fire/spread/fuelCache.ts: the fuel of each cell in flat arrays for the spread model.
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel;

namespace Fs.Solver.Fire.Spread;

public sealed class FuelCache
{
    public const int FamNone = 0;
    public const int FamVesta2 = 1;
    public const int FamGrass = 2;
    public const int FamHeath = 3;
    public const int FamPine = 4;

    // The order of these lists gives the codes stored in the arrays; it is not the order of the enums.
    static readonly FuelFamily[] s_families = [FuelFamily.None, FuelFamily.Vesta2, FuelFamily.Grass, FuelFamily.Heath, FuelFamily.Pine];
    static readonly MoistureFamily[] s_moistureFamilies =
    [
        Core.MoistureFamily.None, Core.MoistureFamily.Forest, Core.MoistureFamily.WetForest, Core.MoistureFamily.Heath, Core.MoistureFamily.Grass,
        Core.MoistureFamily.Pine,
    ];
    static readonly GrassState[] s_grassStates = [Core.GrassState.Natural, Core.GrassState.Grazed, Core.GrassState.EatenOut];
    static readonly BarkClass[] s_barkClasses = [Core.BarkClass.None, Core.BarkClass.Smooth, Core.BarkClass.Stringy, Core.BarkClass.Ribbon, Core.BarkClass.Mixed];

    public static IReadOnlyList<FuelFamily> Families => s_families;
    public static IReadOnlyList<MoistureFamily> MoistureFamilies => s_moistureFamilies;
    public static IReadOnlyList<GrassState> GrassStates => s_grassStates;
    public static IReadOnlyList<BarkClass> BarkClasses => s_barkClasses;

    public int N { get; }
    public byte[] Type { get; }
    public byte[] FuelClass { get; }
    public byte[] Family { get; }
    public byte[] MoistureFamily { get; }
    public byte[] GrassState { get; }
    public byte[] BarkClass { get; }
    /// <summary>Bit 0 under woodland, 1 wet submodel, 2 spotting.</summary>
    public byte[] Bits { get; }
    public ushort[] Flags { get; }
    public float[] SurfaceLoad { get; }
    public float[] NearSurfaceLoad { get; }
    public float[] ElevatedLoad { get; }
    public float[] CanopyLoad { get; }
    public float[] FhsS { get; }
    public float[] FhsEl { get; }
    public float[] BarkHazard { get; }
    public float[] HEl { get; }
    public float[] HO { get; }
    public float[] HOEff { get; }
    public float[] Cover { get; }
    public float[] Wrf { get; }
    public float[] GrassWaf { get; }
    public float[] Curing { get; }
    public float[] TauF { get; }
    public float[] Receptivity { get; }
    /// <summary>1 where the family has enough fine fuel to spread at all.</summary>
    public byte[] Spreadable { get; }

    CellFuelParams? _scratch;

    public FuelCache(FuelMap fuel) : this(fuel.Grid.Nx * fuel.Grid.Ny)
    {
        for (int k = 0; k < N; k++) Refresh(fuel, k);
    }

    /// <summary>The empty arrays of n cells (the tests fill them without a fuel map).</summary>
    internal FuelCache(int n)
    {
        N = n;
        Type = new byte[n];
        FuelClass = new byte[n];
        Family = new byte[n];
        MoistureFamily = new byte[n];
        GrassState = new byte[n];
        BarkClass = new byte[n];
        Bits = new byte[n];
        Flags = new ushort[n];
        SurfaceLoad = new float[n];
        NearSurfaceLoad = new float[n];
        ElevatedLoad = new float[n];
        CanopyLoad = new float[n];
        FhsS = new float[n];
        FhsEl = new float[n];
        BarkHazard = new float[n];
        HEl = new float[n];
        HO = new float[n];
        HOEff = new float[n];
        Cover = new float[n];
        Wrf = new float[n];
        GrassWaf = new float[n];
        Curing = new float[n];
        TauF = new float[n];
        Receptivity = new float[n];
        Spreadable = new byte[n];
    }

    static byte CodeOf<T>(T[] list, T v)
    {
        int i = Array.IndexOf(list, v);
        return i < 0 ? (byte)0 : (byte)i;
    }

    /// <summary>Resolves cell k again from the fuel map (after an edit).</summary>
    public void Refresh(FuelMap fuel, int k) => Store(k, FuelMapExt.FuelParamsInto(fuel, k, _scratch ??= FuelMapExt.MakeCellFuelParams()));

    internal void Store(int k, CellFuelParams p)
    {
        Type[k] = (byte)p.Type;
        FuelClass[k] = FsConv.ToUint8(p.FuelClass);
        Family[k] = CodeOf(s_families, p.Family);
        MoistureFamily[k] = CodeOf(s_moistureFamilies, p.MoistureFamily);
        GrassState[k] = CodeOf(s_grassStates, p.GrassState);
        BarkClass[k] = CodeOf(s_barkClasses, p.BarkClass);
        Bits[k] = (byte)((p.UnderWoodland ? 1 : 0) | (p.WetSubmodel ? 2 : 0) | (p.Spotting ? 4 : 0));
        Flags[k] = FsConv.ToUint16(p.Flags);
        SurfaceLoad[k] = (float)p.SurfaceLoad;
        NearSurfaceLoad[k] = (float)p.NearSurfaceLoad;
        ElevatedLoad[k] = (float)p.ElevatedLoad;
        CanopyLoad[k] = (float)p.CanopyLoad;
        FhsS[k] = (float)p.FhsS;
        FhsEl[k] = (float)p.FhsEl;
        BarkHazard[k] = (float)p.BarkHazard;
        HEl[k] = (float)p.HEl;
        HO[k] = (float)p.HO;
        HOEff[k] = (float)p.HOEff;
        Cover[k] = (float)p.Cover;
        Wrf[k] = (float)p.Wrf;
        GrassWaf[k] = (float)p.GrassWaf;
        Curing[k] = (float)p.Curing;
        TauF[k] = (float)p.TauF;
        Receptivity[k] = (float)p.Receptivity;
        double fl = p.SurfaceLoad + p.NearSurfaceLoad;
        bool ok = p.Family switch
        {
            FuelFamily.Vesta2 => fl >= FireModelParams.MinFineLoad.Vesta2,
            FuelFamily.Pine => fl >= FireModelParams.MinFineLoad.Pine,
            FuelFamily.Grass => fl >= FireModelParams.MinFineLoad.Grass,
            FuelFamily.Heath => fl + p.ElevatedLoad >= FireModelParams.MinFineLoad.Heath,
            _ => false,
        };
        Spreadable[k] = ok && p.Type != FuelType.NonFuel && p.Type != FuelType.Water ? (byte)1 : (byte)0;
    }

    /// <summary>Family of cell k.</summary>
    public FuelFamily FamilyOf(int k) => s_families[Family[k]];

    /// <summary>Fills <paramref name="out"/> with the parameters of cell k. The fields that are not cached get neutral values.</summary>
    public CellFuelParams Load(int k, CellFuelParams @out)
    {
        @out.FhsNs = 0;
        @out.BarkLoad = 0;
        @out.HNs = 0;
        @out.Lai = 0;
        @out.CRef = 0;
        @out.FaBlendW = 0;
        @out.MoistureOffset = 0;
        @out.TimeSinceFire = double.NaN;
        @out.Type = (FuelType)Type[k];
        @out.FuelClass = FuelClass[k];
        @out.Family = s_families[Family[k]];
        @out.MoistureFamily = s_moistureFamilies[MoistureFamily[k]];
        @out.SurfaceLoad = FsConv.D(SurfaceLoad[k]);
        @out.NearSurfaceLoad = FsConv.D(NearSurfaceLoad[k]);
        @out.ElevatedLoad = FsConv.D(ElevatedLoad[k]);
        @out.CanopyLoad = FsConv.D(CanopyLoad[k]);
        @out.FhsS = FsConv.D(FhsS[k]);
        @out.FhsEl = FsConv.D(FhsEl[k]);
        @out.BarkHazard = FsConv.D(BarkHazard[k]);
        @out.HEl = FsConv.D(HEl[k]);
        @out.HO = FsConv.D(HO[k]);
        @out.HOEff = FsConv.D(HOEff[k]);
        @out.Cover = FsConv.D(Cover[k]);
        @out.Wrf = FsConv.D(Wrf[k]);
        @out.GrassState = s_grassStates[GrassState[k]];
        @out.GrassWaf = FsConv.D(GrassWaf[k]);
        @out.Curing = FsConv.D(Curing[k]);
        int b = Bits[k];
        @out.UnderWoodland = (b & 1) != 0;
        @out.WetSubmodel = (b & 2) != 0;
        @out.Spotting = (b & 4) != 0;
        @out.BarkClass = s_barkClasses[BarkClass[k]];
        @out.TauF = FsConv.D(TauF[k]);
        @out.Receptivity = FsConv.D(Receptivity[k]);
        @out.Flags = Flags[k];
        return @out;
    }
}
