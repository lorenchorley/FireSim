// src/embers/params.ts: the ember constants and the typed EMBER_PARAMS. A DeepPartial override is an Action on a copy.
namespace Fs.Solver.Embers;

public static class EmberConstants
{
    public const int NClasses = 5;
    public const int ClsFlake = 0;
    public const int ClsRibbon = 1;
    public const int ClsLeaf = 2;
    public const int ClsTwig = 3;
    public const int ClsHeavy = 4;
    public const double AlbiniCd = 1.2;
    public const double AlbiniK = 0.0064;
    /// <summary>EMBER_CLASSES.</summary>
    public static IReadOnlyList<EmberClass> EmberClasses => throw new NotImplementedException();
}

public enum LaunchRule
{
    [Wire("bark")] Bark,
    [Wire("ribbon")] Ribbon,
    [Wire("canopy")] Canopy,
    [Wire("flame")] Flame,
    [Wire("ground")] Ground,
}

public enum VtKind
{
    [Wire("lognormal")] Lognormal,
    [Wire("uniform")] Uniform,
}

public enum TauBKind
{
    [Wire("lognormal")] Lognormal,
    [Wire("ribbonMixture")] RibbonMixture,
    [Wire("fixed")] Fixed,
    [Wire("albini")] Albini,
}

public enum ProposalKind
{
    [Wire("lognormal")] Lognormal,
    [Wire("logUniform")] LogUniform,
}

public sealed class Vt0Params
{
    public required VtKind Kind { get; set; }
    public required double Median { get; set; }
    public required double SigmaLn { get; set; }
    public required double Min { get; set; }
    public required double Max { get; set; }
}

public sealed class LogNormalParams
{
    public required double Median { get; set; }
    public required double SigmaLn { get; set; }
}

public sealed class TauBParams
{
    public required TauBKind Kind { get; set; }
    public required double Median { get; set; }
    public required double SigmaLn { get; set; }
}

public sealed class ProposalParams
{
    public required double Mix { get; set; }
    public required ProposalKind Kind { get; set; }
    public required double P1 { get; set; }
    public required double P2 { get; set; }
}

public sealed class EmberClassParams
{
    public required double Share { get; set; }
    public required Vt0Params Vt0 { get; set; }
    public required LogNormalParams TauF { get; set; }
    public required TauBParams TauB { get; set; }
    public ProposalParams? Proposal { get; set; }
    public required LaunchRule Launch { get; set; }
    public required double N { get; set; }
    public required double VtFloor { get; set; }
    public required double ReflameRate { get; set; }
}

public sealed class EmissionParams
{
    public required double E0 { get; set; }
    public required double DensityScale { get; set; }
    public required double BarkBase { get; set; }
    public required double BarkRef { get; set; }
    public required double HBark { get; set; }
    public required double OnsetI0 { get; set; }
    public required double OnsetI1 { get; set; }
    public required double VlsBoost { get; set; }
    public required double RibbonMinBh { get; set; }
    public required bool MixedIsStringy { get; set; }
    public required bool MixedIsRibbon { get; set; }
    public required double RosFloor { get; set; }
    public required double FlamingWindow { get; set; }
    public required double LeafFhFrac { get; set; }
    public required double RibbonCrownI { get; set; }
    public required double CrownBaseFrac { get; set; }
    public required double HeavyLaunch { get; set; }
}

public sealed class WeightParams
{
    public required double BudgetFraction { get; set; }
    public required double WMin { get; set; }
    public required double RateTau { get; set; }
    public required double LifeTau { get; set; }
    public required double LifePriorCount { get; set; }
    public required double LifeFloorFrac { get; set; }
    public required double LifeFloorAbs { get; set; }
}

public sealed class TransportParams
{
    public required double Cfl { get; set; }
    public required double DtMin { get; set; }
    public required double DtMax { get; set; }
    public required double DzGrowth { get; set; }
    public required double Cw { get; set; }
    public required double Zd { get; set; }
    public required double Chi { get; set; }
    public required double AlphaP { get; set; }
    public required double AlphaPVls { get; set; }
    public required double PlumeDz { get; set; }
    public required double PlumeDepthZd { get; set; }
    public required double PlumeWMin { get; set; }
    public required double LandEps { get; set; }
}

