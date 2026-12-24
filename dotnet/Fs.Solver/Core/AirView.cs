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

    public static AirKind AirKind(AtmosphereView? view)
    {
        if (view == null) return Core.AirKind.None;
        if (view.Kind is AtmosphereViewKind k) return k == AtmosphereViewKind.Diagnosed ? Core.AirKind.Diagnosed : Core.AirKind.Prognostic;
        return view.Nz > 0 ? Core.AirKind.Prognostic : Core.AirKind.Surface;
    }

    public static AirLayout AirLayout(AtmosphereView? view) => view?.Layout ?? Core.AirLayout.Flat;

    /// <summary>True when the field's array holds a value for every column and level.</summary>
    public static bool AirHas(AtmosphereView? view, AirField field)
    {
        if (view == null || view.Nz <= 0 || view.Grid == null) return false;
        double n = (double)view.Grid.Nx * view.Grid.Ny * view.Nz;
        if (n <= 0) return false;
        return field switch
        {
            AirField.Wind => view.U.Length >= n && view.V.Length >= n && view.W.Length >= n,
            AirField.Theta => view.ThetaAnomaly.Length >= n,
            _ => view.Smoke.Length >= n,
        };
    }

    public static bool HasAirWind(AtmosphereView? view) => AirHas(view, AirField.Wind);

    /// <summary>Height (m ASL) of the centre of a level in a column (j nx + i), for either layout.</summary>
    public static double CellHeightAsl(AtmosphereView view, int column, int level, double? baseM = null)
    {
        double datum = baseM ?? view.BaseM ?? 0;
        double lv = view.Levels[level];
        if (AirLayout(view) == Core.AirLayout.Flat) return datum + lv;
        double h0 = view.TerrainHeight[column];
        double J = view.TopM is double top && top > 0 ? 1 - h0 / top : 1;
        return datum + h0 + lv * J;
    }

    /// <summary>Simulation time (s) of the air a view holds, or null.</summary>
    public static double? AirTime(AtmosphereView? view) => view?.Time is double t && double.IsFinite(t) ? t : null;

    /// <summary>How much older the air is than the picture it is shown with (s, never negative), or null.</summary>
    public static double? AirAgeS(AtmosphereView? view, double shownTimeS) => AirTime(view) is double t ? Math.Max(0, shownTimeS - t) : null;
}
