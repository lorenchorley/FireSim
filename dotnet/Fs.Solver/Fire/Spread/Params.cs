// src/fire/spread/params.ts: SPREAD_PARAMS. A SpreadParamsOverride is an Action on a copy.
namespace Fs.Solver.Fire.Spread;

public sealed class LevelSetSpreadParams
{
    public double Nu { get; set; } = 0.2;
    public double CflSafety { get; set; } = 0.9;
    public double CflGuard { get; set; } = 1.0001;
    public double RosMaxMs { get; set; } = 6;
    public int BandCells { get; set; } = 8;
    public int FarCells { get; set; } = 9;
    public double PrepareCells { get; set; } = 4;
    public double LazyPrepareCells { get; set; } = 4;
    public int ReinitEvery { get; set; } = 10;
    public bool BurntExtension { get; set; } = true;
    public double BurntExtensionMaxExtraCells { get; set; } = 2;
    public int SweepIterations { get; set; } = 2;
    public double IgnitionRadiusCells { get; set; } = 0.75;

    /// <summary>
    /// A drawn area starts with the size drawn, plus its own radius if it has one; an area that holds no cell centre is made larger only until it lights the
    /// nearest cell. Off, as in the TypeScript: every area is made larger by <see cref="IgnitionRadiusCells"/> on all sides. Points and lines always are.
    /// </summary>
    public bool AreaAsDrawn { get; set; }
    public double NormalEps { get; set; } = 0.000001;

    /// <summary>
    /// The front moves with slopes of second order in the cell size, and burnt cells follow the same equation as the others: <see cref="BurntExtension"/> has
    /// no effect then. Off, as in the TypeScript: a burnt cell keeps falling at the speed that it had when it burnt, which pushes the flanks outwards,
    /// most when the wind blows across the grid, and more with smaller cells. The vector form of the kernel is not used when this is on.
    /// </summary>
    public bool SecondOrder { get; set; }
}

public sealed class HybridParams
{
    public double BlendLoDeg { get; set; } = 30;
    public double BlendHiDeg { get; set; } = 60;
    public double VecEps { get; set; } = 0.000001;
    public double CalmEps { get; set; } = 0.000001;
}

public sealed class AttachmentParams
{
    public double ThetaCentreDeg { get; set; } = 22;
    public double ThetaWidthDeg { get; set; } = 6;
    public double TrenchFloor { get; set; } = 0.4;
    public double AlignFullDeg { get; set; } = 60;
    public double AlignHalfDeg { get; set; } = 120;
    public double AlignWindKmh { get; set; } = 10;
    public double AlignLowWeight { get; set; } = 0.5;
    public double TauE { get; set; } = 180;
    public double SResWindMs { get; set; } = 3;
    public double GMax { get; set; } = 2.5;
    public double GMaxMin { get; set; } = 1.5;
    public double GMaxMax { get; set; } = 4;
    public double EruptiveAE { get; set; } = 0.3;
}

public sealed class GullyParams
{
    public double MinTrench { get; set; } = 0.5;
    public double MinAlongSlopeDeg { get; set; } = 15;
    public double SpanDeg { get; set; } = 15;
    public double MaxAngleDeg { get; set; } = 90;
}

public sealed class BuildParams
{
    public double AlphaPerMin { get; set; } = 0.115;
    public double MinBuild { get; set; } = 0.1;
    public double EruptiveAlphaFactor { get; set; } = 2;
    public double LineRefLengthM { get; set; } = 500;
    public double LineMaxB0 { get; set; } = 0.9;

    // The start of a fire after studies/simulation-validity/fire-start/SPEC-FOR-CSHARP.md (decision D44): the source of each value is in its section 3.
    // LineMaxB0 is also the greatest start share of that rule.

    /// <summary>
    /// How far a new fire is from its full speed: false = by its age, as the TypeScript; true = by a growth number that starts from the
    /// width of what was lit and grows with a rate of the fuel. Off until the conditions of CONTRACT.md, section 8, are all met.
    /// </summary>
    public bool ByWidthAndFuel { get; set; }

