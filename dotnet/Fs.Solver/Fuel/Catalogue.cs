// src/fuel/catalogue.ts: the fuel types and fuel classes.
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

public enum TfiThreshold
{
    [Wire("minSfaz")] MinSfaz,
    [Wire("minLmz")] MinLmz,
}

public sealed class ResolvedFuelClass : FuelTypeInfo
{
    public required int ClassId { get; set; }
    public required string ClassName { get; set; }
    public double? Lut { get; set; }
    public required double CuringOffset { get; set; }
    public MoistureOffsetIfKbdiBelow? MoistureOffsetIfKbdiBelow { get; set; }
    public GrassState? GrassStateFixed { get; set; }
    public required double TotalFineLoad { get; set; }
}

public static class Catalogue
{
    public const int ClassInfer = 255;

    // TFI of the formations whose type row differs.
    static TfiRange TfiWsfGrassy => Tfi(10, 15, 50);
    static TfiRange TfiFreshwaterWetland => Tfi(6, 10, 35);
    static TfiRange TfiForestedWetland => Tfi(7, 10, 35);

    // Fraction of the total fine load in each of surface / near-surface / elevated for "total k" classes.
    static readonly (double S, double Ns, double El) GrassSplit = (1.0 / 5.1, 4.1 / 5.1, 0);
    static readonly (double S, double Ns, double El) HeathSplit = (0.25, 0.25, 0.5);
    static readonly (double S, double Ns, double El) AlpineSplit = (3 / 12.6, 4.6 / 12.6, 5 / 12.6);

