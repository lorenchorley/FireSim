using Fs.Reference.Fire;
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;

namespace Fs.Reference.Coupled;

using Kernel = Fs.Solver.Fire.Models.Kernel;

/// <summary>What the fire needs to know of the fuel at a place.</summary>
/// <param name="Moisture">dead fine fuel moisture (%)</param>
/// <param name="Availability">share of the fine fuel that can burn (0 to 1)</param>
public sealed record Fuel(CellFuelParams Params, double Moisture, double Availability, double DroughtFactor);

/// <summary>
/// The published spread formulas as the application uses them (DESIGN.md section 1), taken from Fs.Solver: head rate, combination of wind and slope, length to breadth.
/// Left out: the application's extra rules for gullies, attached flames, lee slopes, junctions, build-up after ignition and breaks. A comparison must switch them off there.
/// </summary>
public static class FireModel
{
    [ThreadStatic] static HeadKernelOut? s_head;
    [ThreadStatic] static HybridOut? s_hybrid;
    [ThreadStatic] static EllipseSpeedsOut? s_ellipse;
    [ThreadStatic] static IntensityOut? s_intensity;

    /// <summary>
    /// The front's speed for a 10 m wind (m/s) and a ground slope. The application takes the rates as distances on the map; with <paramref name="onGround"/> they are
    /// distances along the ground, and the map speed is their projection.
    /// </summary>
    public static Speed SpeedOf(Fuel fuel, double u, double v, double gx, double gy, bool onGround)
    {
        double wind = Math.Sqrt(u * u + v * v), kmh = 3.6 * wind, wx = wind > 0 ? u / wind : 0, wy = wind > 0 ? v / wind : 0;
        var head = s_head ??= Kernel.CreateHeadKernelOut();
        Kernel.HeadRosKernel(fuel.Params, kmh, fuel.Moisture, fuel.Availability, head, fuel.DroughtFactor);
        if (!(head.Rw > 0)) return Speed.None;
        var h = SpreadMath.HybridHead(head.R0, head.Rw, gx, gy, wx, wy, s_hybrid ??= SpreadMath.CreateHybridOut());
        double along = Math.Max(0, kmh * (wx * h.Ex + wy * h.Ey)), lb = Shape.LengthToBreadth(fuel.Params.Family, along);
        double side = Math.Atan(gx * h.Ey - gy * h.Ex) * 180 / Math.PI;
        double cap = fuel.Params.Family is FuelFamily.Vesta2 or FuelFamily.Pine ? SpreadParams.Default.ForestCapMh : double.PositiveInfinity;
        var e = SpreadMath.EllipseSpeeds(h.RHyb, 1, 1, head.Rw, head.R0, h.ThetaE, side, lb, cap, s_ellipse ??= SpreadMath.CreateEllipseSpeedsOut());
        return Speed.Ellipse(e.RH / 3600, e.RF / 3600, e.RB / 3600, h.Ex, h.Ey, onGround ? gx : 0, onGround ? gy : 0);
    }

    /// <summary>Heat that one square metre gives off in all (J/m²) when the front passes at a speed (m/s).</summary>
    public static double HeatOf(Fuel fuel, double speed)
    {
        var i = s_intensity ??= Kernel.CreateIntensityOut();
        Kernel.IntensityKernel(fuel.Params, speed * 3600, fuel.Availability, i, fuel.DroughtFactor);
        // t/ha = 0.1 kg/m²
        return i.W * 0.1 * Fs.Solver.Core.Physics.HeatYieldKjPerKg * 1000;
    }

    /// <summary>Time constant of that heat (s): it falls as exp(-t/tau) after the front, as in the application.</summary>
    public static double HeatTime(Fuel fuel) => Math.Max(1, fuel.Params.TauF);
}
