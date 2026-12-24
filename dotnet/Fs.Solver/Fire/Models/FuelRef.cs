// src/fire/models/fuelRef.ts: the reference fuel rows the models use, by type and class.
// The caches are shared by the threads of the process; a value is built once per key and does not change.
using System.Collections.Concurrent;
using Fs.Solver.Fuel;

namespace Fs.Solver.Fire.Models;

public sealed class ModelFuelRow
{
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required double S { get; set; }
    public required double Ns { get; set; }
    public required double El { get; set; }
    public required double Bark { get; set; }
    public required double Canopy { get; set; }
    public required double FhsS { get; set; }
    public required double FhsNs { get; set; }
    public required double FhsEl { get; set; }
    public required double HNs { get; set; }
    public required double HEl { get; set; }
    public required double HO { get; set; }
    public required double Cover { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public required double GrassWaf { get; set; }
    public GrassState? GrassState { get; set; }
    public required bool WetSubmodel { get; set; }
    public required bool Spotting { get; set; }
    public required BarkClass BarkClass { get; set; }
    public required double TauF { get; set; }
    public required double Receptivity { get; set; }
    public required double CRef { get; set; }
}

public sealed class ModelClassOverrides
{
    public FuelFamily? Family { get; set; }
    public MoistureFamily? MoistureFamily { get; set; }
    public GrassState? GrassState { get; set; }
    public double? CuringOffset { get; set; }
    public double? Wrf { get; set; }
    public bool? Spotting { get; set; }
}

public static class FuelRef
{
    // null: the catalogue of Fuel.Catalogue.
    static IReadOnlyDictionary<FuelType, FuelTypeInfo>? s_types;
    static IReadOnlyList<FuelClassInfo>? s_classes;
    static readonly ConcurrentDictionary<FuelType, ModelFuelRow> RowCache = new();
    static readonly ConcurrentDictionary<int, ModelClassOverrides?> ClassCache = new();
    static readonly ConcurrentDictionary<FuelType, CellFuelParams> GenericCache = new();

    /// <summary>Substitutes the fuel catalogue (null restores the catalogue of fuel/).</summary>
    public static void RegisterFuelCatalogue(IReadOnlyDictionary<FuelType, FuelTypeInfo>? types, IReadOnlyList<FuelClassInfo>? classes = null)
    {
        s_types = types;
        s_classes = classes;
        RowCache.Clear();
        ClassCache.Clear();
        GenericCache.Clear();
    }

    static FuelTypeInfo TypeInfo(FuelType type)
    {
        if (s_types is { } t) return t.TryGetValue(type, out FuelTypeInfo? info) ? info : t[FuelType.NonFuel];
        IReadOnlyList<FuelTypeInfo> list = Catalogue.FuelTypes;
        int i = (int)type;
        return i >= 0 && i < list.Count ? list[i] : list[(int)FuelType.NonFuel];
    }

    static ModelFuelRow RowFromInfo(FuelTypeInfo info)
    {
        var r = new ModelFuelRow
        {
            Family = info.Family, MoistureFamily = info.MoistureFamily, S = info.Surface.Load, Ns = info.NearSurface.Load, El = info.Elevated.Load,
            Bark = info.Bark.Load, Canopy = info.Canopy.Load, FhsS = info.FhsMax.Surface, FhsNs = info.FhsMax.NearSurface, FhsEl = info.FhsMax.Elevated,
            HNs = info.NearSurfaceHeight, HEl = info.ElevatedHeight, HO = info.CanopyHeight, Cover = info.CanopyCover, Lai = info.Lai, Wrf = info.Wrf,
            GrassWaf = info.GrassWaf ?? 1, WetSubmodel = info.WetSubmodel, Spotting = info.Spotting, BarkClass = info.BarkClass,
            TauF = info.FlameResidence, Receptivity = info.Receptivity, CRef = info.MoistureRefCanopy,
        };
        if (info.GrassStateDefault is { } gs) r.GrassState = gs;
        return r;
    }

    /// <summary>Steady-state row of a fuel type (unknown types resolve to NonFuel).</summary>
    public static ModelFuelRow FuelRow(FuelType type) => RowCache.GetOrAdd(type, static t => RowFromInfo(TypeInfo(t)));

