// The air averaged along the fire front, seen from the side (CONTRACT.md section 6). New in .NET.
//
// 1. The front: cells that burn now and that the fire reached in the last RecentS seconds. Their spread directions, weighted by
//    fire intensity, give the direction "ahead"; their weighted middle is the centre of the strip.
// 2. Along the front, every StepAlongM over the chosen width, the edge of the burnt ground is looked for. A line where no edge
//    is found is left out. So the mean follows a curved front: distance 0 is the edge on every line.
// 3. The mean of the wind, the warmth and the smoke is taken at the same distance from the edge and the same height above the
//    model's ground. A point that fewer than half of the lines reach inside the model is NaN, not a guess.
// 4. "Change" is the wind along the section minus its mean at that height: the slow turning over of the air that a strong wind hides.
namespace Fs.App.Analysis;

public sealed record FrontSectionOptions
{
    /// <summary>Length of front that the mean is taken over (m).</summary>
    public double WidthM { get; init; } = 400;
    /// <summary>How far the section reaches ahead of and behind the front (m).</summary>
    public double ReachM { get; init; } = 1000;
    /// <summary>Height of the section above the ground (m).</summary>
    public double TopM { get; init; } = 1200;
    public double StepAcrossM { get; init; } = 50;
    public double StepAlongM { get; init; } = 25;
    public double StepUpM { get; init; } = 40;
    /// <summary>A burning cell belongs to the front this long after the fire reached it (s).</summary>
    public double RecentS { get; init; } = 300;
}

/// <summary>A speed and where it is: distance from the front (m, ahead positive) and height above the ground (m).</summary>
public sealed record AirExtreme(double SpeedMs, double DistanceM, double HeightM);

public sealed class FrontSection
{
    /// <summary>Lowest height of the section above the ground (m): the wind of the forecast is given there.</summary>
    public const double LowestM = 10;
    /// <summary>"At the ground" for <see cref="DrawnInAhead"/> and <see cref="DrawnInBehind"/>: below this height, and between these distances from the front (m).</summary>
    public const double NearGroundM = 100;
    public const double DrawnInFromM = 100;
    public const double DrawnInToM = 600;

    public required double Time { get; init; }
    /// <summary>Middle of the strip (local m) and the direction "ahead" as a unit vector to the east and to the north.</summary>
    public required (double X, double Y) Centre { get; init; }
    public required (double East, double North) Ahead { get; init; }
    public required FrontSectionOptions Options { get; init; }
    /// <summary>Length of front that has an edge inside the strip and is part of the mean (m).</summary>
    public required double UsedWidthM { get; init; }

    /// <summary>Distances from the front and heights above the ground, evenly spaced. The fields are row by row from the lowest height.</summary>
    public required float[] Distance { get; init; }
    public required float[] Height { get; init; }
    public required float[] Ground { get; init; }
    public required float[] Across { get; init; }
    public required float[] Up { get; init; }
    public required float[] Change { get; init; }
    public required float[] Warmth { get; init; }
    public required float[] Smoke { get; init; }

    public required AirExtreme Rising { get; init; }
    public required AirExtreme Sinking { get; init; }
    /// <summary>Mean change of the wind towards the fire at the ground (m/s): positive when the fire draws air in from that side.</summary>
    public required double DrawnInAhead { get; init; }
    public required double DrawnInBehind { get; init; }

    /// <summary>The four corners of the strip on the map (local m): x, y, x, y, ...</summary>
    public double[] Corners()
    {
        var (n, w) = (Options.ReachM, Options.WidthM / 2);
        double[] result = new double[8];
        (double S, double Q)[] corners = [(-n, -w), (n, -w), (n, w), (-n, w)];
        for (var c = 0; c < 4; c++) (result[c * 2], result[c * 2 + 1]) = Place(Centre, Ahead, corners[c].S, corners[c].Q);
        return result;
    }

