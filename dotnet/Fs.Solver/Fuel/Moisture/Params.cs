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
    public static MoistureParams Default => throw new NotImplementedException();
    /// <summary><c>moistureParams(over)</c>: a copy of the defaults, then the override.</summary>
    public static MoistureParams Resolve(Action<MoistureParams>? over = null) => throw new NotImplementedException();
}
