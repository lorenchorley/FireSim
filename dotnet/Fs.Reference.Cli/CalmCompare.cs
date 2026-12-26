using Fs.Reference.Coupled;
using Fs.Reference.Fire;
using Fs.Solver.Core;

namespace Fs.Reference.Cli;

/// <summary>The case heath-calm: is the wind that the fire makes in the application right enough (DESIGN.md section 11)?</summary>
public static class CalmCompare
{
    static readonly double[] Times = [120, 240, 360], Rings = [200, 300, 400, 600];

    /// <summary>Convective number of Byram: 2 g I / (density · cp · T · (wind - rate)³), I = heat of a metre of head (W/m).</summary>
    public static double ConvectiveNumber(double heat, double wind, double rate, double kelvin)
        => 2 * Fs.Solver.Core.Physics.G * heat / (100_000 / (287.05 * kelvin) * Fs.Solver.Core.Physics.CP * kelvin * Math.Pow(wind - rate, 3));

    /// <summary>What the head of a fire gives at a 10 m wind, for the strength of the coupling.</summary>
    public static void Strength()
    {
        foreach (var (name, fuel, wind) in new[] { ("grass-flat", Cases.Grass(8), 4.0), ("heath-calm", Cases.Heath(8), Cases.CalmWind) })
        {
            double rate = FireModel.SpeedOf(fuel, wind, 0, 0, 0, false).Along(1, 0), heat = FireModel.HeatOf(fuel, rate) * rate;
            Console.WriteLine($"{name}: 10 m wind {wind} m/s, head {rate:F4} m/s, heat {FireModel.HeatOf(fuel, rate) / 1e6:F2} MJ/m2 and {heat / 1e6:F2} MW for a metre of head, convective number {ConvectiveNumber(heat, wind, rate, 303):F1}");
        }
    }

