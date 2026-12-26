// "Where you are" at a tapped point. From src/ui/screens/sim/placeInfo.ts.
namespace Fs.App.Screens.Sim;

/// <summary>The nearest point of something: distance, compass bearing and 8-point direction from the tapped point.</summary>
public record NearestPoint(double DistanceM, double BearingDeg, string Dir, double X, double Y);

public sealed record RoadInfo(double DistanceM, double BearingDeg, string Dir, double X, double Y, RoadClass Cls, string ClassWords, int Surface)
    : NearestPoint(DistanceM, BearingDeg, Dir, X, Y)
{
    public string? Name { get; init; }
    public string? SurfaceWords { get; init; }
}

public sealed record TrailInfo(double DistanceM, double BearingDeg, string Dir, double X, double Y)
    : NearestPoint(DistanceM, BearingDeg, Dir, X, Y)
{
    public string? Name { get; init; }
}

public sealed record LocalityInfo(string Name, PlaceKind Kind, double DistanceM, string Dir);

public sealed record ZoneInfo(string Code, ZoneKind Kind, string Name);

public sealed record HomesInfo((int Near, int Far) Within, (double DistanceM, string Dir)? Nearest);

public sealed record GroundInfo(double Elevation, double SlopeDeg, double AspectDeg, string Words);

public sealed record PlaceInfoData(bool HasContext, RoadInfo? Road, TrailInfo? FireTrail, LocalityInfo? Locality, ZoneInfo? Zone, HomesInfo? Homes, GroundInfo? Ground);

/// <summary>Id is one of road, trail, place, zone, homes, nearestHome, ground, none.</summary>
public sealed record PlaceRow(string Id, string Key, string Value);

public static class PlaceInfo
{
    public static readonly (double Near, double Far) HOME_RADII = (500, 1000);
    public const double ON_LINE_M = 15;
    public const double TRAIL_NAME_M = 20;

    private static readonly string[] Compass8Names = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    private static readonly string[] Compass8Long = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    private static double Wrap(double deg) => (deg % 360 + 360) % 360;
    public static string Compass8(double deg) => Compass8Names[(int)Fs.App.Core.Units.JsRound(Wrap(deg) / 45) % 8];
    public static string Compass8Words(double deg) => Compass8Long[(int)Fs.App.Core.Units.JsRound(Wrap(deg) / 45) % 8];

    public static string RoadClassWords(RoadClass c) => c switch
    {
        RoadClass.Motorway => "motorway",
        RoadClass.Primary => "highway",
        RoadClass.Arterial or RoadClass.Subarterial => "main road",
        RoadClass.Distributor => "connecting road",
        RoadClass.Local => "local street",
        RoadClass.Service => "service road or lane",
        RoadClass.Track => "vehicle track",
        RoadClass.Path => "walking track",
        _ => c.ToString(),
    };

    public static string? SurfaceWords(int surface) => surface switch { 1 => "sealed", 2 => "unsealed", 3 => "unsealed, 4WD only", _ => null };

    public static string PlaceKindWords(PlaceKind k) => k.ToString().ToLowerInvariant();

    public static string ZoneKindWords(ZoneKind k) => k switch
    {
        ZoneKind.Residential => "houses",
        ZoneKind.Village => "village",
        ZoneKind.EnvLiving => "large bush blocks",
        ZoneKind.RuralSmall => "small rural lots",
        ZoneKind.Commercial => "shops and businesses",
        ZoneKind.Industrial => "industry",
        ZoneKind.Tourist => "tourist facilities",
        _ => k.ToString(),
    };

    private sealed class Acc
    {
        public double D2 = double.PositiveInfinity, X, Y;
    }

