// src/embers/fuelInfo.ts: the fuel properties the embers read.
namespace Fs.Solver.Embers;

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
    public static EmberCellFuel CatalogueCellFuel(FuelMap fuel, int k, EmberCellFuel @out) => throw new NotImplementedException();
    public static double CatalogueReceptivity(FuelMap fuel, int k) => throw new NotImplementedException();
    public static bool HasStringybark(EmberCellFuel c, bool mixedIsStringy) => throw new NotImplementedException();
    public static bool HasRibbonBark(EmberCellFuel c, bool mixedIsRibbon) => throw new NotImplementedException();
}
