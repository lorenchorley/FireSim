// src/explain/params.ts: the constants of the insight engine (spec §10); the [H]/[V]/[K] tags are in the TypeScript.
namespace Fs.Explain;

public static class Params
{
    public static class Engine
    {
        public const double CadenceS = 60;
        public const double TileM = 500;
        public const int Persistence = 2;
        public const double CooldownS = 900;
        public const double Hysteresis = 0.8;
        public const int MaxNewPerCycle = 3;
        public const double DedupRadiusM = 1000;
        public const double HashBucketM = 250;
        public const double HeadDirectionMin = 0.8;
        public const double MaxFrontExamined = 6000;
        public const double RatioCap = 2;
    }

    public static class Notes
    {
        public const double SteepDeg = 20;
        public const double SubgridShare = 0.3;
    }

    public static class Upslope
    {
        public const double MinCells = 5, MaxAngleDeg = 45, MinSlopeDeg = 10, MinRosMs = 0.05, WatchSlopeDeg = 20;
    }

    public static class Downslope
    {
        public const double MinCells = 5, MaxAngleDeg = 45, MaxSlopeDeg = -10, MaxWindAlongKmh = 10, S43FloorDistM = 50,
            S43OppositeWallDeg = 15, S43WallSampleM = 150, S10MinWindKmh = 25, S10MinSlopeDeg = 10, S10MaxMoisture = 8, S10MinCells = 2;
    }

    public static class Gully
    {
        public const double MinAxialSlopeDeg = 20, MaxTpiSmall = -10, MinTrench = 0.3, BaseDistM = 200, MaxWindAngleDeg = 45,
            AnabaticQh = 150, AnabaticMaxURidge = 5, DangerAttach = 0.5, MinSteepCells = 2;
    }

    public static class Eruptive
    {
        public const double MaxAngleDeg = 30, MinA = 0.5, RunM = 60, MinCells = 2, AttachCentreDeg = 22, AttachWidthDeg = 6,
            TrenchFloor = 0.4, AlignFullDeg = 60, AlignHalfDeg = 120, AlignWindKmh = 10, DangerAE = 0.5, DangerG = 1.5, GMax = 2.5,
            IndraftScale = 3;
    }

    public static class RidgeCrest
    {
        public const double DistM = 150, MinURidgeKmh = 15, MaxAngleDeg = 60, NormalRadiusM = 90;
    }

    public static class LeeEddy
    {
        public const double MinSep = 0.5, AheadM = 500, MinCells = 3;
    }

    public static class Vls
    {
        public const double MinVls = 0.5, LookM = 1000, MinURidge = 5, MinCells = 2, LateralCells = 1;
    }

    public static class Saddle
    {
        public const double DistM = 1000, MaxAngleDeg = 45, MinURidgeKmh = 15;
    }

    public static class Valley
    {
        public const double MinReliefM = 150, FireDistM = 2000, MinDiffDeg = 45, MinFloorWindMs = 1, FloorHavM = 30, MinCells = 3;
    }

    public static class RidgeSpeedUp
    {
        public const double FireDistM = 1000, MinSpeedUp = 0.25, UpwindM = 1000, MinCrestWindMs = 2;
    }

    public static class Spotting
    {
        public const double AheadM = 500, MinBark = 3, MinU10Kmh = 30, MaxMoisture = 7, MinCells = 3;
    }

    public static class SpotFire
    {
        public const double MinDistM = 200, WatchDistM = 1000, CooldownS = 600;
    }

    public static class MassSpotting
    {
        public const double MinCount = 10, WindowS = 1800, RadiusM = 2000;
    }

    public static class Junction
    {
        public const double MaxGapM = 300, FaceAngleDeg = 45, MaxAlphaDeg = 45, WatchAlphaDeg = 60, WatchGapM = 200, MaxProbe = 3000,
            FactorCap = 6;
    }

    public static class WindChange
    {
        public const double MinShiftDeg = 45, MinPostKmh = 15, HorizonS = 3 * 3600, MergeS = 2 * 3600, FlankAngleDeg = 45,
            HoldAfterS = 1200, TurnS = 900;
    }

    public static class Dmz
    {
        public const double HorizonS = 3600, Minutes = 5, GridM = 60, RefreshS = 300, MinCells = 1;
    }

    public static class Plume
    {
        public const double MinNc = 10, MinLengthM = 200;
        public const int Persistence = 5;
    }

    public static class Pyro
    {
        public const double WatchCH = 8, WatchFfdi = 25, DangerCH = 10, DangerFfdi = 50, LclMarginM = 500;
    }

    public static class FireWind
    {
        public const double MinShare = 0.3, MinAbsMs = 1.0, RelBg = 0.3, MinAgeS = 60;
        public const int Persistence = 5;
    }

    public static class Anabatic
    {
        public const double MinQh = 150, MinSlopeDeg = 10, MinUpslopeMs = 1, MaxURidgeMs = 5, LmstStart = 9, LmstEnd = 17,
            FireDistM = 1000, MinCells = 3;
    }

    public static class Katabatic
    {
        public const double MaxSunDeg = 5, MinSlopeDeg = 5, MinGate = 0.5, FireDistM = 1000, MinCells = 3, S17SunsetWindowS = 5400,
            S17LagS = 7200, S17MinTurnDeg = 90, S17MinWindMs = 0.5;
    }