    /// <summary>null when nothing spreads now, or when the snapshot holds no three-dimensional wind.</summary>
    public static FrontSection? Of(FireField fire, AtmosphereView? atmosphere, double time, FrontSectionOptions? options = null)
    {
        var o = options ?? new FrontSectionOptions();
        var air = AirSampler.Of(atmosphere);
        if (air is null || Front(fire, time, o.RecentS) is not var (centre, ahead)) return null;

        var lines = new List<(double Q, double Edge)>();
        var half = (int)Math.Floor(o.WidthM / 2 / o.StepAlongM + 1e-9);
        for (var l = -half; l <= half; l++)
        {
            if (Edge(fire, time, centre, ahead, l * o.StepAlongM) is { } edge) lines.Add((l * o.StepAlongM, edge));
        }

        if (lines.Count == 0) return null;

        var reach = (int)Math.Floor(o.ReachM / o.StepAcrossM + 1e-9);
        var nx = 2 * reach + 1;
        var nz = (int)Math.Floor((o.TopM - LowestM) / o.StepUpM + 1e-9) + 1;
        var n = nx * nz;
        var distance = new float[nx];
        var height = new float[nz];
        var ground = new float[nx];
        float[] across = new float[n], up = new float[n], warmth = new float[n], smoke = new float[n];
        for (var k = 0; k < nz; k++) height[k] = (float)(LowestM + k * o.StepUpM);
        for (var i = 0; i < nx; i++)
        {
            distance[i] = (float)((i - reach) * o.StepAcrossM);
            var inside = lines.Select(l => Place(centre, ahead, l.Edge + distance[i], l.Q)).Where(p => air.Contains(p.X, p.Y)).ToList();
            var enough = inside.Count * 2 >= lines.Count;
            ground[i] = enough ? (float)inside.Average(p => air.Ground(p.X, p.Y)) : float.NaN;
            for (var k = 0; k < nz; k++)
            {
                double a = 0, w = 0, t = 0, s = 0;
                foreach (var (x, y) in inside)
                {
                    var v = air.At(x, y, air.Ground(x, y) + height[k]);
                    a += v.U * ahead.East + v.V * ahead.North;
                    w += v.W;
                    t += v.Warmth;
                    s += v.Smoke;
                }

                var m = enough ? inside.Count : double.NaN;
                var at = k * nx + i;
                (across[at], up[at], warmth[at], smoke[at]) = ((float)(a / m), (float)(w / m), (float)(t / m), (float)(s / m));
            }
        }

        var change = ChangeOf(across, nx, nz);
        return new FrontSection
        {
            Time = time, Centre = centre, Ahead = ahead, Options = o, UsedWidthM = Math.Min(o.WidthM, lines.Count * o.StepAlongM),
            Distance = distance, Height = height, Ground = ground, Across = across, Up = up, Change = change, Warmth = warmth, Smoke = smoke,
            Rising = Extreme(up, distance, height, 1), Sinking = Extreme(up, distance, height, -1),
            DrawnInAhead = -NearGround(change, distance, height, 1), DrawnInBehind = NearGround(change, distance, height, -1),
        };
    }

    private static (double X, double Y) Place((double X, double Y) centre, (double East, double North) ahead, double s, double q) =>
        (centre.X + ahead.East * s - ahead.North * q, centre.Y + ahead.North * s + ahead.East * q);

