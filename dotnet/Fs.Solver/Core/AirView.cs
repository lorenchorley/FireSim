// src/core/airView.ts: what an atmosphere view holds and how old it is.
namespace Fs.Solver.Core;

public enum AirKind
{
    [Wire("prognostic")] Prognostic,
    [Wire("diagnosed")] Diagnosed,
    [Wire("surface")] Surface,
    [Wire("none")] None,
}

public enum AirField
{
    [Wire("wind")] Wind,
    [Wire("theta")] Theta,
    [Wire("smoke")] Smoke,
}

public static class AirView
{
    public const double AirStaleS = 90;

    public static AirKind AirKind(AtmosphereView? view) => throw new NotImplementedException();
    public static AirLayout AirLayout(AtmosphereView? view) => throw new NotImplementedException();
    public static bool AirHas(AtmosphereView? view, AirField field) => throw new NotImplementedException();
    public static bool HasAirWind(AtmosphereView? view) => throw new NotImplementedException();
    public static double CellHeightAsl(AtmosphereView view, int column, int level, double? baseM = null) => throw new NotImplementedException();
    public static double? AirTime(AtmosphereView? view) => throw new NotImplementedException();
    public static double? AirAgeS(AtmosphereView? view, double shownTimeS) => throw new NotImplementedException();
}