    public static class ThermalBelt
    {
        public const double MinDTheta = 3, BandM = 75, DTWarmer = 2, DRhDrier = 10, FloorRadiusM = 1000, FloorHavM = 20,
            RidgeMinURidgeKmh = 15, MinCells = 2;
    }

    public static class Inversion
    {
        public const double MinDTheta = 3, BreakWithinS = 3600, BrokenDTheta = 1, WetRain24Mm = 2, SmokeMaxSunDeg = 15;
    }

    public static class AspectDry
    {
        public const double MinSlopeDeg = 10, NorthFrom = 300, NorthTo = 60, WestFrom = 240, WestTo = 300, WestAfterLmst = 12,
            MinDrierPp = 1.5, OppositeRadiusM = 1000, OppositeHalfWidthDeg = 45, S38AngleDeg = 45, S38MinWindKmh = 5,
            S38AfternoonLmst = 12, MinCells = 2;
    }

    public static class MoistGully
    {
        public const double FireDistM = 300, WetterPp = 3, FaRatio = 0.5, DroughtKbdi = 150, DroughtFa = 0.8, MaxTpiSmall = -5, MinCells = 2;
    }

    public static class HeavyFuel
    {
        public const double FhsS = 3.5, Bark = 3, FhsEl = 3, WatchFlameM = 10, MinCells = 2;
    }

    public static class RecentBurn
    {
        public const double MaxYears = 5, DistM = 500;
    }

    public static class Crown
    {
        public const double ICrown = 10000, IGate = 4000, FhRatio = 0.66, Cfb = 0.5, MinCells = 2;
    }

    public static class Drought
    {
        public const double Df = 9, Kbdi = 150;
    }

    public static class NightSlow
    {
        public const double RosRatio = 0.5, MoistureRisePp = 3;
    }

    public static class Afternoon
    {
        public const double LmstStart = 13, LmstEnd = 17, WindowH = 1, SearchStart = 10, SearchEnd = 19, S13DirFrom = 270,
            S13DirTo = 340, S13MinKmh = 30, S13MaxRh = 20, S13MinT = 32, S13Fbi = 50;
    }

    public static class Breach
    {
        public const double MinSpotBreakM = 10, CanopyCover = 0.3, CanopyRadiusM = 20, BTrees = 0.38, BOpen = 0.99;
    }

    public static class Debris
    {
        public const double WindowS = 600;
    }

    public static class General
    {
        public const double SteepShare = 0.1, SteepSlopeDeg = 20, EmbersExitShare = 0.05, WindDrivenMaxNc = 2, WindDrivenMinKmh = 20,
            LightWindMaxKmh = 5, LightWindShare = 0.5, NarrowGullySlopeDeg = 25, AtmosCellDefaultM = 200, NarrowGullySearchM = 300,
            MountainWaveCrossShare = 0.3, MountainWaveFrLo = 0.6, MountainWaveFrHi = 1.2, MountainWaveSn = 0.5, MountainWaveURidge = 10,
            FoehnDirFrom = 250, FoehnDirTo = 320, FoehnMinMs = 15;
        public const int LightWindPersistence = 10;
    }

    public static class Forecast
    {
        public const double ExtraHours = 3, DefaultDf = 10;
    }

    public static class Safety
    {
        public const double ToblerBase = 6, ToblerK = 3.5, ToblerOffset = 0.05, OffTrack = 0.6, Load = 0.8, RefugeMultiple = 4,
            DoublingSlopeDeg = 11, DoublingWindKmh = 16;
    }

    /// <summary>Sites east (lee) of the Great Dividing Range, by demo site id (spec §10.2 foehn).</summary>
    public static readonly IReadOnlyDictionary<string, bool> LeeOfDivide = new Dictionary<string, bool>
    {
        ["katoomba"] = true,
        ["grose"] = true,
        ["tomah"] = true,
        ["gospers"] = true,
        ["kanangra"] = true,
        ["budawangs"] = true,
        ["barrington"] = true,
        ["thredbo"] = true,
        ["warrumbungles"] = false,
    };

    /// <summary>Coarse Great Dividing Range line, north to south (spec §10.2 foehn).</summary>
    public static readonly (double Lat, double Lon)[] DivideLine =
    [
        (-28.3, 152.2),
        (-30.0, 151.6),
        (-31.5, 151.1),
        (-32.0, 150.4),
        (-33.0, 150.0),
        (-34.0, 150.0),
        (-35.0, 149.6),
        (-36.0, 149.1),
        (-36.8, 148.2),
    ];

    /// <summary>The centres of the demo sites of src/data/demoSites.ts, in its order: the only part explain reads.</summary>
    internal static readonly (string Id, double Lat, double Lon)[] DemoSiteCentres =
    [
        ("katoomba", -33.715, 150.285),
        ("grose", -33.62, 150.33),
        ("tomah", -33.53, 150.425),
        ("kanangra", -33.99, 150.12),
        ("thredbo", -36.5, 148.3),
        ("gospers", -32.98, 150.6),
        ("budawangs", -35.35, 150.27),
        ("barrington", -32.06, 151.47),
        ("warrumbungles", -31.28, 149.02),
    ];
}
