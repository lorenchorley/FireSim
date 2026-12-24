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
    public static AttributionInput CreateAttributionInput() => throw new NotImplementedException();
    /// <summary>A null <paramref name="AT"/> is <c>SPREAD_PARAMS.attribution</c>.</summary>
    public static SpreadDriver AttributeDriver(AttributionInput a, AttributionParams? AT = null) => throw new NotImplementedException();
}
