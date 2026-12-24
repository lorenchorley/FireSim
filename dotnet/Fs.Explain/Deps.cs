// src/explain/deps.ts: the class-resolved fuel of a cell. The functions that the TypeScript only re-exports are called where they live.
using Fs.Solver.Fuel;

namespace Fs.Explain;

public static class Deps
{
    /// <summary>A typed-array read with the TypeScript's <c>?? dflt</c> past the end.</summary>
    public static double At(float[] a, int k, double dflt) => (uint)k < (uint)a.Length ? a[k] : dflt;

    static int ClassAt(FuelMap fuel, int k) => fuel.FuelClass is { } c && k < c.Length ? c[k] : Catalogue.ClassInfer;

    /// <summary>The catalogue row of a fuel type; null for an unknown type.</summary>
    public static FuelTypeInfo? TypeRow(int t) => t >= 0 && t < Catalogue.FuelTypes.Count ? Catalogue.FuelTypes[t] : null;

    static FuelTypeInfo? TypeAt(FuelMap fuel, int k) => TypeRow(fuel.Type[k]);

    /// <summary>Class-resolved fuel family of cell k (class overrides the type, e.g. Alpine Herbfields → grass).</summary>
    public static FuelFamily FamilyAt(FuelMap fuel, int k)
    {
        int cls = ClassAt(fuel, k);
        if (cls != Catalogue.ClassInfer) return Catalogue.ResolveClass(cls).Family;
        return TypeAt(fuel, k)?.Family ?? FuelFamily.None;
    }

    /// <summary>Class-resolved moisture family of cell k.</summary>
    public static MoistureFamily MoistureFamilyAt(FuelMap fuel, int k)
    {
        int cls = ClassAt(fuel, k);
        if (cls != Catalogue.ClassInfer) return Catalogue.ResolveClass(cls).MoistureFamily;
        return TypeAt(fuel, k)?.MoistureFamily ?? MoistureFamily.None;
    }

    /// <summary>Plain name of the cell's fuel (class name when a class is set).</summary>
    public static string FuelNameAt(FuelMap fuel, int k)
    {
        int cls = ClassAt(fuel, k);
        FuelTypeInfo? t = TypeAt(fuel, k);
        if (cls != Catalogue.ClassInfer && cls > 12) return Catalogue.ResolveClass(cls).ClassName;
        return t?.Name ?? "Unknown fuel";
    }

    /// <summary>H_o,eff (m) of cell k: the fuel map value, else max(canopy height, 0.8 × type default) (spec §4.7).</summary>
    public static double CanopyHeightEffAt(FuelMap fuel, int k)
    {
        if (fuel.CanopyHeightEff is { } h && k < h.Length && float.IsFinite(h[k])) return h[k];
        FuelTypeInfo? t = TypeAt(fuel, k);
        FuelFamily fam = t?.Family ?? FuelFamily.None;
        if (fam is FuelFamily.Grass or FuelFamily.Heath or FuelFamily.None) return 0;
        return Math.Max(fuel.CanopyHeight[k], 0.8 * (t?.CanopyHeight ?? 0));
    }

    /// <summary>True for fuel types that cannot carry fire (rock, water).</summary>
    public static bool IsNonFuel(int type) => type == (int)FuelType.NonFuel || type == (int)FuelType.Water;
}
