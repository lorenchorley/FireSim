// What a fire must do when its input changes (src/sim/validation/properties.test.ts), on seeded ground, with the marks of passMarks.json.
// A failure is a finding to report, not something to correct in the solver.
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class PropertyTests
{
    /// <summary>
    /// What:  a map turned by 90, 180 and 270 degrees (ground, wind, ignition) gives the first fire, turned: arrival times and burnt cells.
    /// Why:   an error that favours one axis of the grid would bend every fire a little, and every other check would still pass.
    /// ELI18: We turn the hills, the wind and the start of the fire. The fire must turn with them.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_MapTurnedByQuarters_TurnsTheFire()
    {
        // Arrange
        double tolerance = Mark("rotation", "toleranceMeasuredS").GetDouble(), worst = 0;
        int same = 0;
        var failures = new List<string>();

        // Act
        for (int seed = 101; seed <= 108; seed++)
        {
            DrawnCase c = DrawnCase.Draw(seed, Extent);
            Burn first = RunOf(On(c).Plain());
            for (int q = 1; q <= 3; q++)
            {
                Burn turned = RunOf(On(c.Turned(q)).Plain());
                double diff = LargestDifference(first, turned, q);
                if (diff == 0) same++;
                worst = Math.Max(worst, diff);
                if (diff > tolerance || !first.Burnt.SequenceEqual(turned.Burnt)) failures.Add($"seed {seed}, {q * 90} degrees: {diff} s, cells {string.Join(' ', first.Burnt)} and {string.Join(' ', turned.Burnt)}");
            }
        }
        Record("P-rotation", new { pairs = 24, bitForBit = same, largestDifferenceS = worst, failures = failures.Count });

        // Assert
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    /// <summary>Cell (i, j) of the first run is cell (n-1-j, i) after one quarter turn.</summary>
    static double LargestDifference(Burn first, Burn turned, int quarters)
    {
        int n = first.Grid.Nx;
        double diff = 0;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int ti = i, tj = j;
                for (int t = 0; t < quarters; t++) (ti, tj) = (n - 1 - tj, ti);
                float a = first.Arrival[j * n + i], b = turned.Arrival[tj * n + ti];
                if (!a.Equals(b)) diff = Math.Max(diff, float.IsFinite(a) && float.IsFinite(b) ? Math.Abs((double)a - b) : double.PositiveInfinity);
            }
        return diff;
    }

    /// <summary>
    /// What:  how far downwind the fire has burnt after one hour at 10, 20 and 30 km/h, on seeded ground: with constant litter moisture and
    ///        no heating by the sun, and with the model's own moisture and heating.
    /// Why:   the wind could change sign on some slopes, or the heated slopes could turn its effect round.
    /// ELI18: We blow harder on the same fire. The fire must not reach less far.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(201, 8, true, DisplayName = "constant moisture, no heating")]
    [DataRow(211, 4, false, DisplayName = "the model's own moisture and heating")]
    public void Advance_StrongerWind_ReachesNoLessFar(int from, int count, bool plain)
    {
        // Arrange
        double slack = Mark("moreWind", "slackM").GetDouble(), drop = 0;
        double[] winds = [10, 20, 30];
        var failures = new List<string>();

        // Act
        for (int seed = from; seed < from + count; seed++)
        {
            DrawnCase c = DrawnCase.Draw(seed, Extent);
            double[] reach = [.. winds.Select(u =>
            {
                Synth s = On(c) with { WindKmh = u };
                return Farthest(RunOf(plain ? s.Plain() : s), c);
            })];
            double fall = Math.Max(reach[0] - reach[1], reach[1] - reach[2]);
            drop = Math.Max(drop, fall);
            if (fall > slack) failures.Add($"seed {seed}: {string.Join(' ', reach)} m at {string.Join(' ', winds)} km/h");
        }
        Record(plain ? "P-moreWind-hooks" : "P-moreWind-free", new { cases = count, largestDropM = drop, failures = failures.Count });

        // Assert
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    /// <summary>
    /// What:  the Head fire figure after one hour on flat ground with one fuel, at five wind speeds.
    /// Why:   the figure on the screen could fall while the fire runs faster, because it comes from one cell.
    /// ELI18: On flat ground we blow harder. The speed that the app shows must not go down.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRun")]
    public void Stats_StrongerWindOnFlatGround_ShowsNoSlowerHead()
    {
        // Arrange
        double[] winds = [5, 10, 20, 30, 40];
        Synth flat = new Synth { Extent = Extent, Cell = Cell, Ignitions = [Synth.Point(0, 0, 30)] }.Plain();

        // Act
        double[] kmh = [.. winds.Select(u => 3.6 * RunOf(flat with { WindKmh = u }).HeadRos)];
        Record("P-moreWind-flat", new { winds, headRosKmh = kmh });

        // Assert
        CollectionAssert.AreEqual(kmh.Order().ToArray(), kmh, string.Join(' ', kmh));
    }

    /// <summary>
    /// What:  the fire of a wetter run stays inside that of the drier run: no other cell burns and no cell burns sooner.
    /// Why:   a wetter day could give a faster fire on some ground, the opposite of what the app teaches.
    /// ELI18: We make the litter wetter. The fire must not reach a place sooner than before.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_WetterLitter_ReachesNoCellSooner()
    {
        // Arrange
        double slack = Mark("moreMoisture", "slackS").GetDouble(), earliest = 0;
        double[] levels = [6, 10, 14];
        int onlyWet = 0;
        var failures = new List<string>();

        // Act
        for (int seed = 301; seed <= 308; seed++)
        {
            DrawnCase c = DrawnCase.Draw(seed, Extent, 20, 40);
            Burn[] runs = [.. levels.Select(m => RunOf(On(c).Plain(m)))];
            for (int i = 1; i < levels.Length; i++)
            {
                (float Dry, float Wet)[] burnt = [.. runs[i - 1].Arrival.Zip(runs[i].Arrival).Where(p => p.Second <= Hour)];
                int only = burnt.Count(p => !(p.Dry <= Hour));
                double sooner = burnt.Where(p => p.Dry <= Hour).Select(p => (double)p.Dry - p.Wet).Append(0).Max();
                onlyWet += only;
                earliest = Math.Max(earliest, sooner);
                if (only > 0 || sooner > slack) failures.Add($"seed {seed}, {levels[i]} % against {levels[i - 1]} %: {only} cells burnt only in the wetter run, up to {sooner} s sooner");
            }
        }
        Record("P-moreMoisture", new { cases = 8, cellsBurntOnlyWet = onlyWet, largestEarlierS = earliest, failures = failures.Count });

        // Assert
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    /// <summary>
    /// What:  the burnt area every 600 s, with and without a strip of bare ground across the wind. The fire must reach the strip in half of the cases.
    /// Why:   a fire break could make a fire larger somewhere on the map, and nobody would notice from one demonstration.
    /// ELI18: We put a bare strip in front of the fire. The fire must not burn more ground than before.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_BareStripAcrossTheWind_BurnsNoMoreGround()
    {
        // Arrange
        double slack = Math.Round(Mark("firebreak", "slackHa").GetDouble() * 1e4 / (Cell * Cell));
        int reached = 0, rise = 0;
        var failures = new List<string>();

        // Act
        for (int seed = 401; seed <= 408; seed++)
        {
            DrawnCase c = DrawnCase.Draw(seed, Extent, 15, 40, 200);
            double ahead = 300 + 50 * new Rng(seed + 4001).Int(5);
            var (ux, uy) = Units.AzimuthToUnit(Downwind(c));
            Burn open = RunOf(On(c));
            Burn broken = RunOf(On(c) with { FuelAt = (x, y) => Math.Abs((x - c.X) * ux + (y - c.Y) * uy - ahead) <= Cell ? FuelType.NonFuel : null });
            if (Farthest(open, c) >= ahead + Cell) reached++;
            int most = broken.Burnt.Zip(open.Burnt, (a, b) => a - b).Max();
            rise = Math.Max(rise, most);
            if (most > slack) failures.Add($"seed {seed}: cells {string.Join(' ', open.Burnt)} without the strip, {string.Join(' ', broken.Burnt)} with it");
        }
        Record("P-firebreak", new { cases = 8, stripReached = reached, largestRiseCells = rise, failures = failures.Count });

        // Assert
        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.IsGreaterThanOrEqualTo(4, reached, "the fire must reach the strip, or the check says nothing");
    }

    /// <summary>
    /// What:  every snapshot at or before the time of a change, against the run without it. The change is known from the start, or made in the past.
    ///        It must alter the end in half of the cases.
    /// Why:   a change could leak into the past through a checkpoint or a random draw, and the run played again would not be the one that was seen.
    /// ELI18: We change something at a set time. All that happened before must stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Edit_ChangeAtATime_LeavesEveryEarlierSnapshot()
    {
        // Arrange
        string[] skip = [.. Mark("laterChange", "skipped").EnumerateArray().Select(x => x.GetString()!)];
        int total = 0, compared = 0, effective = 0;
        var failures = new List<string>();

        // Act
        for (int seed = 501; seed <= 504; seed++)
        {
            DrawnCase c = DrawnCase.Draw(seed, Extent, 15, 35);
            double at = 1200 + 60 * new Rng(seed + 5001).Int(21);
            (Simulation Sim, Dictionary<double, uint> Hashes) Finished(Action<Simulation>? setup = null)
            {
                var hashes = new Dictionary<double, uint>();
                Simulation sim = (On(c) with
                {
                    Duration = Hour, Setup = setup, OnSnapshot = s => hashes[s.Time] = Hash.SnapshotHash(s, skip),
                    Options = o => (o.Embers, o.MaxEmbers, o.Seed) = (true, 1500, 7),
                }).Start();
                sim.Advance(Hour);
                return (sim, hashes);
            }
            var before = Finished().Hashes;
            foreach (var (kind, change) in Changes(c, at, new Rng(seed + 5002)))
            {
                total++;
                var known = Finished(change).Hashes;
                foreach (var (t, h) in before.Where(p => p.Key <= at))
                {
                    compared++;
                    if (known.TryGetValue(t, out uint k) && k == h) continue;
                    failures.Add($"seed {seed}, {kind} at {at} s, known from the start: the snapshot at {t} s differs");
                    break;
                }
                Simulation past = Finished().Sim;
                change(past);
                past.Advance(at);
                compared++;
                if (Hash.SnapshotHash(past.Snapshot(), skip) != before[at]) failures.Add($"seed {seed}, {kind} at {at} s, made in the past: the state at {at} s differs");
                if (known[Hour] != before[Hour]) effective++;
            }
        }
        Record("P-laterChange", new { cases = total, snapshotsCompared = compared, changeChangedTheEnd = effective, failures = failures.Count });

        // Assert
        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.IsGreaterThanOrEqualTo(total / 2, effective, "the changes must alter the end, or the check says nothing");
    }

    static (string Kind, Action<Simulation> Change)[] Changes(DrawnCase c, double at, Rng r)
    {
        var late = new Ignition { Id = "late", Kind = IgnitionKind.Point, Points = [(FsConv.Round(r.Range(-600, 600)), FsConv.Round(r.Range(-600, 600)))], Time = at, Radius = 30, Origin = IgnitionOrigin.Observed };
        var (ux, uy) = Units.AzimuthToUnit(Downwind(c));
        return
        [
            ("a second ignition", sim => sim.Ignite(late.Copy())),
            ("a wind direction change", sim => sim.Edit(new WindDirectionEdit { Id = "wd", Dir = (c.WindFromDeg + 90) % 360, Time = at }, at)),
            ("bare ground ahead of the fire", sim => sim.Edit(new FuelEdit { Id = "fe", Shape = new BrushShape.Circle { X = c.X + 350 * ux, Y = c.Y + 350 * uy, Radius = 250 }, SetType = FuelType.NonFuel }, at)),
        ];
    }
}