    private static void NearestOnLine(float[] xy, double x, double y, Acc o)
    {
        var n = xy.Length >> 1;
        if (n == 1)
        {
            double dx = xy[0] - x, dy = xy[1] - y;
            var d = dx * dx + dy * dy;
            if (d < o.D2) (o.D2, o.X, o.Y) = (d, xy[0], xy[1]);
            return;
        }

        for (var i = 0; i + 1 < n; i++)
        {
            double ax = xy[2 * i], ay = xy[2 * i + 1], bx = xy[2 * i + 2], by = xy[2 * i + 3];
            double vx = bx - ax, vy = by - ay;
            var len2 = vx * vx + vy * vy;
            var t = len2 > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * vx + (y - ay) * vy) / len2)) : 0;
            double px = ax + vx * t, py = ay + vy * t;
            var d2 = (px - x) * (px - x) + (py - y) * (py - y);
            if (d2 < o.D2) (o.D2, o.X, o.Y) = (d2, px, py);
        }
    }

    private static double Bearing(double x, double y, double px, double py) => Wrap(Math.Atan2(px - x, py - y) * 180 / Math.PI);

    /// <summary>Even-odd point-in-polygon over all rings.</summary>
    public static bool PointInRings(IReadOnlyList<float[]> rings, double x, double y)
    {
        var inside = false;
        foreach (var r in rings)
        {
            var n = r.Length >> 1;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = r[2 * i], yi = r[2 * i + 1], xj = r[2 * j], yj = r[2 * j + 1];
                if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
        }

        return inside;
    }

    public static RoadInfo? NearestRoad(IReadOnlyList<RoadLine> roads, double x, double y)
    {
        var best = -1;
        var acc = new Acc();
        double bx = 0, by = 0;
        for (var i = 0; i < roads.Count; i++)
        {
            var before = acc.D2;
            NearestOnLine(roads[i].Xy, x, y, acc);
            if (acc.D2 < before)
            {
                best = i;
                bx = acc.X;
                by = acc.Y;
            }
        }

        if (best < 0) return null;
        var r = roads[best];
        var bearing = Bearing(x, y, bx, by);
        return new RoadInfo(Math.Sqrt(acc.D2), bearing, Compass8(bearing), bx, by, r.Cls, RoadClassWords(r.Cls), r.Surface)
        {
            Name = string.IsNullOrEmpty(r.Name) ? null : r.Name,
            SurfaceWords = SurfaceWords(r.Surface),
        };
    }

    public static TrailInfo? NearestFireTrail(IReadOnlyList<FireTrailLine> trails, IReadOnlyList<RoadLine> roads, double x, double y)
    {
        var acc = new Acc();
        foreach (var t in trails) NearestOnLine(t.Xy, x, y, acc);
        if (!double.IsFinite(acc.D2)) return null;
        var bearing = Bearing(x, y, acc.X, acc.Y);
        var o = new TrailInfo(Math.Sqrt(acc.D2), bearing, Compass8(bearing), acc.X, acc.Y);
        // RFS fire-trail lines carry no names; the vehicle track along them usually does, and counts as twice as close as a street.
        var bestScore = double.PositiveInfinity;
        var p = new Acc();
        foreach (var r in roads)
        {
            if (string.IsNullOrEmpty(r.Name)) continue;
            p.D2 = double.PositiveInfinity;
            NearestOnLine(r.Xy, acc.X, acc.Y, p);
            if (p.D2 > TRAIL_NAME_M * TRAIL_NAME_M) continue;
            var score = r.Cls == RoadClass.Track ? p.D2 / 4 : p.D2;
            if (score < bestScore)
            {
                bestScore = score;
                o = o with { Name = r.Name };
            }
        }

        return o;
    }

    public static LocalityInfo? NearestLocality(IReadOnlyList<PlaceLabel> places, double x, double y)
    {
        LocalityInfo? best = null;
        foreach (var p in places)
        {
            double dx = p.X - x, dy = p.Y - y;
            var d = Math.Sqrt(dx * dx + dy * dy);
            if (best is null || d < best.DistanceM) best = new(p.Name, p.Kind, d, Compass8(Math.Atan2(dx, dy) * 180 / Math.PI));
        }

        return best;
    }

    public static ZoneInfo? ZoneAt(IReadOnlyList<ZonePolygon> zones, double x, double y)
    {
        foreach (var z in zones)
            if (PointInRings(z.Rings, x, y)) return new(z.Code, z.Kind, z.Name);
        return null;
    }

    public static HomesInfo HomesNear(float[] h, double x, double y)
    {
        double r0 = HOME_RADII.Near * HOME_RADII.Near, r1 = HOME_RADII.Far * HOME_RADII.Far;
        int a = 0, b = 0;
        var best = double.PositiveInfinity;
        double bx = 0, by = 0;
        for (var i = 0; i + 1 < h.Length; i += 2)
        {
            double dx = h[i] - x, dy = h[i + 1] - y;
            var d2 = dx * dx + dy * dy;
            if (d2 <= r1)
            {
                b++;
                if (d2 <= r0) a++;
            }

            if (d2 < best)
            {
                best = d2;
                bx = h[i];
                by = h[i + 1];
            }
        }

        return new HomesInfo((a, b), double.IsFinite(best) ? (Math.Sqrt(best), Compass8(Math.Atan2(bx - x, by - y) * 180 / Math.PI)) : null);
    }

    /// <summary>sampleBilinear of src/core/grid.ts.</summary>
    private static double Sample(GridSpec g, float[] f, double x, double y)
    {
        var fx = (x - g.X0) / g.CellSize;
        var fy = (y - g.Y0) / g.CellSize;
        fx = fx < 0 ? 0 : fx > g.Nx - 1 ? g.Nx - 1 : fx;
        fy = fy < 0 ? 0 : fy > g.Ny - 1 ? g.Ny - 1 : fy;
        var i0 = (int)Math.Min(Math.Floor(fx), g.Nx - 2);
        var j0 = (int)Math.Min(Math.Floor(fy), g.Ny - 2);
        double tx = fx - i0, ty = fy - j0;
        var k = j0 * g.Nx + i0;
        double a = f[k], b = f[k + 1], c = f[k + g.Nx], d = f[k + g.Nx + 1];
        return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
    }

    public static GroundInfo? GroundAt(Terrain t, double x, double y)
    {
        var g = t.Grid;
        var i = (int)Fs.App.Core.Units.JsRound((x - g.X0) / g.CellSize);
        var j = (int)Fs.App.Core.Units.JsRound((y - g.Y0) / g.CellSize);
        if (i < 0 || j < 0 || i >= g.Nx || j >= g.Ny) return null;
        var k = j * g.Nx + i;
        var elevation = Sample(g, t.Elevation, x, y);
        double slope = k < t.SlopeDeg.Length ? t.SlopeDeg[k] : 0;
        var aspect = k < t.AspectDeg.Length ? t.AspectDeg[k] : double.NaN;
        var slopeWords = slope < 2 || !double.IsFinite(aspect) ? "flat ground"
            : $"a {Format.FormatNumber(Fs.App.Core.Units.JsRound(slope))}° slope facing {Compass8Words(aspect)}";
        return new(elevation, slope, aspect, $"{Format.FormatNumber(Fs.App.Core.Units.JsRound(elevation))} m above sea level, on {slopeWords}");
    }

    /// <summary>Everything "Where you are" shows for a tapped point.</summary>
    public static PlaceInfoData Of(double x, double y, ContextLayers? context, Terrain? terrain)
    {
        var ground = terrain is null ? null : GroundAt(terrain, x, y);
        if (context is null) return new(false, null, null, null, null, null, ground);
        return new(true, NearestRoad(context.Roads, x, y), NearestFireTrail(context.FireTrails, context.Roads, x, y), NearestLocality(context.Places, x, y),
            ZoneAt(context.Zones, x, y), HomesNear(context.Homes, x, y), ground);
    }

    private static string Where(double distanceM, string dir) => distanceM < ON_LINE_M ? "right here" : $"{Format.FormatDistance(distanceM)} {dir}";

    /// <summary>The rows, in reading order.</summary>
    public static List<PlaceRow> Rows(PlaceInfoData info)
    {
        var rows = new List<PlaceRow>();
        if (!info.HasContext) rows.Add(new("none", "Roads, trails and homes", "Not available for this place"));
        else
        {
            if (info.Road is { } r)
            {
                var kind = r.SurfaceWords is null ? r.ClassWords : $"{r.ClassWords}, {r.SurfaceWords}";
                rows.Add(new("road", "Nearest road", $"{(r.Name is null ? $"Unnamed {kind}" : $"{r.Name} ({kind})")} · {Where(r.DistanceM, r.Dir)}"));
            }
            else rows.Add(new("road", "Nearest road", "None in the map area"));

            rows.Add(info.FireTrail is { } t
                ? new("trail", "Nearest fire trail", $"{Where(t.DistanceM, t.Dir)}{(t.Name is null ? "" : $" — {t.Name}")}")
                : new("trail", "Nearest fire trail", "None in the map area"));
            if (info.Locality is { } l) rows.Add(new("place", "Nearest named place", $"{l.Name} ({PlaceKindWords(l.Kind)}) · {Format.FormatDistance(l.DistanceM)} {l.Dir}"));
            rows.Add(new("zone", "Land use here", info.Zone is { } z ? $"{z.Name} (zone {z.Code}: {ZoneKindWords(z.Kind)})" : "Outside the residential and built-up zones"));
            if (info.Homes is { } h)
            {
                rows.Add(new("homes", "Homes nearby", $"{Format.FormatNumber(h.Within.Near)} within {Format.FormatDistance(HOME_RADII.Near)} · {Format.FormatNumber(h.Within.Far)} within {Format.FormatDistance(HOME_RADII.Far)}"));
                rows.Add(new("nearestHome", "Nearest home", h.Nearest is { } n ? Where(n.DistanceM, n.Dir) : "None in the map area"));
            }
        }

        if (info.Ground is { } g) rows.Add(new("ground", "Ground", g.Words));
        return rows;
    }
}
