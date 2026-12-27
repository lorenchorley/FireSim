// The fires of the cliff study (studies/cliff-effect) with today's cliffs and with the cliffs under trees opened, as the application builds the scenario.
using System.Text.Json;
using Fs.Explain;
using Fs.Scenario;
using Fs.Scenario.Data;
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Sim;
using Fs.Solver.Tests.SimRuns;

namespace Fs.Solver.Tests.Studies;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
[DoNotParallelize]
public sealed class CliffFireStudy
{
    /// <summary>The wind direction the preset has before its change (degrees, from).</summary>
    private const double PresetDir = 310;

    private static ScenarioData Site(string site, bool open, TierRequest tier)
    {
        // The shared demo sets the folder of the data; its request is the one of the study.
        DemoScenarios.Demo(site, extent: 6000, tier: tier, duration: 4 * 3600, options: new SimOptionsPatch { FireCellSize = 30 });
        return Build.BuildScenario(new ScenarioRequest
        {
            Centre = DemoSites.All.First(s => s.Id == site).Centre, Extent = 6000, DemoSiteId = site, Duration = 4 * 3600, Online = false, OpenWoodedWalls = open,
            Weather = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Time.CivilToUtc(2025, 12, 20, 11) }, Options = new SimOptionsPatch { FireCellSize = 30, Tier = tier },
        }).GetAwaiter().GetResult();
    }

    private static void TurnWind(ScenarioData s, double from)
    {
        double Turn(double d) => ((d + from - PresetDir) % 360 + 360) % 360;
        foreach (WeatherHour h in s.Weather.Hours)
        {
            h.WindDir10 = Turn(h.WindDir10);
            foreach (PressureLevelData p in h.PressureLevels ?? []) p.WindDir = Turn(p.WindDir);
        }
    }

    private static bool[] Walls(Terrain t) => [.. Enumerable.Range(0, t.SlopeDeg.Length).Select(k => CliffRule.WallToday(t.SlopeDeg[k], t.CliffFraction![k], t.SlopeP90Deg![k]))];

    /// <summary>
    /// What:  burnt area after 1 and 2 hours, ground that was a wall and burnt, and the time to the point 300 m past the top, with cliffs closed and opened.
    /// Why:   the owner would switch the option on without knowing how the fires change.
    /// ELI18: We burn the same fire below a cliff two times: with the cliff as today, and with the cliff open where trees grow. We compare.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("katoomba")]
    [DataRow("kanangra")]
    [DataRow("grose")]
    public void Advance_FireBelowTheCliff_WritesClosedAgainstOpened(string site)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only(site);
        const double end = 2 * 3600;
        using JsonDocument sites = JsonDocument.Parse(File.ReadAllText(StudyOut.StudyFile("cliff-effect", "results", "sites.json")));
        JsonElement[] starts = [.. sites.RootElement.GetProperty(site).GetProperty("starts").EnumerateArray()];
        var jobs = (from start in new[] { 1, 2 } from wind in new[] { "up", "across" } from open in new[] { false, true } from seed in new[] { 1, 2, 3 } select (start, wind, open, seed)).ToArray();
        var lines = new string[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
        {
            var (start, wind, open, seed) = jobs[q];
            JsonElement p = starts[start - 1];
            ScenarioData s = Site(site, open, TierRequest.Standard);
            bool[] today = Walls(DemoScenarios.Demo(site, extent: 6000, tier: TierRequest.Standard, duration: 4 * 3600, options: new SimOptionsPatch { FireCellSize = 30 }).Terrain);
            TurnWind(s, p.GetProperty(wind == "up" ? "windUpFrom" : "windAcrossFrom").GetDouble());
            s = DemoScenarios.WithIgnitions(s, [Scenarios.PointIgnition("a", p.GetProperty("x").GetDouble(), p.GetProperty("y").GetDouble(), 0, 60)], o => { o.Seed = seed; o.Embers = true; });
            var sim = new Simulation(s, new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create });
            sim.SpinUp();
            for (double t = 600; t <= end; t += 600) sim.Advance(t);
            float[] at = sim.Snapshot().Fire.ArrivalTime;
            GridSpec g = s.Terrain.Grid;
            double ha = g.CellSize * g.CellSize / 1e4;
            JsonElement far = p.GetProperty("points")[1];
            int c = DemoScenarios.CellOf(s.Terrain, far.GetProperty("x").GetDouble(), far.GetProperty("y").GetDouble());
            double reached = double.PositiveInfinity;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++) reached = Math.Min(reached, at[c + dj * g.Nx + di]);
            lines[q] = string.Join(',', site, start, wind, open ? "opened" : "closed", seed, StudyOut.N(at.Count(a => a <= 3600) * ha, "0.0"), StudyOut.N(at.Count(a => a <= end) * ha, "0.0"),
                StudyOut.N(Enumerable.Range(0, at.Length).Count(k => today[k] && at[k] <= end) * ha, "0.0"), reached <= end ? StudyOut.N(reached / 60, "0") : "", sim.SpotFires.Length);
        });

        // Assert
        StudyOut.Write($"cliff-fires-{site}.csv", ["site,start,wind,cliffs,seed,area_60min_ha,area_120min_ha,burnt_on_todays_walls_ha,minutes_to_300m_past_the_top,spot_fires", .. lines]);
        Assert.IsTrue(lines.All(l => l.Length > 0));
    }
}