    /// <summary>
    /// A young fire is rounder than a developed one, as in the TypeScript. False is for studies: the shape is then the same from the start.
    /// </summary>
    public bool RoundWhenYoung { get; set; } = true;
    public double GrassRate { get; set; } = 0.215;
    public double HeathRate { get; set; } = 0.115;
    public double PineRate { get; set; } = 0.115;
    public double ForestDryLight { get; set; } = 0.052;
    public double ForestDryHeavy { get; set; } = 0.106;
    public double ForestDamp { get; set; } = 0.037;
    public double ForestWindy { get; set; } = 0.18;
    public double ForestDampPct { get; set; } = 7.5;
    public double ForestHeavyTha { get; set; } = 12.5;
    public double ForestLowWindMs { get; set; } = 1.2;
    public double ForestHighWindMs { get; set; } = 2.6;
    public double WidthAgeMin { get; set; } = 23;
    public double WidthAgeM { get; set; } = 50;
    public double GrassC0 { get; set; } = 0.859;
    public double GrassC1 { get; set; } = 2.036;
    public double U10PerU2 { get; set; } = 1.25;
    public double U2MaxMs { get; set; } = 7.1;
    public double HeathA { get; set; } = 9;
    public double HeathB { get; set; } = 0.00316;
}

public sealed class VlsParams
{
    public double SlopeLoDeg { get; set; } = 18;
    public double SlopeHiDeg { get; set; } = 28;
    public double AspectLoDeg { get; set; } = 45;
    public double AspectHiDeg { get; set; } = 25;
    public double WindLoMs { get; set; } = 3.5;
    public double WindHiMs { get; set; } = 6.5;
    public double RidgeMaxDistM { get; set; } = 300;
    public double RidgeUpperFraction { get; set; } = 1.0 / 3.0;
    public double FuelDryPct { get; set; } = 8;
    public double FuelWetPct { get; set; } = 12;
    public double ZoneMin { get; set; } = 0.5;
    public double ActivationKwm { get; set; } = 4000;
    public double UpwindM { get; set; } = 300;
    public int UpwindLateralCells { get; set; } = 1;
    public double HoldS { get; set; } = 600;
    public double RecentS { get; set; } = 1800;
    public bool ActivateOnContact { get; set; } = true;
    public double RateBaseKmh { get; set; } = 0.4;
    public double RateSpanKmh { get; set; } = 2.4;
    public double PulseAmplitude { get; set; } = 0.8;
    public double PeriodMinS { get; set; } = 600;
    public double PeriodMaxS { get; set; } = 900;
}

public sealed class SepParams
{
    public double SlopeLoDeg { get; set; } = 15;
    public double SlopeHiDeg { get; set; } = 25;
    public double LeeLoDeg { get; set; } = 60;
    public double LeeHiDeg { get; set; } = 30;
    public double WindLoMs { get; set; } = 4.2;
    public double WindHiMs { get; set; } = 6.9;
    public double ReliefFactor { get; set; } = 5;
    public double MaxDistM { get; set; } = 1000;
    public double EddyFraction { get; set; } = 0.3;
}

public sealed class JunctionParams
{
    public int CandidateCells { get; set; } = 2;
    public int SearchCells { get; set; } = 3;
    public double MinNormalDiffDeg { get; set; } = 120;
    public double BoostFraction { get; set; } = 0.5;
    public double GeomCap { get; set; } = 6;
    public double TauS { get; set; } = 300;

    /// <summary>
    /// A junction needs two fronts that close on each other. Off, as in the TypeScript: the two sides of the tip of a narrow fire count too,
    /// although they move apart, and the tip of a single fire is made faster.
    /// </summary>
    public bool OnlyClosing { get; set; }
}

public sealed class DebrisParams
{
    public double MinSlopeDeg { get; set; } = 25;
    public double MinBarkHazard { get; set; } = 3;
    public double LambdaPerMin { get; set; } = 0.02;
    public double SCentreDeg { get; set; } = 30;
    public double SWidthDeg { get; set; } = 4;
    public double NonHeavyFactor { get; set; } = 0.5;
    public double StepM { get; set; } = 10;
    public double StopBase { get; set; } = 0.05;
    public double StopFhsGain { get; set; } = 0.3;
    public double StopSlopeDeg { get; set; } = 15;
    public double DelayMinS { get; set; } = 30;
    public double DelayMaxS { get; set; } = 300;
    public double KeepS { get; set; } = 600;
    public int MaxPathCells { get; set; } = 400;
}

