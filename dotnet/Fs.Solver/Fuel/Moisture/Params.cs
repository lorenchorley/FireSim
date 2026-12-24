// src/fuel/moisture/params.ts: MOISTURE_PARAMS. A Partial<MoistureParams> is an Action on a copy.
namespace Fs.Solver.Fuel.Moisture;

public sealed class MoistureParams
{
    public required double LapseNight { get; set; }
    public required double LapseDay { get; set; }
    public required double LapseSunLoDeg { get; set; }
    public required double LapseSunHiDeg { get; set; }
    public required double LapseBlhLo { get; set; }
    public required double LapseBlhHi { get; set; }
    public required double BlhDefault { get; set; }
    public required double DewLapse { get; set; }
    public required double Period1CloudMax { get; set; }
    public required double AS { get; set; }
    public required double BU { get; set; }
    public required double BeamExtinction { get; set; }
    public required double DiffuseExtinction { get; set; }
    public required double SinSunFloor { get; set; }
    public required double UFDivisor { get; set; }
    public required double ChmCoverFloor { get; set; }
    public required double LwCoolOpen { get; set; }
    public required double LwCoolCanopy { get; set; }
    public required double DroughtDampMax { get; set; }
    public required double DroughtDampDfLo { get; set; }
    public required double DroughtDampDfHi { get; set; }
    public required double GullyMaxPp { get; set; }
    public required double GullyTpiM { get; set; }
    public required double GullyKbdiLo { get; set; }
    public required double GullyKbdiHi { get; set; }
    public required double CalibrationWarnPp { get; set; }
    public required double TauDry { get; set; }
    public required double TauWet { get; set; }
    public required double FTauMin { get; set; }
    public required double FTauMax { get; set; }
    public required double FTauRefH { get; set; }
    public required double FTauRefWKmh { get; set; }
    public required double FTauRefT { get; set; }
    public required double MEqMin { get; set; }
    public required double InterceptBase { get; set; }
    public required double InterceptPerCover { get; set; }
    public required double RainResetRate { get; set; }
    public required double HeSfRef { get; set; }
    public required double HeSfScale { get; set; }
    public required double HeRateMin { get; set; }
    public required double HeRateMax { get; set; }
    public required double RainWindowH { get; set; }
    public required double DewRateMax { get; set; }
    public required double DewRateCoef { get; set; }
    public required double DewDryBase { get; set; }
    public required double DewDrySf { get; set; }
    public required double DewStoreMm { get; set; }
    public required double DewMaxPp { get; set; }
    public required double MMin { get; set; }
    public required double MMax { get; set; }
    public required double SpinUpHours { get; set; }
    public required double PerCellHours { get; set; }
    public required double SpinUpStepH { get; set; }
    public required bool SpinUpLut { get; set; }
    public required double LutElevBand { get; set; }
    public required double LutCoverBins { get; set; }
    public required double DailyRainStopHour { get; set; }
    public required double NightSubStepS { get; set; }
    public MoistureParams Copy() => (MoistureParams)MemberwiseClone();

    /// <summary>MOISTURE_PARAMS (shared: do not change it).</summary>
    public static MoistureParams Default { get; } = new()
    {
        LapseNight = 6.5,
        LapseDay = 9.8,
        LapseSunLoDeg = 5,
        LapseSunHiDeg = 15,
        LapseBlhLo = 0.75,
        LapseBlhHi = 1.25,
        BlhDefault = 1500,
        DewLapse = 1.8,
        Period1CloudMax = 0.6,
        AS = 0.02,
        BU = 0.5,
        BeamExtinction = 0.4,
        DiffuseExtinction = 0.8,
        SinSunFloor = 0.1,
        UFDivisor = 2,
        ChmCoverFloor = 0.8,
        LwCoolOpen = 3,
        LwCoolCanopy = 0.5,
        DroughtDampMax = 0.5,
        DroughtDampDfLo = 8,
        DroughtDampDfHi = 10,
        GullyMaxPp = 3,
        GullyTpiM = 20,
        GullyKbdiLo = 100,
        GullyKbdiHi = 150,
        CalibrationWarnPp = 1.5,
        TauDry = 1.5,
        TauWet = 2.0,
        FTauMin = 0.3,
        FTauMax = 5,
        FTauRefH = 30,
        FTauRefWKmh = 5,
        FTauRefT = 30,
        MEqMin = 2,
        InterceptBase = 0.5,
        InterceptPerCover = 1.0,
        RainResetRate = 0.2,
        HeSfRef = 200,
        HeSfScale = 400,
        HeRateMin = 0.5,
        HeRateMax = 2,
        RainWindowH = 48,
        DewRateMax = 0.09,
        DewRateCoef = 0.02,
        DewDryBase = 0.1,
        DewDrySf = 300,
        DewStoreMm = 0.3,
        DewMaxPp = 40,
        MMin = 2,
        MMax = 250,
        SpinUpHours = 168,
        PerCellHours = 48,
        SpinUpStepH = 1,
        SpinUpLut = true,
        LutElevBand = 25,
        LutCoverBins = 10,
        DailyRainStopHour = 18,
        NightSubStepS = 600,
    };

    /// <summary><c>moistureParams(over)</c>: a copy of the defaults, then the override.</summary>
    public static MoistureParams Resolve(Action<MoistureParams>? over = null)
    {
        MoistureParams p = Default.Copy();
        over?.Invoke(p);
        return p;
    }
}