public sealed class TurbulenceParams
{
    public required double SlFrac { get; set; }
    public required double SlSigmaU { get; set; }
    public required double SlSigmaV { get; set; }
    public required double SlSigmaW { get; set; }
    public required double TMin { get; set; }
    public required double TMax { get; set; }
    public required double CblA { get; set; }
    public required double CblH { get; set; }
    public required double CblT { get; set; }
    public required double SigmaFree { get; set; }
    public required double TFree { get; set; }
    public required double StableExp { get; set; }
    public required double Beta { get; set; }
}

public sealed class LoftParams
{
    public required double CapDecay { get; set; }
    public required double RiseFloor { get; set; }
    public required double NDefault { get; set; }
    public required double ZpMin { get; set; }
    public required double ZpMax { get; set; }
    public required double UHeightFrac { get; set; }
    public required double PowerTau { get; set; }
}

public sealed class IgnitionParams
{
    public required double ExclusionCells { get; set; }
    public required double ExclusionTime { get; set; }
    public required double GlowFactor { get; set; }
    public required double BedWindRef { get; set; }
    public required double MassExp { get; set; }
    public required double PileMin { get; set; }
    public required double PileWindow { get; set; }
    public required double PileGain { get; set; }
    public required double PileMaxN { get; set; }
    public required double PMax { get; set; }
    public required (double Lo, double Hi) DelayFlaming { get; set; }
    public required (double Lo, double Hi) DelayGlowing { get; set; }
    public required double HoldoverShare { get; set; }
    public required double HoldoverFhs { get; set; }
    public required double HoldoverMaxAge { get; set; }
    public required double HoldoverTime { get; set; }
    public required double HoldoverM0 { get; set; }
    public required double HoldoverDm { get; set; }
    public required double HoldoverCheck { get; set; }
    public required int MaxHoldovers { get; set; }
    public required double CapableP { get; set; }
    public required double ReflameDuration { get; set; }
    public required double AmbientMoisture { get; set; }
    public required double AmbientFuelTemp { get; set; }
    public required double AmbientBedWind { get; set; }
}

public sealed class MountainParams
{
    public required double SepMin { get; set; }
    public required double EddyDepth { get; set; }
    public required double EddyFraction { get; set; }
    public required double ReliefRadius { get; set; }
    public required double CrestSearch { get; set; }
    public required double TpiRidge { get; set; }
    public required double TpiValley { get; set; }
}

public sealed class EmberStatsParams
{
    public required double OverlayTau { get; set; }
    public required double BinSeconds { get; set; }
    public required int Bins { get; set; }
    public required double EdgeBinM { get; set; }
    public required int EdgeBins { get; set; }
}

public sealed class RibbonTauBParams
{
    public required double[] Means { get; set; }
    public required double SigmaLn { get; set; }
    public required double TailWeight { get; set; }
    public required double TailMin { get; set; }
    public required double TailMax { get; set; }
}

public sealed class EmberParams
{
    public required EmissionParams Emission { get; set; }
    public required WeightParams Weights { get; set; }
    public required TransportParams Transport { get; set; }
    public required TurbulenceParams Turbulence { get; set; }
    public required LoftParams Loft { get; set; }
    public required IgnitionParams Ignition { get; set; }
    public required MountainParams Mountain { get; set; }
    public required EmberStatsParams Stats { get; set; }
    public required EmberClassParams[] Classes { get; set; }
    public required RibbonTauBParams RibbonTauB { get; set; }
    public required double AlbiniK { get; set; }

    /// <summary>EMBER_PARAMS (shared: do not change it).</summary>
    public static EmberParams Default => throw new NotImplementedException();
    /// <summary><c>emberParams(over)</c>: a deep copy of the defaults, then the override.</summary>
    public static EmberParams Resolve(Action<EmberParams>? over = null) => throw new NotImplementedException();
}