    public static void Run(string folder, int count)
    {
        const double radius = 60; var site = Cases.HeathCalm(); var level = site.First;
        var refs = new List<(LevelResult R, ArrivalMap Map, WindMap Wind)>();
        for (int n = 0; n < count; n++, level = level.Finer())
        {
            var run = new CoupledRun(site, level, site.First); run.Load(Path.Combine(folder, $"level{level.Number}.restart"));
            Console.WriteLine($"level {level.Number}: places without a time, time from the cells around, largest and mean error of that (s): {run.Repaired}");
            var r = run.Finish(); var g = run.Air.Inner.G; var (mu, mv) = run.MeanMade();
            refs.Add((r, run.MapAt(360, radius),
                new(mu, mv, g.Nx, g.Ny, level.InnerCell, level.InnerCell / 2 - site.InnerMargin - site.Centre.X, level.InnerCell / 2 - site.InnerMargin - site.Centre.Y)));
        }
        Console.WriteLine("area (ha), head (m from the middle), width (m) at 2 | 4 | 6 minutes");
        Console.WriteLine($"then the wind the fire makes at 10 m, mean of {site.WindFrom:F0} to {site.WindTo:F0} s, towards the fire (m/s): upwind side downwind all, at {string.Join(" | ", Rings)} m");
        for (int n = 0; n < refs.Count; n++)
        {
            var (r, map, wind) = refs[n];
            Console.WriteLine($"reference level {r.Level.Number}: {Shape(map)}  its own area {string.Join(" ", new[] { 120, 240, 360 }.Select(t => $"{r.History.MinBy(h => Math.Abs(h.Time - t))!.Hectares:F3}"))} ha; strongest wind up at each minute {string.Join(" ", r.History.Select(h => $"{h.StrongestUpdraught:F1}"))} m/s; heat into the air {string.Join(" ", r.History.Select(h => $"{h.HeatMegawatt:F0}"))} MW");
            Console.WriteLine($"   wind {Winds(wind)}");
            if (n > 0) Console.WriteLine($"   against level {n}: {Difference(refs[n - 1].Map, map)}");
        }
        // the front of the reference alone, in the wind that the reference has without its fire
        var last = refs[^1].R.History.OrderBy(h => h.Time).ToArray(); var fuel = Cases.Heath(8);
        double Without(double t)
        {
            if (t <= last[0].Time) return last[0].Without;
            for (int k = 1; k < last.Length; k++) if (t <= last[k].Time) return last[k - 1].Without + (last[k].Without - last[k - 1].Without) * (t - last[k - 1].Time) / (last[k].Time - last[k - 1].Time);
            return last[^1].Without;
        }
        var front = new FrontSolver((int)(site.Width / 2.5), (int)(site.Height / 2.5), 2.5, 0, 0); front.Ignite(site.Ignition);
        var alone = ArrivalMap.Of(front, new SpeedFunction((_, _, t) => FireModel.SpeedOf(fuel, Without(t), 0, 0, 0, false), false), site.Centre, radius, 360);
        Console.WriteLine($"reference without the wind of the fire: {Shape(alone)}");
        double mean = Enumerable.Range(0, 361).Average(t => Without(t));
        Console.WriteLine($"10 m wind without fire in the reference: {string.Join(" ", last.Select(h => $"{h.Without:F3}"))} m/s, mean {mean:F3}, given to the application");
        var best = refs[^1].Map;
        foreach (double cell in new[] { 10.0, 30 })
            foreach (var tier in new[] { TierRequest.Fast, TierRequest.Standard, TierRequest.High })
            {
                var how = new AppSetup { Fuel = FuelType.Heath, Moisture = 8, Wind = mean, Minutes = 11, WindFrom = site.WindFrom, WindTo = site.WindTo, LastSize = 360 };
                var with = AppRun.Start(tier, cell, SlowStart.Off, true, how); var no = AppRun.Start(tier, cell, SlowStart.Off, false, how);
                Console.WriteLine($"{tier}, {cell} m: {Shape(with.Map)}  against the reference {Difference(with.Map, best)}  ({with.Seconds:F0} s; size {(with.Whole && no.Whole ? "whole" : "CUT")}, run to {with.Until:F0} s; own area at minute 6 {with.Minutes[5].OwnHectares:F3} ha; head {with.HeadRate:F5} m/s at 4 m/s, reference {FireModel.SpeedOf(fuel, 4, 0, 0, 0, false).Along(1, 0):F5}; heat {with.HeatOfHead / 1e6:F2} and {FireModel.HeatOf(fuel, 0.2) / 1e6:F2} MJ/m2)");
                Console.WriteLine($"   wind {Winds(with.Made)}");
                Console.WriteLine($"   strongest wind up at each minute {string.Join(" ", with.Minutes.Take(7).Select(m => $"{m.StrongestUpdraught:F1}"))} m/s; heat into the air {string.Join(" ", with.Minutes.Take(7).Select(m => $"{m.HeatMegawatt:F0}"))} MW");
                Console.WriteLine($"   without the wind of the fire: {Shape(no.Map)}");
            }
    }

    static string Shape(ArrivalMap map) => string.Join(" | ", Times.Select(t => { var s = map.Shape(t); return $"{s.Hectares:F3} {s.Head:F1} {s.Width:F1}"; }));
    static string Winds(WindMap w) => string.Join(" | ", Rings.Select(r => { var a = w.Ring(r); return $"{a.Upwind:F3} {a.Side:F3} {a.Downwind:F3} {a.All:F3}"; }));
    static string Difference(ArrivalMap a, ArrivalMap b)
    {
        var d = ArrivalMap.Difference(a, b, 360);
        return $"arrival, {d.Count} places, mean {d.Mean:F2} s ({100 * d.MeanShare:F1} %), 90 % {d.Ninety:F2} s ({100 * d.NinetyShare:F1} %), with sign {d.Signed:F2} s";
    }
}