    /// <summary>Model-relevant overrides of a fuel class id (null for the generic classes 0–12 and unknown ids).</summary>
    public static ModelClassOverrides? ClassOverrides(int? fuelClass)
    {
        if (fuelClass is not { } id || id < 13) return null;
        return ClassCache.GetOrAdd(id, static i => OverridesOf(i));
    }

    static ModelClassOverrides? OverridesOf(int id)
    {
        IReadOnlyList<FuelClassInfo> classes = s_classes ?? Catalogue.FuelClasses;
        FuelClassInfo? c = id < classes.Count ? classes[id] : null;
        if (c is null) return null;
        var r = new ModelClassOverrides();
        if (c.Overrides.Family is { } f) r.Family = f;
        if (c.Overrides.MoistureFamily is { } m) r.MoistureFamily = m;
        GrassState? gs = c.GrassState ?? c.Overrides.GrassStateDefault;
        if (gs is { } g) r.GrassState = g;
        if (c.CuringOffset is { } co) r.CuringOffset = co;
        if (c.Overrides.Wrf is { } w) r.Wrf = w;
        if (c.Overrides.Spotting is { } s) r.Spotting = s;
        return r;
    }

    /// <summary>Model family of a (type, class) pair.</summary>
    public static FuelFamily FamilyOf(FuelType type, int? fuelClass = null) => ClassOverrides(fuelClass)?.Family ?? FuelRow(type).Family;

    /// <summary>Moisture family of a (type, class) pair.</summary>
    public static MoistureFamily MoistureFamilyOf(FuelType type, int? fuelClass = null) => ClassOverrides(fuelClass)?.MoistureFamily ?? FuelRow(type).MoistureFamily;

    /// <summary>Grass wind factor of a type row for an overstorey cover.</summary>
    public static double GrassWafFor(FuelType type, double cover)
    {
        if (type == FuelType.GrassyWoodland)
        {
            return cover < FireModelParams.Grass.WoodlandCoverSplit ? FireModelParams.Grass.WoodlandWafOpen : FireModelParams.Grass.WoodlandWafClosed;
        }
        return FuelRow(type).GrassWaf;
    }

    /// <summary>CellFuelParams of a steady-state type row (generic class = type id).</summary>
    public static CellFuelParams CellParamsFromRow(FuelType type, ModelFuelRow row, bool grassReference = false)
    {
        double barkHazard = row.Bark <= 0 ? 0 : row.Bark <= 1 ? 1 : row.Bark <= 2 ? 2 : row.Bark <= 5 ? 3 : 4;
        return new CellFuelParams
        {
            Type = type, FuelClass = (int)type, Family = row.Family, MoistureFamily = row.MoistureFamily,
            SurfaceLoad = row.S, NearSurfaceLoad = row.Ns, ElevatedLoad = row.El, BarkLoad = row.Bark, CanopyLoad = row.Canopy,
            FhsS = row.FhsS, FhsNs = row.FhsNs, FhsEl = row.FhsEl, BarkHazard = barkHazard, HNs = row.HNs, HEl = row.HEl, HO = row.HO, HOEff = row.HO,
            Cover = row.Cover, Lai = row.Lai, Wrf = row.Wrf,
            GrassState = grassReference ? GrassState.Natural : (row.GrassState ?? Grass.GrassStateFromLoad(row.S + row.Ns)),
            GrassWaf = GrassWafFor(type, row.Cover), Curing = 100, UnderWoodland = false, WetSubmodel = row.WetSubmodel,
            Spotting = row.Spotting, BarkClass = row.BarkClass, TauF = row.TauF, Receptivity = row.Receptivity, CRef = row.CRef,
            FaBlendW = 0, MoistureOffset = 0, Flags = 0, TimeSinceFire = double.NaN,
        };
    }

    /// <summary>Generic-fuel reference of a type. Cached: do not change it.</summary>
    public static CellFuelParams GenericCellParams(FuelType type) => GenericCache.GetOrAdd(type, static t => CellParamsFromRow(t, FuelRow(t), true));
}