    static readonly FuelTypeInfo[] Types =
    [
        Row(FuelType.NonFuel, "Non-fuel (rock, cliff, road)", FuelFamily.None, MoistureFamily.None, "Non-combustible",
            L(0, 0), L(0, 0), L(0, 0), L(0, 0), L(0, 0),
            Fhs(0, 0, 0), nsH: 0, elH: 0, canopyH: 0, cover: 0, lai: 0, wrf: 1, wet: false, spot: false, bark: BarkClass.None,
            residence: 0, receptivity: 0, refCanopy: 0, colour: "#9e9e9e"),
        Row(FuelType.Water, "Water", FuelFamily.None, MoistureFamily.None, "Non-combustible",
            L(0, 0), L(0, 0), L(0, 0), L(0, 0), L(0, 0),
            Fhs(0, 0, 0), nsH: 0, elH: 0, canopyH: 0, cover: 0, lai: 0, wrf: 1, wet: false, spot: false, bark: BarkClass.None,
            residence: 0, receptivity: 0, refCanopy: 0, colour: "#3b7dd8"),
        Row(FuelType.Grassland, "Grassland", FuelFamily.Grass, MoistureFamily.Grass, "Grassland",
            L(1.0, 0.9), L(4.1, 0.9), L(0, 0), L(0, 0), L(0, 0),
            Fhs(1, 3, 0), nsH: 0.3, elH: 0, canopyH: 0, cover: 0, lai: 0, wrf: 1.2, wet: false, spot: false, bark: BarkClass.None,
            residence: 10, receptivity: 1.0, refCanopy: 0, colour: "#e3c565", grassWaf: 1.0, tfi: Tfi(2, 3, 10)),
        Row(FuelType.GrassyWoodland, "Grassy woodland", FuelFamily.Grass, MoistureFamily.Grass, "Woodland",
            L(8, 0.4), L(2, 0.4), L(0.5, 0.2), L(2.11, 0.1), L(4.5, 0.3),
            Fhs(3.0, 2.6, 2.2), nsH: 0.2, elH: 1.0, canopyH: 15, cover: 0.3, lai: 1.0, wrf: 2.5, wet: false, spot: true, bark: BarkClass.Mixed,
            residence: 15, receptivity: 0.9, refCanopy: 0.3, colour: "#b9c46a", grassWaf: 0.5, tfi: Tfi(5, 8, 40)),
        Row(FuelType.DryForestShrubby, "Dry forest (shrubby)", FuelFamily.Vesta2, MoistureFamily.Forest, "Forest",
            L(14.5, 0.17), L(1.9, 0.17), L(4.9, 0.2), L(2.67, 0.1), L(3.5, 0.3),
            Fhs(3.4, 2.9, 3.3), nsH: 0.2, elH: 2.0, canopyH: 20, cover: 0.6, lai: 1.5, wrf: 3.5, wet: false, spot: true, bark: BarkClass.Stringy,
            residence: 45, receptivity: 1.0, refCanopy: 0.6, colour: "#6b8e3a", tfi: Tfi(7, 10, 30)),
        Row(FuelType.DryForestGrassy, "Dry forest (grassy)", FuelFamily.Vesta2, MoistureFamily.Forest, "Forest",
            L(11, 0.3), L(2.0, 0.3), L(2, 0.2), L(3.0, 0.1), L(4.5, 0.3),
            Fhs(3.0, 2.8, 2.0), nsH: 0.25, elH: 1.0, canopyH: 20, cover: 0.5, lai: 1.2, wrf: 3.0, wet: false, spot: true, bark: BarkClass.Mixed,
            residence: 40, receptivity: 1.0, refCanopy: 0.5, colour: "#9aa84a", tfi: Tfi(5, 8, 50)),
        Row(FuelType.WetForest, "Wet forest", FuelFamily.Vesta2, MoistureFamily.WetForest, "Wet Forest",
            L(17, 0.35), L(2, 0.35), L(3, 0.15), L(4.0, 0.1), L(6.9, 0.35),
            Fhs(3.7, 3.0, 3.1), nsH: 0.2, elH: 2.0, canopyH: 35, cover: 0.8, lai: 2.5, wrf: 4.5, wet: true, spot: true, bark: BarkClass.Mixed,
            residence: 60, receptivity: 0.5, refCanopy: 0.8, colour: "#2f7a4f", tfi: Tfi(25, 30, 60)),
        Row(FuelType.Rainforest, "Rainforest", FuelFamily.Vesta2, MoistureFamily.WetForest, "Rainforest",
            L(8, 0.75), L(1, 0.75), L(1, 0.3), L(1, 0.1), L(8, 0.3),
            Fhs(2.8, 2.4, 2.6), nsH: 0.2, elH: 2.0, canopyH: 30, cover: 0.95, lai: 4.0, wrf: 5.0, wet: true, spot: false, bark: BarkClass.Smooth,
            residence: 60, receptivity: 0.2, refCanopy: 0.95, colour: "#1b4d3e", avoid: true),
        Row(FuelType.Heath, "Heath", FuelFamily.Heath, MoistureFamily.Heath, "Shrubland",
            L(5, 0.2), L(5, 0.2), L(10, 0.2), L(0, 0), L(0, 0),
            Fhs(2.0, 3.5, 4.0), nsH: 0.4, elH: 1.3, canopyH: 3, cover: 0.1, lai: 0.5, wrf: 1.5, wet: false, spot: false, bark: BarkClass.None,
            residence: 20, receptivity: 0.7, refCanopy: 0, colour: "#b07aa1", tfi: Tfi(7, 10, 30)),
        Row(FuelType.AlpineHeathGrass, "Alpine heath and grass", FuelFamily.Heath, MoistureFamily.Heath, "Shrubland",
            L(3, 0.1), L(4.6, 0.1), L(5, 0.1), L(0, 0), L(0, 0),
            Fhs(2, 3, 3), nsH: 0.3, elH: 1.0, canopyH: 0, cover: 0, lai: 0.3, wrf: 1.5, wet: false, spot: false, bark: BarkClass.None,
            residence: 15, receptivity: 0.6, refCanopy: 0, colour: "#c9a0dc", avoid: true),
        Row(FuelType.SnowGumWoodland, "Snow gum woodland", FuelFamily.Vesta2, MoistureFamily.Forest, "Forest",
            L(15, 0.3), L(1, 0.3), L(2, 0.2), L(1.0, 0.1), L(6.8, 0.3),
            Fhs(3.3, 2.8, 2.8), nsH: 0.2, elH: 2.0, canopyH: 12, cover: 0.5, lai: 1.2, wrf: 2.5, wet: false, spot: true, bark: BarkClass.Smooth,
            residence: 40, receptivity: 0.9, refCanopy: 0.5, colour: "#7fb3a3", tfi: Tfi(5, 8, 40)),
        Row(FuelType.PinePlantation, "Pine plantation", FuelFamily.Pine, MoistureFamily.Pine, "Pine",
            L(10, 0.2), L(2, 0.2), L(2, 0.2), L(1, 0.1), L(10, 0.1),
            Fhs(3.5, 2.0, 2.0), nsH: 0.1, elH: 1.0, canopyH: 20, cover: 0.8, lai: 3.0, wrf: 4.0, wet: false, spot: true, bark: BarkClass.Mixed,
            residence: 45, receptivity: 0.9, refCanopy: 0.8, colour: "#3e5f2b"),
        Row(FuelType.Urban, "Urban / cleared", FuelFamily.Grass, MoistureFamily.Grass, "Grassland (eaten out)",
            L(2, 0.5), L(1, 0.5), L(1, 0.2), L(0, 0), L(2, 0.3),
            Fhs(1, 1, 1), nsH: 0.1, elH: 1.0, canopyH: 8, cover: 0.3, lai: 1.0, wrf: 1.5, wet: false, spot: false, bark: BarkClass.None,
            residence: 30, receptivity: 0.3, refCanopy: 0.3, colour: "#d17c5e", grassWaf: 0.3, grassState: GrassState.EatenOut),
    ];

