// src/scenario/openMeteo.ts: clearSkyGhi only (scenario/weather.ts needs it). The rest of the file is in Fs.Scenario.
// SCENARIO_PARAMS.linkeTurbidity is the constant below.
namespace Fs.Solver.Scenario;

public static class OpenMeteo
{
    public const double LinkeTurbidity = 3;

    public static double ClearSkyGhi(double ms, double lat, double lon, double altitude) => throw new NotImplementedException();
}