    /// <summary>Middle and direction of the part of the front that spreads now, weighted by fire intensity.</summary>
    internal static ((double X, double Y) Centre, (double East, double North) Ahead)? Front(FireField fire, double time, double recent)
    {
        var g = fire.Grid;
        double east = 0, north = 0, weight = 0;
        var cells = new List<(double X, double Y, double E, double N, double Weight)>();
        for (var k = 0; k < fire.ArrivalTime.Length; k++)
        {
            double arrival = fire.ArrivalTime[k];
            if (!(arrival >= 0 && arrival <= time && arrival >= time - recent) || fire.BurnState[k] != (byte)BurnState.Burning) continue;
            double w = fire.Intensity[k];
            var turn = fire.SpreadDir[k] * Math.PI / 180;
            if (!(w > 0) || !double.IsFinite(turn)) continue;
            cells.Add((g.X0 + k % g.Nx * g.CellSize, g.Y0 + k / g.Nx * g.CellSize, Math.Sin(turn), Math.Cos(turn), w));
            east += w * Math.Sin(turn);
            north += w * Math.Cos(turn);
            weight += w;
        }

        if (cells.Count == 0) return null;
        // A ring that spreads to all sides alike has no direction of its own: the most intense cell then decides.
        var length = Math.Sqrt(east * east + north * north);
        if (length < 0.2 * weight)
        {
            var top = cells.MaxBy(c => c.Weight);
            (east, north, length) = (top.E, top.N, 1);
        }

        var ahead = (East: east / length, North: north / length);
        // Only the cells that spread that way (within 60 degrees) place the strip: not the flanks and not the back.
        var head = cells.Where(c => c.E * ahead.East + c.N * ahead.North >= 0.5).ToList();
        if (head.Count == 0) head = cells;
        var sum = head.Sum(c => c.Weight);
        return ((head.Sum(c => c.X * c.Weight) / sum, head.Sum(c => c.Y * c.Weight) / sum), ahead);
    }

    /// <summary>
    /// Distance from the centre line to the edge of the burnt ground on one line across the front; null when there is none within
    /// SearchM. It starts at the centre line and goes to the nearest edge, so a spot fire far ahead is not taken for the front.
    /// </summary>
    private static double? Edge(FireField fire, double time, (double X, double Y) centre, (double East, double North) ahead, double q)
    {
        const double searchM = 400;
        const double stepM = 5;
        bool Burnt(double s)
        {
            var (x, y) = Place(centre, ahead, s, q);
            var k = Grids.CellAt(fire.Grid, x, y);
            return k >= 0 && fire.ArrivalTime[k] >= 0 && fire.ArrivalTime[k] <= time;
        }

        var forward = Burnt(0);
        for (var d = stepM; d <= searchM; d += stepM)
        {
            var s = forward ? d : -d;
            if (Burnt(s) != forward) return forward ? s - stepM / 2 : s + stepM / 2;
        }

        return null;
    }

    private static float[] ChangeOf(float[] across, int nx, int nz)
    {
        var change = new float[across.Length];
        for (var k = 0; k < nz; k++)
        {
            var row = across.AsSpan(k * nx, nx);
            double sum = 0;
            var count = 0;
            foreach (var v in row)
            {
                if (!float.IsFinite(v)) continue;
                sum += v;
                count++;
            }

            for (var i = 0; i < nx; i++) change[k * nx + i] = (float)(row[i] - sum / count);
        }

        return change;
    }

    private static AirExtreme Extreme(float[] up, float[] distance, float[] height, int sign)
    {
        var best = -1;
        for (var k = 0; k < up.Length; k++)
        {
            if (float.IsFinite(up[k]) && (best < 0 || up[k] * sign > up[best] * sign)) best = k;
        }

        return best < 0 ? new AirExtreme(double.NaN, double.NaN, double.NaN) : new AirExtreme(up[best], distance[best % distance.Length], height[best / distance.Length]);
    }

    private static double NearGround(float[] change, float[] distance, float[] height, int side)
    {
        double sum = 0;
        var count = 0;
        for (var k = 0; k < change.Length; k++)
        {
            var d = distance[k % distance.Length] * side;
            if (height[k / distance.Length] > NearGroundM || d < DrawnInFromM || d > DrawnInToM || !float.IsFinite(change[k])) continue;
            sum += change[k];
            count++;
        }

        return count == 0 ? double.NaN : sum / count;
    }
}
