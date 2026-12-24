// src/fire/spread/attribution.ts: which driver a cell's spread is attributed to.
namespace Fs.Solver.Fire.Spread;

public sealed class AttributionInput
{
    public bool Seeded;
    public double VlsTerm;
    public double Ros;
    public double Junction;
    public double Gain;
    public double Direction;
    public double FireWindShare;
    public double Wind;
    public double Slope;
    public double Moisture;
    public double Fuel;
}

public static class Attribution
{
    public static AttributionInput CreateAttributionInput() => new()
    {
        Seeded = false, VlsTerm = 0, Ros = 0, Junction = 1, Gain = 1, Direction = 1, FireWindShare = 0, Wind = 1, Slope = 1, Moisture = 1, Fuel = 1,
    };

    /// <summary>Driver of a cell's arrival, first match wins. A null <paramref name="AT"/> is <c>SPREAD_PARAMS.attribution</c>.</summary>
    public static SpreadDriver AttributeDriver(AttributionInput a, AttributionParams? AT = null)
    {
        AT ??= SpreadParams.Default.Attribution;
        if (a.Seeded) return SpreadDriver.Spotting;
        if (a.Ros > 0 && a.VlsTerm >= AT.VlsShare * a.Ros) return SpreadDriver.LateralVorticity;
        if (a.Junction >= AT.Junction) return SpreadDriver.Junction;
        if (a.Gain >= AT.Eruptive) return SpreadDriver.Eruptive;
        if (a.Direction <= AT.BackingDirection) return SpreadDriver.Backing;
        if (a.FireWindShare >= AT.FireWindShare) return SpreadDriver.FireInducedWind;
        double lw = a.Wind > 1 ? FsMath.Log(a.Wind) : 0;
        double ls = a.Slope > 1 ? FsMath.Log(a.Slope) : 0;
        double lm = a.Moisture >= AT.DryFuelMin ? FsMath.Log(a.Moisture) : 0;
        double lf = a.Fuel > 0 && double.IsFinite(a.Fuel) ? Math.Abs(FsMath.Log(a.Fuel)) : 0;
        double max = lw;
        SpreadDriver drv = SpreadDriver.Wind;
        if (ls > max)
        {
            max = ls;
            drv = SpreadDriver.Slope;
        }
        if (lm > max)
        {
            max = lm;
            drv = SpreadDriver.DryFuel;
        }
        if (lf > max)
        {
            max = lf;
            drv = SpreadDriver.Fuel;
        }
        if (max < FsMath.Log(AT.NoneFactor)) return SpreadDriver.None;
        if (lw >= AT.PairShare * max && ls >= AT.PairShare * max) return SpreadDriver.WindAndSlope;
        return drv;
    }
}
