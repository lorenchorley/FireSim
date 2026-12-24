// src/atmosphere/params.ts: the tier settings (ATMOS_TIERS) and the constants of the air (ATMOS_PARAMS).
namespace Fs.Solver.Atmosphere;

public sealed class AtmosTierSettings
{
    public required int NTier { get; init; }
    public required int Levels { get; init; }
    public required double Dz1 { get; init; }
    public required int VCycles { get; init; }
}

public static class AtmosTiers
{
    /// <summary>ATMOS_TIERS[tier].</summary>
    public static AtmosTierSettings Of(QualityTier tier) => tier == QualityTier.High ? High : tier == QualityTier.Fast ? Fast : Standard;

    public static readonly AtmosTierSettings Fast = new() { NTier = 45, Levels = 20, Dz1 = 30, VCycles = 1 };
    public static readonly AtmosTierSettings Standard = new() { NTier = 45, Levels = 20, Dz1 = 30, VCycles = 1 };
    public static readonly AtmosTierSettings High = new() { NTier = 60, Levels = 24, Dz1 = 25, VCycles = 2 };
}

/// <summary>ATMOS_PARAMS.</summary>
public static class AtmosParams
{
    public const double MinCellSize = 100;
    public const double MaxCellSize = 270;
    public const double AtmosTop = 3000;
    public const double ReliefMargin = 2000;
    public const double MaxSmoothedSlopeDeg = 35;
    public const int MaxSmoothingPasses = 400;
    public const int DaviesMinCells = 3;
    public const double DaviesFraction = 0.1;
    public const double CanopyCoverRef = 0.3;
    public const double Z0Frac = 0.1;
    public const double DispFrac = 0.67;
    public const double Z0Min = 0.01;
    public const double ZEffZ0Mult = 10;
    public const double CdMax = 0.03;
    public const double LnInterpTopAGL = 500;
    public const double DropLevelsBelowAGL = 50;
    public const double SynthExponent = 0.14;
    public const double SynthTopAGL = 1000;
    public const double SynthLapseKPerKm = 3.3;
    public const double DefaultMixedLayer = 1500;
    public const double DaySunDeg = 5;
    public const double KappaMinSpeed = 0.5;
    public const double OpenZ0 = 0.03;
    public const double N2Floor = 1e-6;
    public const double AlphaH = 1;
    public const double AlphaVMaxRatio = 10;
    public const double FirstGuessLow = 300;
    public const double FirstGuessHigh = 800;
    public const double WindEditFadeTop = 300;
    public const double SubStampDirDeg = 20;
    public const double SubStampS = 600;
    public const double McTol = 1e-6;
    public const int McMaxIter = 40;
    public const double MgSlowRate = 0.3;
    public const double Courant = 3;
    public const double DtMin = 3;
    public const double DtMax = 12;
    public const double ThetaCap = 60;
    public const double NudgeTauS = 2700;
    public const double NudgeDayBase = 0.3;
    public const double NudgeDayRamp0 = 50;
    public const double NudgeDayRamp1 = 150;
    public const double NudgeNightDepth = 300;
    public const double SpongeDepth = 800;
    public const double SpongeGammaW = 0.2;
    public const double SpongeRelax = 0.01;
    public const int DaviesSteps = 5;
    public const double SmagCs = 0.25;
    public const double SmagLimit = 0.1;
    public const double ThetaDiffSlopeLimit = 2;
    public const double SpinUpS = 900;
    public const double ProjTol = 1e-3;
    public const int ProjExtraCycles = 2;
    public const double ProjRateEstimate = 0.3;
    public const int ProjSmoothMax = 10;
    public const int ProjSmoothSweeps = 2;
    public const double ProjSmoothRate = 0.35;
    public const double MeanThetaTauS = 1800;
    public const bool BuoyancyBandAnomaly = true;
    public const double MeanThetaBandM = 50;
    public const double VorticityConfinement = 0;
    public const double AlbedoDefault = 0.15;
    public const double MinCosSlope = 0.2;
    public const double QStarC1 = 5.31e-13;
    public const double QStarC2 = 60;
    public const double QStarC3 = 0.12;
    public const double GroundHeatFrac = 0.15;
    public const double BowenBase = 1;
    public const double BowenDrought = 3;
    public const double BowenKbdi0 = 50;
    public const double BowenKbdi1 = 150;
    public const double SlopeUpCdE = 0.4;
    public const double SlopeDownCdE = 0.0101;
    public const double SlopeLeCoef = 0.05;
    public const double SlopeFlowCap = 3;
    public const double AnabaticOffset = 1.5;
    public const double SlopeFade0 = 3;
    public const double SlopeFade1 = 8;
    public const double ChiC = 0.85;
    public const double FireAlphaMin = 50;
    public const double CrownDecay = 50;
    public const double CrownHeightDefault = 20;
    public const double FireHeatTopAGL = 3000;
    public const double SmokeTauS = 10800;
    public const double SmokePerJ = 1e-7;
    public const double ZRefMin = 50;
    public const double ZRefCanopyAdd = 20;
    public const double FireMaskMin = 500;
    public const double PlumeTopDefault = 1000;
    public const double LeeEddyFraction = 0.3;
    public const double NightDecouple = 0.7;
    public const double PyroK = 6e-4;
    public const double PyroMax = 5;
    public const double PyroIntervalS = 60;
    public const double PyroSourceTauS = 300;
    public const double PyroHeadMinWind = 0.1;
    public const bool PyroHeadAlongOnly = true;
    public const bool ResolvedHeadCorrection = true;
    public const double InversionPresentK = 3;
    public const double ValleyColumnMaxHav = 50;
    public const double PlumeAlpha = 0.1;
    public const double PlumeBeta = 0.5;
    public const double PlumeDz = 20;
    public const double PlumeB0Min = 30;
    public const double PlumeW0Min = 1;
    public const double PlumeWStop = 0.1;
    public const double PlumeCap = 16000;
    public const double RhoRef = 1.1;
    public const double BreakMinDepth = 50;
    public const double MixedLayerParcelK = 0.5;
    public const double ProfileGradMax = 0.01;
    public const double TopHumidityFactor = 0.1;
    public const bool PftEnabled = false;
    public const double PftCoef = 0.3;
    public const double SynthRhAbove = 30;
    public const double NightZi = 200;
    public const double Prandtl = 1.0 / 3.0;
    /// <summary><c>defaultNightTemplate</c> (a new object at each call).</summary>
    public static NightTemplate DefaultNightTemplate => new() { DThetaMax = 5, HInv = 150 };
    /// <summary><c>albedo[fuelType]</c>.</summary>
    public static readonly double[] Albedo = [0.2, 0.06, 0.25, 0.25, 0.1, 0.1, 0.1, 0.1, 0.25, 0.25, 0.1, 0.1, 0.2];
}
