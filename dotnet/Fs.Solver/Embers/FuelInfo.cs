// src/embers/fuelInfo.ts: the fuel properties the embers read.
namespace Fs.Solver.Embers;

using Fs.Solver.Fuel;

/// <summary>The fields of <see cref="CellFuelParams"/> that embers use.</summary>
public sealed class EmberCellFuel
{
    public required bool Spotting { get; set; }
    public required BarkClass BarkClass { get; set; }
    public required double TauF { get; set; }
    public required double Receptivity { get; set; }
    public required double HOEff { get; set; }
    public required FuelFamily Family { get; set; }
    public required int Flags { get; set; }
}

public static class FuelInfo
{
    private readonly record struct ClassRow(bool Spotting, BarkClass BarkClass, double TauF, double Receptivity, double HO, FuelFamily Family);

    private static ClassRow[]? s_rows;

    private static ClassRow[] Rows => s_rows ??= BuildRows();

    private static ClassRow[] BuildRows()
    {
        var classes = Catalogue.FuelClasses;
        var rows = new ClassRow[classes.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            var c = classes[i];
            var t = Catalogue.FuelTypes[(int)c.FuelType];
            var o = c.Overrides;
            rows[i] = new ClassRow(
                o.Spotting ?? t.Spotting,
                o.BarkClass ?? t.BarkClass,
                o.FlameResidence ?? t.FlameResidence,
                o.Receptivity ?? t.Receptivity,
                o.CanopyHeight ?? t.CanopyHeight,
                o.Family ?? t.Family);
        }
        return rows;
    }

    // Class row of cell k (fuelClass when present, else the generic class of the fuel type).
    private static ClassRow Row(FuelMap fuel, int k)
    {
        var rows = Rows;
        int id = fuel.FuelClass != null ? fuel.FuelClass[k] : fuel.Type[k];
        if (id < rows.Length) return rows[id];
        int type = fuel.Type[k];
        return type < rows.Length ? rows[type] : rows[0];
    }

    public static EmberCellFuel CatalogueCellFuel(FuelMap fuel, int k, EmberCellFuel @out)
    {
        var r = Row(fuel, k);
        @out.Spotting = r.Spotting;
        @out.BarkClass = r.BarkClass;
        @out.TauF = r.TauF > 0 ? r.TauF : 30;
        @out.Receptivity = r.Receptivity;
        double chm = FsConv.D(fuel.CanopyHeight[k]);
        @out.HOEff = fuel.CanopyHeightEff != null ? FsConv.D(fuel.CanopyHeightEff[k]) : Math.Max(chm > 0 ? chm : 0, 0.8 * r.HO);
        @out.Family = r.Family;
        @out.Flags = fuel.Flags != null ? fuel.Flags[k] : 0;
        return @out;
    }

    /// <summary>Receptivity of cell k, before the family factor at landing.</summary>
    public static double CatalogueReceptivity(FuelMap fuel, int k) => Row(fuel, k).Receptivity;

    public static bool HasStringybark(EmberCellFuel c, bool mixedIsStringy) =>
        (c.Flags & (int)FuelFlag.Stringybark) != 0 || c.BarkClass == BarkClass.Stringy || (mixedIsStringy && c.BarkClass == BarkClass.Mixed);

    public static bool HasRibbonBark(EmberCellFuel c, bool mixedIsRibbon) =>
        (c.Flags & (int)FuelFlag.RibbonBark) != 0 || c.BarkClass == BarkClass.Ribbon || (mixedIsRibbon && c.BarkClass == BarkClass.Mixed);
}
