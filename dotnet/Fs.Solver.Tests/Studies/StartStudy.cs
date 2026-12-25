// Conditions 1, 2 and 5 of CONTRACT.md, section 8, for the start of fires: figures behind the tests, and which cells burn earlier than without a slow start.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.FireSpread;

namespace Fs.Solver.Tests.Studies;

using Scenario = Fs.Solver.Tests.FireSpread.Scenario;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
[DoNotParallelize]
public sealed class StartStudy
{
    private static readonly (string Name, FuelType Fuel, double Wind, double Hours)[] Fuels =
        [("grass-30", FuelType.Grassland, 30, 0.5), ("forest-15", FuelType.DryForestShrubby, 15, 4), ("forest-40", FuelType.DryForestShrubby, 40, 1.5), ("heath-25", FuelType.Heath, 25, 0.75)];

    private static float[] Burn(FuelType fuel, double wind, double hours, double width, Action<SpreadParams> p, double cell, double dtA, out GridSpec g)
    {
        Terrain terrain = SpreadKit.SyntheticTerrain(4500, cell, (_, _) => 50);
        g = terrain.Grid;
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(g, fuel), new Air(WindKmh: wind, MoisturePct: 6), p);
        s.Line(-1500, -width / 2, -1500, width / 2);
        SpreadKit.Run(s, hours * 3600, dtA: dtA);
        return s.Model.Field.ArrivalTime;
    }

    /// <summary>
    /// What:  the cells that burn earlier with a slow start than without one, by direction from the ignition, with and without the round shape of a young
    ///        fire, and with other time steps, cell sizes and renewals of the distances.
    /// Why:   condition 2 asks for the cause of the cells on the flanks that burn up to 6 % too early.
    /// ELI18: A fire that starts slowly must not arrive sooner. We look for the places where it does, and change one thing at a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("grass-30")]
    [DataRow("forest-15")]
    [DataRow("forest-40")]
    [DataRow("heath-25")]
    public void ArrivalTime_SlowStartAgainstNone_WritesTheEarlyCells(string name)
    {
        // Arrange
        StudyOut.Folder();
        var (_, fuel, wind, hours) = Fuels.Single(f => f.Name == name);
        (string Name, bool Round, double Cell, double DtA, int Reinit)[] variants =
            [("as is", true, 30, 12, 10), ("not round", false, 30, 12, 10), ("not round, step 3 s", false, 30, 3, 10), ("not round, 15 m cells", false, 15, 12, 10), ("not round, distances renewed 5 times as often", false, 30, 12, 2)];
        List<string> lines = ["case,width_m,rule,variant,sector,cells,early,largest_share,largest_s,at_arrival_s"];

        // Act
        foreach (double width in new[] { 0.0, 200 })
            foreach (string rule in new[] { "new", "old" })
                foreach (var v in variants)
                {
                    void Set(SpreadParams p, bool slow)
                    {
                        p.Build.ByWidthAndFuel = slow && rule == "new";
                        p.Build.RoundWhenYoung = v.Round;
                        if (!slow) p.Build.MinBuild = 1;
                        p.LevelSet.ReinitEvery = v.Reinit;
                    }
                    float[] slow = Burn(fuel, wind, hours, width, p => Set(p, true), v.Cell, v.DtA, out GridSpec g);
                    float[] none = Burn(fuel, wind, hours, width, p => Set(p, false), v.Cell, v.DtA, out _);
                    foreach (string sector in new[] { "head", "flank", "back" })
                    {
                        int cells = 0, early = 0;
                        double worst = 0, worstS = 0, at = 0;
                        for (int k = 0; k < slow.Length; k++)
                        {
                            if (!float.IsFinite(slow[k]) || slow[k] <= 0 || !(none[k] > 0) || !float.IsFinite(none[k])) continue;
                            double x = g.X0 + k % g.Nx * g.CellSize + 1500, y = g.Y0 + k / g.Nx * g.CellSize;
                            double y1 = Math.Max(0, Math.Abs(y) - width / 2), a = Math.Atan2(y1, x) / SpreadKit.Deg;
                            if ((a <= 15 ? "head" : a < 90 ? "flank" : "back") != sector) continue;
                            cells++;
                            double d = (double)none[k] - slow[k];
                            if (d <= 0.01) continue;
                            early++;
                            worstS = Math.Max(worstS, d);
                            if (d / none[k] > worst) (worst, at) = (d / none[k], none[k]);
                        }
                        lines.Add($"{name},{width},{rule},\"{v.Name}\",{sector},{cells},{early},{StudyOut.N(worst)},{StudyOut.N(worstS, "0.0")},{StudyOut.N(at, "0")}");
                    }
                }

        // Assert
        StudyOut.Write($"early-{name}.csv", lines);
        Assert.HasCount(1 + 2 * 2 * variants.Length * 3, lines);
    }

    /// <summary>
    /// What:  the distance run in still and light wind by a point fire after 10, 20, 30 and 60 minutes, in damp, light and heavy forest, by each rule.
    /// Why:   condition 5: where the new rule is slower than today, the app would show less danger, and the size of that must be known.
    /// ELI18: In damp forest without wind the new rule makes a new fire slower. We measure how much slower.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Share_ForestInCalmAir_WritesBothRules()
    {
        // Arrange
        List<string> lines = ["forest,moisture_pct,fine_load_tha,wind_kmh,minutes,share_today,share_rule,distance_rule_of_today"];

        // Act
        foreach (var (name, m, load) in new[] { ("damp", 10.0, 15.0), ("dry and light", 6.0, 10.0), ("dry and heavy", 6.0, 15.0) })
            foreach (double u in new[] { 5.0, 15, 25, 40 })
            {
                double k = SpreadMath.GrowthRate(FuelCache.FamVesta2, u, 3, m, load), today = 0, rule = 0;
                for (int s = 1; s <= 3600; s++)
                {
                    double t = SpreadMath.BuildFraction(s, false), r = SpreadMath.ShareOf(k * s / 60);
                    today += t;
                    rule += r;
                    if (s is 600 or 1200 or 1800 or 3600) lines.Add($"{name},{m},{load},{u},{s / 60},{StudyOut.N(t, "0.00")},{StudyOut.N(r, "0.00")},{StudyOut.N(rule / today, "0.00")}");
                }
            }

        // Assert
        StudyOut.Write("calm-forest.csv", lines);
        Assert.HasCount(1 + 3 * 4 * 4, lines);
    }
}