public sealed class BreachParams
{
    public double C0 { get; set; } = 1.36;
    public double CI { get; set; } = 0.00036;
    public double BTrees { get; set; } = 0.38;
    public double BOpen { get; set; } = 0.99;
    public double TreeCover { get; set; } = 0.3;
    public double TreeRadiusM { get; set; } = 20;
    public double HoldS { get; set; } = 1800;
}

public sealed class HeatParams
{
    public double CutoffTau { get; set; } = 7;
    public double BurningTau { get; set; } = 3;
    public double MinTauS { get; set; } = 1;

    /// <summary>
    /// A cell gives its heat over the time in which the front crosses it. Off, as in the TypeScript: all of it from the moment at which the front reaches its
    /// centre, so the heat of a slow fire on large cells comes in pulses. The heat of a cell over all time is the same.
    /// </summary>
    public bool FollowsFront { get; set; }
}

public sealed class NcParams
{
    public double Cap { get; set; } = 100;
    public double MinRelWindMs { get; set; } = 0.5;
}

public sealed class AttributionParams
{
    public double VlsShare { get; set; } = 0.3;
    public double Junction { get; set; } = 1.3;
    public double Eruptive { get; set; } = 1.3;
    public double BackingDirection { get; set; } = 0.3;
    public double FireWindShare { get; set; } = 0.3;
    public double NoneFactor { get; set; } = 1.2;
    public double PairShare { get; set; } = 0.4;
    public double DryFuelMin { get; set; } = 1.5;
}

public sealed class ValidationParams
{
    public double HeadSlopeMaxDeg { get; set; } = 20;
    public double HeadSlopeMinDeg { get; set; } = -30;
    public double MultiplierMax { get; set; } = 1.3;
}

public sealed class SpreadParams
{
    public LevelSetSpreadParams LevelSet { get; set; } = new();
    public double RwReuseRelTol { get; set; } = 0.02;
    public HybridParams Hybrid { get; set; } = new();
    public double ForestCapMh { get; set; } = 15000;
    public AttachmentParams Attachment { get; set; } = new();
    public GullyParams Gully { get; set; } = new();
    public BuildParams Build { get; set; } = new();
    public VlsParams Vls { get; set; } = new();
    public SepParams Sep { get; set; } = new();
    public JunctionParams Junction { get; set; } = new();
    public DebrisParams Debris { get; set; } = new();
    public BreachParams Breach { get; set; } = new();
    public HeatParams Heat { get; set; } = new();
    public NcParams Nc { get; set; } = new();
    public AttributionParams Attribution { get; set; } = new();
    public ValidationParams Validation { get; set; } = new();
    public bool CliffNonFlammable { get; set; } = true;

    // Corrections of the TypeScript, each off by default: off = the same bits as the TypeScript.

    /// <summary>
    /// A cell that cannot spread now has no share of fire-made wind. Off: the share is that of the cell computed before it, whichever that was.
    /// </summary>
    public bool NoFireWindWhereNoSpread { get; set; }

    /// <summary>
    /// A checkpoint also holds the cells whose distance to the front was set by an ignition but which lie outside the band. Off: going back
    /// in time gives them the greatest distance.
    /// </summary>
    public bool KeepFarDistances { get; set; }

    /// <summary>
    /// The rates of spread hold along the ground, and the front moves on the map: each speed is made shorter by the slope in its direction.
    /// Off: a rate along the ground is used as a rate on the map.
    /// </summary>
    public bool RatesAlongGround { get; set; }

    /// <summary>SPREAD_PARAMS (shared: do not change it).</summary>
    public static readonly SpreadParams Default = new();

    /// <summary><c>resolveSpreadParams(o)</c>: <see cref="Default"/> itself without an override.</summary>
    public static SpreadParams ResolveSpreadParams(Action<SpreadParams>? o = null)
    {
        if (o is null) return Default;
        var p = new SpreadParams();
        o(p);
        AttachmentParams a = p.Attachment;
        if (!(a.GMax >= a.GMaxMin && a.GMax <= a.GMaxMax))
        {
            a.GMax = Math.Min(a.GMaxMax, Math.Max(a.GMaxMin, double.IsFinite(a.GMax) ? a.GMax : Default.Attachment.GMax));
        }
        return p;
    }
}
