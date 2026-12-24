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
    public static IReadOnlyList<EmberClass> EmberClasses { get; } = Array.AsReadOnly(new[] { EmberClass.Flake, EmberClass.Ribbon, EmberClass.Leaf, EmberClass.Twig, EmberClass.Heavy });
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
    public static EmberParams Default { get; } = Build();

    /// <summary><c>emberParams(over)</c>: a deep copy of the defaults, then the override.</summary>
    public static EmberParams Resolve(Action<EmberParams>? over = null)
    {
        var p = Build();
        over?.Invoke(p);
        return p;
    }

    // Every call gives new objects and arrays: this is the deep copy.
    private static EmberParams Build() => new()
    {
        Emission = new EmissionParams
        {
            E0 = 3e-6,
            DensityScale = 1,
            BarkBase = 3,
            BarkRef = 2,
            HBark = 8,
            OnsetI0 = 500,
            OnsetI1 = 2000,
            VlsBoost = 2.5,
            RibbonMinBh = 3,
            MixedIsStringy = true,
            MixedIsRibbon = true,
            RosFloor = 0.01,
            FlamingWindow = 3,
            LeafFhFrac = 0.66,
            RibbonCrownI = 10000,
            CrownBaseFrac = 0.5,
            HeavyLaunch = 0.5,
        },
        Weights = new WeightParams
        {
            BudgetFraction = 0.8,
            WMin = 1e-3,
            RateTau = 300,
            LifeTau = 900,
            LifePriorCount = 50,
            LifeFloorFrac = 0.1,
            LifeFloorAbs = 60,
        },
        Transport = new TransportParams
        {
            Cfl = 0.4,
            DtMin = 0.5,
            DtMax = 5,
            DzGrowth = 0.2,
            Cw = 1.5,
            Zd = 200,
            Chi = 0.85,
            AlphaP = 0.25,
            AlphaPVls = 0.4,
            PlumeDz = 25,
            PlumeDepthZd = 5,
            PlumeWMin = 0.1,
            LandEps = 0.02,
        },
        Turbulence = new TurbulenceParams
        {
            SlFrac = 0.1,
            SlSigmaU = 2.4,
            SlSigmaV = 1.9,
            SlSigmaW = 1.25,
            TMin = 5,
            TMax = 60,
            CblA = 1.8,
            CblH = 0.6,
            CblT = 0.15,
            SigmaFree = 0.25,
            TFree = 60,
            StableExp = 0.75,
            Beta = 1,
        },
        Loft = new LoftParams
        {
            CapDecay = 0.5,
            RiseFloor = 0.25,
            NDefault = 0.01,
            ZpMin = 30,
            ZpMax = 9000,
            UHeightFrac = 0.5,
            PowerTau = 120,
        },
        Ignition = new IgnitionParams
        {
            ExclusionCells = 2,
            ExclusionTime = 180,
            GlowFactor = 0.3,
            BedWindRef = 2,
            MassExp = 0.25,
            PileMin = 3,
            PileWindow = 60,
            PileGain = 0.2,
            PileMaxN = 10,
            PMax = 0.95,
            DelayFlaming = (5, 30),
            DelayGlowing = (60, 600),
            HoldoverShare = 0.02,
            HoldoverFhs = 3,
            HoldoverMaxAge = 86400,
            HoldoverTime = 3600,
            HoldoverM0 = 10,
            HoldoverDm = 5,
            HoldoverCheck = 60,
            MaxHoldovers = 500,
            CapableP = 0.05,
            ReflameDuration = 15,
            AmbientMoisture = 8,
            AmbientFuelTemp = 35,
            AmbientBedWind = 1,
        },
        Mountain = new MountainParams
        {
            SepMin = 0.5,
            EddyDepth = 0.3,
            EddyFraction = 0.3,
            ReliefRadius = 600,
            CrestSearch = 600,
            TpiRidge = 15,
            TpiValley = -15,
        },
        Stats = new EmberStatsParams
        {
            OverlayTau = 600,
            BinSeconds = 60,
            Bins = 10,
            EdgeBinM = 1000,
            EdgeBins = 30,
        },
        Classes =
        [
            // E1 stringybark flake
            new EmberClassParams
            {
                Share = 0.35,
                Vt0 = new Vt0Params { Kind = VtKind.Lognormal, Median = 4.5, SigmaLn = 0.15, Min = 3, Max = 6 },
                TauF = new LogNormalParams { Median = 30, SigmaLn = 0.5 },
                TauB = new TauBParams { Kind = TauBKind.Lognormal, Median = 150, SigmaLn = 0.7 },
                Proposal = new ProposalParams { Mix = 0.5, Kind = ProposalKind.Lognormal, P1 = 400, P2 = 0.7 },
                Launch = LaunchRule.Bark,
                N = 0.5,
                VtFloor = 0.3,
                ReflameRate = 0.005,
            },
            // E2 ribbon strip
            new EmberClassParams
            {
                Share = 0.3,
                Vt0 = new Vt0Params { Kind = VtKind.Uniform, Median = 5.5, SigmaLn = 0, Min = 5.2, Max = 5.8 },
                TauF = new LogNormalParams { Median = 60, SigmaLn = 0 },
                TauB = new TauBParams { Kind = TauBKind.RibbonMixture, Median = 0, SigmaLn = 0 },
                Proposal = new ProposalParams { Mix = 0.5, Kind = ProposalKind.LogUniform, P1 = 100, P2 = 1500 },
                Launch = LaunchRule.Ribbon,
                N = 0.25,
                VtFloor = 0.3,
                ReflameRate = 0,
            },
            // E3 leaf
            new EmberClassParams
            {
                Share = 0.15,
                Vt0 = new Vt0Params { Kind = VtKind.Uniform, Median = 2, SigmaLn = 0, Min = 1.5, Max = 2.5 },
                TauF = new LogNormalParams { Median = 10, SigmaLn = 0 },
                TauB = new TauBParams { Kind = TauBKind.Fixed, Median = 25, SigmaLn = 0 },
                Proposal = null,
                Launch = LaunchRule.Canopy,
                N = 0.5,
                VtFloor = 0.3,
                ReflameRate = 0,
            },
            // E4 twig
            new EmberClassParams
            {
                Share = 0.15,
                Vt0 = new Vt0Params { Kind = VtKind.Uniform, Median = 5.5, SigmaLn = 0, Min = 4, Max = 7 },
                TauF = new LogNormalParams { Median = 20, SigmaLn = 0 },
                TauB = new TauBParams { Kind = TauBKind.Albini, Median = 0, SigmaLn = 0 },
                Proposal = null,
                Launch = LaunchRule.Flame,
                N = 1,
                VtFloor = 0,
                ReflameRate = 0,
            },
            // E5 heavy
            new EmberClassParams
            {
                Share = 0.05,
                Vt0 = new Vt0Params { Kind = VtKind.Uniform, Median = 10, SigmaLn = 0, Min = 8, Max = 12 },
                TauF = new LogNormalParams { Median = 60, SigmaLn = 0 },
                TauB = new TauBParams { Kind = TauBKind.Fixed, Median = 600, SigmaLn = 0 },
                Proposal = null,
                Launch = LaunchRule.Ground,
                N = 0.25,
                VtFloor = 0.3,
                ReflameRate = 0,
            },
        ],
        RibbonTauB = new RibbonTauBParams { Means = [251, 122, 429], SigmaLn = 0.35, TailWeight = 0.05, TailMin = 429, TailMax = 1500 },
        AlbiniK = (4 * EmberConstants.AlbiniCd) / (Math.PI * EmberConstants.AlbiniK * 9.81),
    };
}
