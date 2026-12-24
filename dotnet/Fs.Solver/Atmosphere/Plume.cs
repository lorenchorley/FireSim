// src/atmosphere/plume.ts: C-Haines, plume rise and the pyroconvection threshold.
namespace Fs.Solver.Atmosphere;

public sealed class PlumeResult
{
    public required double TopASL { get; set; }
    public required double Rise { get; set; }
    public required double LclASL { get; set; }
    public required double ThetaLcl { get; set; }
    public required double MaxW { get; set; }
    public required double F0 { get; set; }
    public required double B0 { get; set; }
    public required double W0 { get; set; }
}

public static class Plume
{
    public static (double Ch, double Ca, double Cb) CHaines(double t850, double t700, double td850) => throw new NotImplementedException();
    public static double BuoyancyFlux(double convectiveW, double rho, double tK) => throw new NotImplementedException();
    public static (double Rise, double Windy, double Calm, double F) BriggsRise(double convectiveW, double U, double n2, double rho, double tK) => throw new NotImplementedException();
    public static double ByramNc(double intensityWm, double uAlong, double ros, double rho, double tK) => throw new NotImplementedException();
    public static PlumeResult PlumeColumn(BackgroundProfile p, double powerW, double burningArea, double zSource, double rhoSrc, double tSrcK) => throw new NotImplementedException();
    public static (double Pft, double ZfcAGL)? PyroFirepowerThreshold(BackgroundProfile p, PlumeResult pl, double zSource) => throw new NotImplementedException();
}
