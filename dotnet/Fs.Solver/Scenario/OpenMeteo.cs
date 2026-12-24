// src/scenario/openMeteo.ts: clearSkyGhi only (scenario/weather.ts needs it). The rest of the file is in Fs.Scenario.
// SCENARIO_PARAMS.linkeTurbidity is the constant below.
namespace Fs.Solver.Scenario;

public static class OpenMeteo
{
    public const double LinkeTurbidity = 3;

    /// <summary>Clear-sky GHI (W/m²) at an instant for a site (clearness reference, §11.2).</summary>
    public static double ClearSkyGhi(double ms, double lat, double lon, double altitude)
    {
        var sun = Terrain.Solar.SolarPosition(ms, lat, lon);
        if (!(sun.Elevation > 0)) return 0;
        return Terrain.Solar.ClearSkyIrradiance(sun.Elevation, altitude, LinkeTurbidity, sun.DistanceAU).Ghi;
    }
}