    /// <summary>FUEL_TYPES, indexed by <see cref="FuelType"/>.</summary>
    public static IReadOnlyList<FuelTypeInfo> FuelTypes { get; } = Array.AsReadOnly(Types);

    static readonly FuelClassInfo[] Classes = BuildClasses();

    public static IReadOnlyList<FuelClassInfo> FuelClasses { get; } = Array.AsReadOnly(Classes);

    static readonly ResolvedFuelClass[] Resolved = Classes.Select(Resolve).ToArray();

    public static int FuelClassCount => Resolved.Length;

    /// <summary>The merged class row of a class id; unknown ids fall back to the NonFuel generic class.</summary>
    public static ResolvedFuelClass ResolveClass(int classId) => (uint)classId < (uint)Resolved.Length ? Resolved[classId] : Resolved[0];

    /// <summary>Generic class id of a FuelType (class 0..12 = FuelType 0..12).</summary>
    public static int GenericClassOf(FuelType type) => (int)type;

    /// <summary>Legend colour of a fuel type.</summary>
    public static string FuelColour(FuelType type) => (uint)(int)type < (uint)Types.Length ? Types[(int)type].Colour : "#9e9e9e";

    /// <summary>TFI minimum interval (years) of a class; NaN when the class has no TFI.</summary>
    public static double TfiMinYears(ResolvedFuelClass cls, TfiThreshold threshold, double avoidYears)
    {
        if (cls.TfiAvoid) return avoidYears;
        TfiRange? t = cls.Tfi;
        if (t == null) return JsRules.NaN;
        return threshold == TfiThreshold.MinSfaz ? t.MinSfaz : t.MinLmz;
    }

    static LayerParams L(double load, double k) => new() { Load = load, K = k };
    static FhsMax Fhs(double s, double ns, double el) => new() { Surface = s, NearSurface = ns, Elevated = el };
    static TfiRange Tfi(double minSfaz, double minLmz, double max) => new() { MinSfaz = minSfaz, MinLmz = minLmz, Max = max };

    static FuelTypeInfo Row(FuelType id, string name, FuelFamily family, MoistureFamily moisture, string afdrs,
        LayerParams surface, LayerParams nearSurface, LayerParams elevated, LayerParams barkLayer, LayerParams canopy,
        FhsMax fhs, double nsH, double elH, double canopyH, double cover, double lai, double wrf, bool wet, bool spot, BarkClass bark,
        double residence, double receptivity, double refCanopy, string colour,
        double? grassWaf = null, GrassState? grassState = null, TfiRange? tfi = null, bool avoid = false) => new()
    {
        Id = id, Name = name, Family = family, MoistureFamily = moisture, AfdrsType = afdrs,
        Surface = surface, NearSurface = nearSurface, Elevated = elevated, Bark = barkLayer, Canopy = canopy,
        FhsMax = fhs, NearSurfaceHeight = nsH, ElevatedHeight = elH, CanopyHeight = canopyH, CanopyCover = cover, Lai = lai, Wrf = wrf,
        GrassWaf = grassWaf, GrassStateDefault = grassState, WetSubmodel = wet, Spotting = spot, BarkClass = bark,
        Tfi = tfi, TfiAvoid = avoid, FlameResidence = residence, Receptivity = receptivity, MoistureRefCanopy = refCanopy, Colour = colour,
    };

