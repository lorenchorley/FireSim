// The scenarios on flat ground of src/sim/validation/spread.test.ts (V12 to V14, and the edits of the fuel), in whole runs, with its marks.
// V16 is in FireSpread/StartWindowTests, with the same marks and longer runs.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class SpreadTests
{
    static readonly LatLon Origin = new() { Lat = -33.715, Lon = 150.285 };

    /// <summary>The wind after the change blows towards this direction.</summary>
    const double NewWindTo = 50;

    sealed record WindChange(Watched Run, double At, Dictionary<double, (double Dir, double Ros)> Heads, Dictionary<double, double> FlankKm);

    static readonly Lazy<WindChange> Change = new(() =>
    {
        double start = Time.LmstToUtc("2025-12-20", 11, Origin.Lon), at = (Time.LmstToUtc("2025-12-20", 15, Origin.Lon) - start) / 1000;
        WeatherSeries weather = Presets.WeatherPresets["hot-nw-sw-change"].Build(start, 6, new PresetSite { Location = Origin, SourceElevation = 500 });
        var heads = new Dictionary<double, (double, double)>();
        var flank = new Dictionary<double, double>();
        Watched r = Watched.Run(
            new Synth { Extent = 12000, StartUtc = DateTime.UnixEpoch.AddMilliseconds(start), Duration = 6 * Hour, Weather = weather, Ignitions = [Synth.Point(-2000, 2000, 45)] }, at + Hour, 300,
            (sim, t) =>
            {
                SimStats s = sim.Stats();
                heads[t] = (s.HeadDir, s.HeadRos);
                flank[t] = FlankKm(sim.Terrain.Grid, sim.StateView().Fire.ArrivalTime, t);
            });
        return new WindChange(r, at, heads, flank);
    });

    /// <summary>The length of the edge that faces the new wind, to within 45 degrees, measured on the burnt cells alone.</summary>
    static double FlankKm(GridSpec g, float[] arrival, double t)
    {
        int B(int i, int j) => arrival[j * g.Nx + i] <= t ? 1 : 0;
        int n = 0;
        for (int j = 1; j < g.Ny - 1; j++)
            for (int i = 1; i < g.Nx - 1; i++)
            {
                if (B(i, j) == 0 || (B(i - 1, j) & B(i + 1, j) & B(i, j - 1) & B(i, j + 1)) == 1) continue;
                int gx = B(i + 1, j + 1) + 2 * B(i + 1, j) + B(i + 1, j - 1) - B(i - 1, j + 1) - 2 * B(i - 1, j) - B(i - 1, j - 1);
                int gy = B(i + 1, j + 1) + 2 * B(i, j + 1) + B(i - 1, j + 1) - B(i + 1, j - 1) - 2 * B(i, j - 1) - B(i - 1, j - 1);
                if ((gx, gy) != (0, 0) && Math.Abs(Units.AngleDiffDeg(Math.Atan2(-gx, -gy) / SpreadKit.Deg, NewWindTo)) <= 45) n++;
            }
        return n * g.CellSize * 1.122 / 1000; // the mean length of a staircase of cells, over all directions
    }

    /// <summary>
    /// What:  V12. Half an hour after the wind change the head runs with the new wind, and the old flank burns with at least 80 % of the speed of the old head.
    /// Why:   the danger of a wind change, the most important lesson of the app, would not show.
    /// ELI18: The wind turns. The long side of the fire becomes the front.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_WindChange_TurnsTheFlankIntoTheHead()
    {
        // Arrange
        WindChange c = Change.Value;
        FireField f = c.Run.Sim.StateView().Fire;
        var (before, after) = (c.Heads[c.At - 1800], c.Heads[c.At + 1800]);

        // Act
        double flank = Watched.Median(Enumerable.Range(0, f.Ros.Length)
            .Where(k => f.ArrivalTime[k] > c.At + 600 && f.ArrivalTime[k] < c.At + 2400 && Math.Abs(Units.AngleDiffDeg(f.SpreadDir[k], NewWindTo)) < 30).Select(k => (double)f.Ros[k]));
        Record("V12 head", new { beforeDir = before.Dir, beforeKmh = 3.6 * before.Ros, afterDir = after.Dir, afterKmh = 3.6 * after.Ros, flankKmh = 3.6 * flank });

        // Assert
        Assert.IsLessThanOrEqualTo(45, Math.Abs(Units.AngleDiffDeg(after.Dir, NewWindTo)));
        Assert.IsGreaterThanOrEqualTo(0.8 * before.Ros, flank);
    }

    /// <summary>
    /// What:  V12. The card on the wind change comes at least an hour before it, with the length of the exposed flank to 20 %.
    /// Why:   a warning that comes late, or with a wrong length, is of no use.
    /// ELI18: The program must say early that the wind will turn, and how long the dangerous side is.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_WindChange_WarnsAnHourBeforeWithTheFlank()
    {
        // Arrange
        WindChange c = Change.Value;
        Insight? early = c.Run.Cards.Find(x => x.Kind == InsightKind.WindChange && x.Time <= c.At - Hour);
        Assert.IsNotNull(early, c.Run.Kinds);

        // Act
        double said = double.Parse(Regex.Match(early.Body, @"(\d+(?:\.\d+)?) km flank").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        double measured = c.FlankKm[FsConv.Round(early.Time / 300) * 300];
        Record("V12 card", new { minutesBefore = (c.At - early.Time) / 60, saidKm = said, measuredKm = measured });

        // Assert
        Assert.IsLessThanOrEqualTo(0.2, Math.Abs(said / measured - 1), $"the card says {said} km, measured {measured} km");
    }

    /// <summary>
    /// What:  V12. The run gives the card on the dead-man zone.
    /// Why:   crews on the flank would get no warning.
    /// ELI18: The side of the fire can become the front. The program must warn of the place beside it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_WindChange_GivesTheDeadManZoneCard()
    {
        // Arrange
        Watched r = Change.Value.Run;
        // Act
        bool shown = r.Has(InsightKind.DeadManZone);
        // Assert
        Assert.IsTrue(shown, r.Kinds);
    }

    /// <summary>V13: a prescribed burn, two years old, in the way of a line fire. Speed and intensity in it, over those beside it.</summary>
    static (double Ros, double Intensity, Watched Run) OldBurn(double windKmh)
    {
        var t0 = new DateTime(2026, 12, 20, 3, 0, 0, DateTimeKind.Utc);
        static double Ms(DateTime t) => (t - DateTime.UnixEpoch).TotalMilliseconds;
        var projection = new LocalProjection(Origin);
        double[] LonLat(double x, double y)
        {
            LatLon p = projection.ToLatLon(x, y);
            return [p.Lon, p.Lat];
        }
        var burn = JsonSerializer.SerializeToElement(new
        {
            type = "FeatureCollection",
            features = new[]
            {
                new
                {
                    type = "Feature",
                    properties = new
                    {
                        FireType = 2, FireName = "HR", FireYear = 202425, Label = "2024-25 Prescribed Burn",
                        StartDate = Ms(new DateTime(2024, 12, 18, 13, 0, 0, DateTimeKind.Utc)), EndDate = Ms(new DateTime(2024, 12, 19, 13, 0, 0, DateTimeKind.Utc)),
                    },
                    geometry = new { type = "Polygon", coordinates = new[] { new[] { LonLat(0, -600), LonLat(1200, -600), LonLat(1200, 600), LonLat(0, 600), LonLat(0, -600) } } },
                },
            },
        });
        Synth setup = new()
        {
            Extent = 4000, StartUtc = t0, WindKmh = windKmh, DroughtFactor = 8, Kbdi = 60, Duration = 6 * Hour, MoisturePct = 8, Ignitions = [Synth.Line((-400, -1500), (-400, 1500))],
        };
        ScenarioData s = setup.Scenario();
        HistoryRaster history = History.RasteriseFireHistory(s.Terrain.Grid, History.ParseFireHistory(burn), Ms(t0));
        var forest = new byte[s.Terrain.Elevation.Length];
        Array.Fill(forest, (byte)13);
        s.Fuel = FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = s.Terrain, Derived = Analysis.TerrainDerived(s.Terrain), ClassId = forest, History = history, T0 = Ms(t0), DroughtFactor = 8, Kbdi = 60, Month = 12,
        });
        s.FuelHistory = history.Compact;
        Watched r = Watched.Run(setup with { Given = s }, 6 * Hour, 1800);

        FireField f = r.Sim.StateView().Fire;
        (double Ros, double Intensity) Box(double y0, double y1)
        {
            var cells = new List<int>();
            for (double x = 90; x <= 400; x += 30)
                for (double y = y0; y <= y1; y += 30)
                    cells.Add(Grid.CellAt(r.Grid, x, y));
            cells.RemoveAll(k => !float.IsFinite(f.ArrivalTime[k]));
            return (Watched.Median(cells.Select(k => (double)f.Ros[k])), Watched.Median(cells.Select(k => (double)f.Intensity[k])));
        }
        var (inside, beside) = (Box(-300, 300), Box(900, 1300));
        Record($"V13 {windKmh} km/h", new { ros = inside.Ros / beside.Ros, intensity = inside.Intensity / beside.Intensity });
        return (inside.Ros / beside.Ros, inside.Intensity / beside.Intensity, r);
    }

    /// <summary>
    /// What:  V13. At 10 km/h of wind, a prescribed burn of two years ago halves the speed and takes 60 % off the intensity, and has its card.
    /// Why:   the app would not show what a hazard reduction burn is for.
    /// ELI18: Two years ago people burnt the litter here. Now the fire must be slower and weaker.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_RecentBurnInALightWind_SlowsAndWeakensTheFire()
    {
        // Arrange, Act
        var (ros, intensity, run) = OldBurn(10);

        // Assert
        Assert.IsLessThanOrEqualTo(0.5, ros);
        Assert.IsLessThanOrEqualTo(0.4, intensity);
        Assert.IsTrue(run.Has(InsightKind.RecentBurn), run.Kinds);
    }

    /// <summary>
    /// What:  V13. At 20 km/h the same burn slows the fire less: between 50 and 90 % of the speed beside it.
    /// Why:   the app would teach that a recent burn also holds a fire on a windy day.
    /// ELI18: In a strong wind the old burn helps less. The program must show that.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_RecentBurnInAStrongerWind_SlowsTheFireLess()
    {
        // Arrange, Act
        double ros = OldBurn(20).Ros;

        // Assert
        Assert.IsGreaterThan(0.5, ros);
        Assert.IsLessThan(0.9, ros);
    }

    /// <summary>
    /// What:  V14. Two line fires that meet at 30 degrees close at 90 % of the geometric speed or more, with the junction card. The extra push of the
    ///        junction works only where the fire's own wind is not worked out in the plane (coupling off, or the 3-D air).
    /// Why:   the sudden run of a junction, which has killed people, would not show.
    /// ELI18: Two fires come together like scissors. The point between them must move very fast.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(QualityTier.Fast, 0)]
    [DataRow(QualityTier.Fast, 1)]
    [DataRow(QualityTier.Standard, 1)]
    public void Advance_TwoFiresThatMeet_CloseFast(QualityTier tier, double coupling)
    {
        // Arrange
        double sin = Math.Sin(15 * SpreadKit.Deg), sx = 500 * sin, sy = 500 * Math.Cos(15 * SpreadKit.Deg);
        Ignition Arm(string id, params (double, double)[] points) => new() { Id = id, Kind = IgnitionKind.Line, Points = points, Time = 0, Origin = IgnitionOrigin.Observed };
        Watched r = Watched.Run(new Synth
        {
            Extent = 1400, Cell = 10, WindKmh = 0, Duration = Hour, Fuel = FuelType.Heath, Tier = tier, Options = o => o.Coupling = coupling,
            Ignitions = [Arm("a", (-sx, sy - 300), (0, -300)), Arm("b", (0, -300), (sx, sy - 300))],
        }.Plain(), 2400, 600);

        // Act
        float[] arrival = r.Arrival;
        double closing = 3600 * 150 / (Arrivals.At(r.Grid, arrival, 0, -50) - Arrivals.At(r.Grid, arrival, 0, -200)), least = 0.9 * r.Formula(0, 0, 0, 8).Rw / sin;
        int pushed = r.Sim.StateView().Fire.Driver.Count(d => d == (byte)SpreadDriver.Junction);
        Record($"V14 {tier} coupling {coupling}", new { closingMh = closing, leastMh = least, junctionCells = pushed });

        // Assert
        Assert.IsGreaterThanOrEqualTo(least, closing);
        Assert.IsTrue(r.Has(InsightKind.JunctionZone), r.Kinds);
        Assert.AreEqual((tier, coupling) != (QualityTier.Fast, 1), pushed > 3, $"{pushed} cells");
        if ((tier, coupling) == (QualityTier.Fast, 1)) Assert.AreEqual(0, pushed);
    }

    /// <summary>
    /// What:  a break of 60 m without fuel stops the front (no embers). Without the break, more than 1,000 cells burn behind it.
    /// Why:   a fire would creep over ground that cannot burn.
    /// ELI18: We remove all fuel on a strip. The fire must stop there.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_BreakWithoutFuel_StopsTheFront()
    {
        // Arrange
        Synth open = new() { Duration = 3 * Hour, MoisturePct = 8, Ignitions = [Synth.Line((-900, -600), (-900, 600))] };
        static int Beyond(Watched r) => r.Arrival.Where((t, k) => t <= 3 * Hour && r.Grid.X0 + k % r.Grid.Nx * r.Grid.CellSize > 90).Count();

        // Act
        int behind = Beyond(Watched.Run(open with { FuelAt = (x, _) => x is > 0 and <= 60 ? FuelType.NonFuel : null }, 3 * Hour, 1800)), without = Beyond(Watched.Run(open, 3 * Hour, 1800));
        Record("fuel break", new { cellsBehind = behind, cellsWithoutBreak = without });

        // Assert
        Assert.AreEqual(0, behind);
        Assert.IsGreaterThan(1000, without);
    }

    sealed record Edited(double Scar, double Litter, double Untouched);

    /// <summary>Speeds (m/h) from 60 to 540 m into a square burnt just now, into one with one more level of litter, and in the same place without edits.</summary>
    static readonly Lazy<Edited> Edits = new(() =>
    {
        Synth plain = new() { Duration = 3 * Hour, MoisturePct = 8, Ignitions = [Synth.Line((-900, -1200), (-900, 1200))] };
        Watched r = Watched.Run(plain with
        {
            Edits =
            [
                new FuelEdit { Id = "scar", Shape = new BrushShape.Polygon { Points = [(0, -1300), (600, -1300), (600, 0), (0, 0)] }, SetTimeSinceFire = 0 },
                new FuelEdit { Id = "litter", Shape = new BrushShape.Polygon { Points = [(0, 0), (600, 0), (600, 1300), (0, 1300)] }, SurfaceHazardDelta = 1 },
            ],
        }, 3 * Hour, 1800);
        var e = new Edited(r.Speed(0, -600, 90, 60, 540), r.Speed(0, 600, 90, 60, 540), Watched.Run(plain, 3 * Hour, 1800).Speed(0, 600, 90, 60, 540));
        Record("fuel edits", new { scarMh = e.Scar, litterMh = e.Litter, untouchedMh = e.Untouched });
        return e;
    });

    /// <summary>
    /// What:  ground burnt just now stops the head, or leaves it 10 % of its speed at most.
    /// Why:   the edit "burnt just now" would do nothing, and black ground is where crews go to be safe.
    /// ELI18: The ground has just burnt. The fire has nothing to eat there.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Edit_GroundBurntJustNow_StopsTheHead()
    {
        // Arrange
        Edited e = Edits.Value;
        // Act
        bool stopped = !double.IsFinite(e.Scar) || e.Scar <= 0.1 * e.Untouched;
        // Assert
        Assert.IsTrue(stopped, $"{e}");
    }

    /// <summary>
    /// What:  one more level of surface litter makes the head more than 10 % faster.
    /// Why:   the edit of the litter would do nothing.
    /// ELI18: More dry leaves on the ground make a faster fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Edit_OneMoreLevelOfLitter_SpeedsTheHead()
    {
        // Arrange
        Edited e = Edits.Value;
        // Act
        double ratio = e.Litter / e.Untouched;
        // Assert
        Assert.IsGreaterThan(1.1, ratio, $"{e}");
    }
}
