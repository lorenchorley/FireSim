// src/fire/models/params.ts: FIRE_MODEL_PARAMS and the runtime switches of the fire models.
namespace Fs.Solver.Fire.Models;

public enum Mk2Mixing
{
    [Wire("coded")] Coded,
    [Wire("normalised")] Normalised,
}

public enum EatenOutLowWind
{
    [Wire("spark")] Spark,
    [Wire("fbitg")] Fbitg,
}

public enum FbiTablesVariant
{
    [Wire("fbitg")] Fbitg,
    [Wire("pyroxl2024")] Pyroxl2024,
}

public sealed class FireModelOptions
{
    public required Mk2Mixing Mk2Mixing { get; set; }
    public required HeathModel HeathModel { get; set; }
    public required EatenOutLowWind EatenOutLowWind { get; set; }
    public required FbiTablesVariant FbiTables { get; set; }
    public FireModelOptions Copy() => (FireModelOptions)MemberwiseClone();

    /// <summary>DEFAULT_FIRE_MODEL_OPTIONS (a new object at each call).</summary>
    public static FireModelOptions Default() => new()
    {
        Mk2Mixing = Mk2Mixing.Coded, HeathModel = HeathModel.Refit2024, EatenOutLowWind = EatenOutLowWind.Spark, FbiTables = FbiTablesVariant.Fbitg,
    };

    // The options of the allocation-free kernel: one object for the whole process, as in the TypeScript.
    static readonly FireModelOptions s_kernelOptions = Default();

    /// <summary>Sets the switches used by the kernel.</summary>
    public static void SetFireModelOptions(FireModelOptionsPatch opts)
    {
        if (opts.Mk2Mixing is { } m) s_kernelOptions.Mk2Mixing = m;
        if (opts.HeathModel is { } h) s_kernelOptions.HeathModel = h;
        if (opts.EatenOutLowWind is { } e) s_kernelOptions.EatenOutLowWind = e;
        if (opts.FbiTables is { } f) s_kernelOptions.FbiTables = f;
    }

    /// <summary>The current switches (the live object: change it with <see cref="SetFireModelOptions"/>).</summary>
    public static FireModelOptions GetFireModelOptions() => s_kernelOptions;

    /// <summary>Restores the default switches.</summary>
    public static void ResetFireModelOptions()
    {
        FireModelOptions d = Default();
        s_kernelOptions.Mk2Mixing = d.Mk2Mixing;
        s_kernelOptions.HeathModel = d.HeathModel;
        s_kernelOptions.EatenOutLowWind = d.EatenOutLowWind;
        s_kernelOptions.FbiTables = d.FbiTables;
    }
}

/// <summary><c>Partial&lt;FireModelOptions&gt;</c>.</summary>
public sealed class FireModelOptionsPatch
{
    public Mk2Mixing? Mk2Mixing { get; set; }
    public HeathModel? HeathModel { get; set; }
    public EatenOutLowWind? EatenOutLowWind { get; set; }
    public FbiTablesVariant? FbiTables { get; set; }
}

/// <summary>FIRE_MODEL_PARAMS.</summary>
public static class FireModelParams
{
    public const double ForestCapMh = 15000;
    public const double MultiplierValidMax = 1.3;

    public static class Mk2
    {
        public const double R0PerFme = 30;

        public static class Hu
        {
            public const double A = -0.1, BFhsEl = 0.06, CHel = 0.48, HuMin = 0.05;
        }

        public static class PhiM
        {
            public const double MLow = 4.1, MHigh = 24;
            public static readonly IReadOnlyList<double> C = [0.9082, 0.1206, -0.03106, 0.001853, -0.00003467];
        }

        public static class R1
        {
            public const double A = 0.03, B = 0.05024, EU = 0.92628, EFl = 0.79928;
        }

        public static class R1Ramp
        {
            public const double Start = 2, Width = 1;
        }

        public static class R2
        {
            public const double A = 0.19591, EU = 0.8257, EFl = 0.4672, EHu = 0.495;
        }

        public static class R3
        {
            public const double A = 0.05235, EU = 1.19128;
        }

        public static class P2
        {
            public const double FlMin = 1, C0 = -23.9315, CU = 1.7033, CFme = 12.0822, CFl = 0.95236;
        }

        public static class P3
        {
            public const double GateMh = 300, C0 = -32.3074, CU10 = 0.2951, CFme = 26.8734;
        }

        public static class Valid
        {
            public const double U10Min = 5, U10Max = 70, MMin = 4, MMax = 20, WrfMin = 3, WrfMax = 5;
        }
    }

    public static class Availability
    {
        public const double DefaultKbdi = 100;
    }

    public static class MinFineLoad
    {
        public const double Vesta2 = 1.0, Pine = 1.0, Grass = 0.3, Heath = 1.0;
    }

    public static class Grass
    {
        public const EatenOutLowWind EatenOutLowWind = Models.EatenOutLowWind.Spark;
        public const double NaturalMinLoad = 6, GrazedMinLoad = 3, WoodlandWafOpen = 0.5, WoodlandWafClosed = 0.3, WoodlandCoverSplit = 0.3;
        public const double CuringMin = 20, MMin = 2, MMax = 24;
    }

    public static class Heath
    {
        public const HeathModel Model = HeathModel.Refit2024;
        public const double WafOpen = 0.667, WafUnderWoodland = 0.35, HMin = 0.1, MFracMin = 0.01, MFracMax = 0.6, SpreadNoteFraction = 0.25;
        public const double MMin = 4, MMax = 20, U10Max = 70;

        public static class Refit
        {
            public static class Si
            {
                public const double C0 = 2.57903, CU2 = 0.175609, CH = 0.752449, CHU2 = 0.149167, CM = -0.430727;
            }

            public static class Ros
            {
                public const double C0 = 3.34696, CSqrtU2 = 0.588662, CLogit = -0.788551, CLnH = 0.414993;
            }
        }
    }

    public static class Pine
    {
        public const double Cbh = 8, RhoC = 0.15, CfbSpan = 2, VanWagnerC = 25.9, DefaultDroughtFactor = 10, HMin = 2;
    }

    public static class Slope
    {
        public const double SfMax = 16, ValidMaxDeg = 20, ValidMinDeg = -30;
    }

    public static class Lb
    {
        public const double RampStart = 2, RampWidth = 3;
    }

    public static class Spotting
    {
        public const double RosMin = 150, ShortRange = 50, RosFit = 1000, U10Min = 5, FhsMin = 0.5;
    }

    public static class Fbi
    {
        public const double TopMetric = 90000, TopFbi = 200;
    }

    public static class Afdrs
    {
        public const double DefaultCuring = 100;
        public const bool EatenOutFbitg = true;
    }
}