    /// <summary>Layer overrides for a class given only as "total t/ha, k".</summary>
    static FuelTypeOverrides Total(double t, double k, (double S, double Ns, double El) split, FuelTypeOverrides o)
    {
        static double R(double v) => FsConv.Round(v * 1000) / 1000;
        o.Surface = L(R(t * split.S), k);
        o.NearSurface = L(R(t * split.Ns), k);
        o.Elevated = L(R(t * split.El), k);
        return o;
    }

    static FuelClassInfo Class(int id, string name, FuelType type, FuelTypeOverrides overrides, double? lut = null, double? curingOffset = null,
        MoistureOffsetIfKbdiBelow? offset = null, GrassState? grassState = null) => new()
    {
        Id = id, Name = name, FuelType = type, Overrides = overrides, Lut = lut, CuringOffset = curingOffset,
        MoistureOffsetIfKbdiBelow = offset, GrassState = grassState,
    };

    /// <summary>Index = class id: the 13 generic classes, then the SVTM vegetation classes.</summary>
    static FuelClassInfo[] BuildClasses()
    {
        var classes = new List<FuelClassInfo>();
        for (int t = 0; t < Core.FuelTypes.Count; t++) classes.Add(Class(t, Types[t].Name, (FuelType)t, new FuelTypeOverrides()));
        classes.AddRange(
        [
        Class(13, "Sydney Montane Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { }, lut: 30),
        Class(14, "Sydney Hinterland Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Bark = L(2.62, 0.1), CanopyHeight = 25 }, lut: 24),
        Class(15, "Sydney Coastal Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Bark = L(2.62, 0.1) }, lut: 24),
        Class(16, "Sydney Sand Flats Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Bark = L(0.6, 0.1), Spotting = false, BarkClass = Core.BarkClass.Smooth }, lut: 24),
        Class(17, "South East Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Surface = L(10, 0.19), NearSurface = L(2, 0.19), Elevated = L(5, 0.19), Bark = L(3.4, 0.1), Canopy = L(2.7, 0.3), FhsMax = Fhs(3.4, 3.1, 2.5), NearSurfaceHeight = 0.32, ElevatedHeight = 1.7, CanopyHeight = 30 }, lut: 27),
        Class(18, "Southern Tableland Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Surface = L(19, 0.15), NearSurface = L(1, 0.15), Elevated = L(2.5, 0.15), Bark = L(2.55, 0.1), Canopy = L(5.8, 0.3), FhsMax = Fhs(2.8, 2.8, 2.0), NearSurfaceHeight = 0.18, ElevatedHeight = 0.9, Wrf = 3 }, lut: 32),
        Class(19, "Western Slopes Dry Sclerophyll Forests", FuelType.DryForestShrubby, new FuelTypeOverrides { Surface = L(12, 0.16), NearSurface = L(0.5, 0.16), Elevated = L(2.5, 0.15), Bark = L(0.86, 0.1), Canopy = L(2.7, 0.3), FhsMax = Fhs(3.2, 2.7, 3.0), Wrf = 3, Spotting = false }, lut: 33),
        Class(20, "Central Gorge Dry Sclerophyll Forests", FuelType.DryForestGrassy, new FuelTypeOverrides { NearSurface = L(1, 0.3), FhsMax = Fhs(3.1, 2.7, 2.8) }, lut: 16),
        Class(21, "North-west Slopes Dry Sclerophyll Woodlands", FuelType.DryForestGrassy, new FuelTypeOverrides { Surface = L(12, 0.16), NearSurface = L(1, 0.16), Elevated = L(2.5, 0.15), Bark = L(0.86, 0.1), FhsMax = Fhs(3.2, 2.7, 3.0), Wrf = 2.5 }, lut: 33),
        Class(22, "Northern Hinterland Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Bark = L(4.5, 0.1), CanopyHeight = 40, Wrf = 4.0, Tfi = TfiWsfGrassy }, lut: 4),
        Class(23, "North Coast Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Bark = L(4.5, 0.1) }, lut: 4),
        Class(24, "Northern Escarpment Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Bark = L(4.5, 0.1) }, lut: 4),
        Class(25, "Southern Escarpment Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { }, lut: 5),
        Class(26, "South Coast Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { }, lut: 5),
        Class(27, "Southern Lowland Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Wrf = 4.0, Tfi = TfiWsfGrassy }, lut: 5),
        Class(28, "Southern Tableland Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Surface = L(18, 0.35), NearSurface = L(0, 0.35), Elevated = L(2, 0.15), Bark = L(2.0, 0.1), Canopy = L(6.8, 0.35), FhsMax = Fhs(3.6, 3.0, 2.8), Wrf = 3.5, Tfi = TfiWsfGrassy }, lut: 9),
        Class(29, "Northern Tableland Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Surface = L(18, 0.35), NearSurface = L(0, 0.35), Elevated = L(2, 0.15), Bark = L(3.43, 0.1), Canopy = L(6.8, 0.35), FhsMax = Fhs(3.6, 3.0, 2.8), Tfi = TfiWsfGrassy }, lut: 8),
        Class(30, "Montane Wet Sclerophyll Forests", FuelType.WetForest, new FuelTypeOverrides { Surface = L(24, 0.2), NearSurface = L(0, 0.2), Elevated = L(2, 0.15), Bark = L(2.6, 0.1), Canopy = L(8, 0.35), FhsMax = Fhs(4.0, 3.0, 2.8), Wrf = 3.5, BarkClass = Core.BarkClass.Ribbon, Tfi = TfiWsfGrassy }, lut: 10),
        Class(31, "Rainforests", FuelType.Rainforest, new FuelTypeOverrides { }, lut: 1),
        Class(32, "Sydney Montane Heaths", FuelType.Heath, new FuelTypeOverrides { Surface = L(3, 0.6), NearSurface = L(3.5, 0.6), Elevated = L(5.3, 0.6), ElevatedHeight = 1.5 }, lut: 43),
        Class(33, "Sydney Coastal Heaths", FuelType.Heath, new FuelTypeOverrides { Surface = L(9, 0.07), NearSurface = L(10, 0.07), Elevated = L(17.9, 0.07), ElevatedHeight = 4.0 }, lut: 42),
        Class(34, "Coastal Heath Swamps", FuelType.Heath, Total(12, 0.3, HeathSplit, new FuelTypeOverrides { ElevatedHeight = 1.0, Tfi = TfiFreshwaterWetland }), offset: new MoistureOffsetIfKbdiBelow { Pp = 3, Kbdi = 100 }),
        Class(35, "Montane and Alpine Bogs and Fens", FuelType.AlpineHeathGrass, Total(2.6, 0.7, GrassSplit, new FuelTypeOverrides { Family = FuelFamily.Grass, MoistureFamily = Core.MoistureFamily.Grass, AfdrsType = "Low Wetland" }), lut: 56, grassState: GrassState.EatenOut),
        Class(36, "Montane Lakes", FuelType.Water, new FuelTypeOverrides { }),
        Class(37, "Alpine Fjaeldmarks", FuelType.AlpineHeathGrass, Total(2.6, 0.15, AlpineSplit, new FuelTypeOverrides { ElevatedHeight = 0.25 }), lut: 45),
        Class(38, "Alpine Heaths", FuelType.AlpineHeathGrass, new FuelTypeOverrides { }, lut: 44),
        Class(39, "Alpine Herbfields", FuelType.AlpineHeathGrass, Total(5.8, 0.2, GrassSplit, new FuelTypeOverrides { Family = FuelFamily.Grass, MoistureFamily = Core.MoistureFamily.Grass, AfdrsType = "Grassland" }), lut: 46, curingOffset: -15),
        Class(40, "Subalpine Woodlands", FuelType.SnowGumWoodland, new FuelTypeOverrides { }, lut: 39),
        Class(41, "Southern Tableland Grassy Woodlands", FuelType.GrassyWoodland, new FuelTypeOverrides { }, lut: 38),
        Class(42, "New England Grassy Woodlands", FuelType.GrassyWoodland, new FuelTypeOverrides { Bark = L(3.3, 0.1) }, lut: 37),
        Class(43, "Eastern Riverine Forests", FuelType.WetForest, new FuelTypeOverrides { Wrf = 4.0, Bark = L(3.0, 0.1), Tfi = TfiForestedWetland }),
        Class(44, "Inland Riverine Forests", FuelType.DryForestGrassy, new FuelTypeOverrides { Wrf = 2.5, Tfi = TfiForestedWetland }),
        Class(45, "Inland Rocky Hill Woodlands", FuelType.GrassyWoodland, new FuelTypeOverrides { }),
        Class(46, "Temperate Montane Grasslands", FuelType.Grassland, new FuelTypeOverrides { }, lut: 58),
        Class(47, "Wet Sclerophyll Forests (Grassy sub-formation)", FuelType.WetForest, new FuelTypeOverrides { Wrf = 4.0, Tfi = TfiWsfGrassy }),
        Class(48, "Saline Wetlands", FuelType.Grassland, new FuelTypeOverrides { Family = FuelFamily.Grass, MoistureFamily = Core.MoistureFamily.Grass }, grassState: GrassState.EatenOut),
        ]);
        // Every class that changes loads carries FHS maxima: the rows given without them derive them from the loads.
        static double R(double v) => FsConv.Round(v * 100) / 100;
        foreach (FuelClassInfo c in classes)
        {
            FuelTypeOverrides o = c.Overrides;
            if (o.FhsMax != null || (o.Surface == null && o.NearSurface == null && o.Elevated == null)) continue;
            FuelTypeInfo t = Types[(int)c.FuelType];
            o.FhsMax = Fhs(
                R(Hazard.FhsFromLoad(HazardLayer.Surface, (o.Surface ?? t.Surface).Load)),
                R(Hazard.FhsFromLoad(HazardLayer.NearSurface, (o.NearSurface ?? t.NearSurface).Load)),
                R(Hazard.FhsFromLoad(HazardLayer.Elevated, (o.Elevated ?? t.Elevated).Load)));
        }
        for (int i = 0; i < classes.Count; i++)
            if (classes[i].Id != i) throw new InvalidOperationException($"FUEL_CLASSES[{i}] has id {classes[i].Id}");
        return classes.ToArray();
    }

    /// <summary>A class merged onto its type row. <c>Id</c> stays the FuelType.</summary>
    static ResolvedFuelClass Resolve(FuelClassInfo c)
    {
        FuelTypeInfo t = Types[(int)c.FuelType];
        FuelTypeOverrides o = c.Overrides;
        LayerParams surface = o.Surface ?? t.Surface;
        LayerParams nearSurface = o.NearSurface ?? t.NearSurface;
        LayerParams elevated = o.Elevated ?? t.Elevated;
        return new ResolvedFuelClass
        {
            Id = t.Id,
            Name = o.Name ?? t.Name,
            Family = o.Family ?? t.Family,
            MoistureFamily = o.MoistureFamily ?? t.MoistureFamily,
            AfdrsType = o.AfdrsType ?? t.AfdrsType,
            Surface = surface,
            NearSurface = nearSurface,
            Elevated = elevated,
            Bark = o.Bark ?? t.Bark,
            Canopy = o.Canopy ?? t.Canopy,
            FhsMax = o.FhsMax ?? t.FhsMax,
            NearSurfaceHeight = o.NearSurfaceHeight ?? t.NearSurfaceHeight,
            ElevatedHeight = o.ElevatedHeight ?? t.ElevatedHeight,
            CanopyHeight = o.CanopyHeight ?? t.CanopyHeight,
            CanopyCover = o.CanopyCover ?? t.CanopyCover,
            Lai = o.Lai ?? t.Lai,
            Wrf = o.Wrf ?? t.Wrf,
            GrassWaf = o.GrassWaf ?? t.GrassWaf,
            GrassStateDefault = o.GrassStateDefault ?? t.GrassStateDefault,
            WetSubmodel = o.WetSubmodel ?? t.WetSubmodel,
            Spotting = o.Spotting ?? t.Spotting,
            BarkClass = o.BarkClass ?? t.BarkClass,
            Tfi = o.Tfi ?? (o.TfiAvoid == true ? null : t.Tfi),
            TfiAvoid = o.TfiAvoid ?? (o.Tfi == null && t.TfiAvoid),
            FlameResidence = o.FlameResidence ?? t.FlameResidence,
            Receptivity = o.Receptivity ?? t.Receptivity,
            MoistureRefCanopy = o.MoistureRefCanopy ?? t.MoistureRefCanopy,
            Colour = o.Colour ?? t.Colour,
            ClassId = c.Id,
            ClassName = c.Name,
            Lut = c.Lut,
            CuringOffset = c.CuringOffset ?? 0,
            MoistureOffsetIfKbdiBelow = c.MoistureOffsetIfKbdiBelow,
            GrassStateFixed = c.GrassState ?? t.GrassStateDefault,
            TotalFineLoad = surface.Load + nearSurface.Load + elevated.Load,
        };
    }
}
