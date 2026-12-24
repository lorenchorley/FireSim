// src/atmosphere/surface.ts: surface heat budget and slope flows.
namespace Fs.Solver.Atmosphere;

public static class Surface
{
    /// <summary>Net radiation (W/m2), Holtslag and van Ulden form.</summary>
    public static double NetRadiation(double qsw, double albedo, double tK, double cloud)
    {
        double t2 = tK * tK;
        double t4 = t2 * t2;
        return ((1 - albedo) * qsw + AtmosParams.QStarC1 * t4 * t2 - Physics.SigmaSb * t4 + AtmosParams.QStarC2 * cloud) / (1 + AtmosParams.QStarC3);
    }

    /// <summary>Sensible heat flux (W/m2 of slope surface) of one cell.</summary>
    public static double SensibleHeatFlux(double qsw, double albedo, double tK, double cloud, double kbdi)
    {
        double B = AtmosParams.BowenBase + AtmosParams.BowenDrought * Units.Smoothstep(AtmosParams.BowenKbdi0, AtmosParams.BowenKbdi1, kbdi);
        return (B / (1 + B)) * NetRadiation(qsw, albedo, tK, cloud) * (1 - AtmosParams.GroundHeatFrac);
    }

    /// <summary>Upslope hydraulic flow speed (m/s).</summary>
    public static double AnabaticSpeed(double qh, double dzUp, double rho, double tK)
    {
        if (!(qh > 0) || !(dzUp > 0)) return 0;
        return FsMath.Cbrt((qh * Physics.G * dzUp) / (AtmosParams.SlopeUpCdE * rho * Physics.CP * tK));
    }

    /// <summary>Downslope speed (m/s), for a negative heat flux.</summary>
    public static double KatabaticSpeed(double qh, double dzDown, double L, double sinA, double rho, double tK)
    {
        if (!(qh < 0) || !(L > 0) || !(dzDown > 0) || !(sinA > 0)) return 0;
        const double cde = AtmosParams.SlopeDownCdE;
        double Le = (AtmosParams.SlopeLeCoef * dzDown) / cde;
        return FsMath.Cbrt((-qh * Physics.G * L * sinA) / (rho * Physics.CP * tK * cde)) * FsMath.Cbrt(1 - FsMath.Exp(-L / Le));
    }

    /// <summary>Fraction of an e-folding flux deposited between z0 and z1 (AGL).</summary>
    public static double ExpLayerFraction(double z0, double z1, double alpha) => FsMath.Exp(-z0 / alpha) - FsMath.Exp(-z1 / alpha);

    /// <summary>Canopy-heat profile (1 below H, decaying above): the fraction deposited in [z0, z1].</summary>
    public static double CrownLayerFraction(double z0, double z1, double H, double decay = AtmosParams.CrownDecay)
    {
        double F(double z) => z <= H ? 1 : FsMath.Exp(-(z - H) / decay);
        return F(z0) - F(z1);
    }
}
