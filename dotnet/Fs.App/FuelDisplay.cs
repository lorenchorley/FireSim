// A display copy of the fuel map with the fuel-brush edits applied, shown at once; the engine applies the real edit. From src/ui/fuelDisplay.ts.
namespace Fs.App;

public static class FuelDisplay
{
    // Typical fine fuel load (t/ha) per hazard score point, by layer.
    private const double SurfacePerScore = 4.5, NearSurfacePerScore = 1.5, ElevatedPerScore = 2, BarkPerScore = 1.2;

    /// <summary>Deep copy: every array layer is copied.</summary>
    public static FuelMap CloneFuel(FuelMap f)
    {
        var o = f.Copy();
        var g = f.Grid;
        o.Grid = new GridSpec { Nx = g.Nx, Ny = g.Ny, CellSize = g.CellSize, X0 = g.X0, Y0 = g.Y0, Origin = new LatLon { Lat = g.Origin.Lat, Lon = g.Origin.Lon } };
        o.Sources = [.. f.Sources];
        o.Type = [.. f.Type];
        o.SurfaceHazard = [.. f.SurfaceHazard];
        o.NearSurfaceHazard = [.. f.NearSurfaceHazard];
        o.NearSurfaceHeight = [.. f.NearSurfaceHeight];
        o.ElevatedHazard = [.. f.ElevatedHazard];
        o.ElevatedHeight = [.. f.ElevatedHeight];
        o.BarkHazard = [.. f.BarkHazard];
        o.SurfaceLoad = [.. f.SurfaceLoad];
        o.NearSurfaceLoad = [.. f.NearSurfaceLoad];
        o.ElevatedLoad = [.. f.ElevatedLoad];
        o.BarkLoad = [.. f.BarkLoad];
        o.CanopyHeight = [.. f.CanopyHeight];
        o.CanopyCover = [.. f.CanopyCover];
        o.Curing = [.. f.Curing];
        o.TimeSinceFire = [.. f.TimeSinceFire];
        o.LastFireKind = [.. f.LastFireKind];
        o.FuelClass = f.FuelClass?.ToArray();
        o.Wrf = f.Wrf?.ToArray();
        o.CanopyLoad = f.CanopyLoad?.ToArray();
        o.CanopyHeightEff = f.CanopyHeightEff?.ToArray();
        o.Flags = f.Flags?.ToArray();
        o.MoistureOffset = f.MoistureOffset?.ToArray();
        o.FireCount30 = f.FireCount30?.ToArray();
        o.FireCountTfi = f.FireCountTfi?.ToArray();
        o.BreakWidth = f.BreakWidth?.ToArray();
        return o;
    }

    /// <summary>Cell indices whose centres lie inside a brush shape.</summary>
    public static List<int> CellsInShape(FuelMap f, BrushShape shape)
    {
        var g = f.Grid;
        double x0, x1, y0, y1;
        if (shape is BrushShape.Circle c)
        {
            (x0, x1, y0, y1) = (c.X - c.Radius, c.X + c.Radius, c.Y - c.Radius, c.Y + c.Radius);
        }
        else
        {
            var ring0 = ((BrushShape.Polygon)shape).Points;
            if (ring0.Length < 3) return [];
            (x0, x1, y0, y1) = (ring0.Min(p => p.X), ring0.Max(p => p.X), ring0.Min(p => p.Y), ring0.Max(p => p.Y));
        }

        var ring = (shape as BrushShape.Polygon)?.Points;
        var i0 = Math.Max(0, (int)Math.Ceiling((x0 - g.X0) / g.CellSize));
        var i1 = Math.Min(g.Nx - 1, (int)Math.Floor((x1 - g.X0) / g.CellSize));
        var j0 = Math.Max(0, (int)Math.Ceiling((y0 - g.Y0) / g.CellSize));
        var j1 = Math.Min(g.Ny - 1, (int)Math.Floor((y1 - g.Y0) / g.CellSize));
        var o = new List<int>();
        for (var j = j0; j <= j1; j++)
        {
            var y = g.Y0 + j * g.CellSize;
            for (var i = i0; i <= i1; i++)
            {
                var x = g.X0 + i * g.CellSize;
                var inside = shape is BrushShape.Circle k
                    ? (x - k.X) * (x - k.X) + (y - k.Y) * (y - k.Y) <= k.Radius * k.Radius
                    : BrushGeometry.PointInRing(x, y, ring!);
                if (inside) o.Add(j * g.Nx + i);
            }
        }

        return o;
    }

    private static double Clamp4(double v) => v < 0 ? 0 : v > 4 ? 4 : v;

    private static double Rescale(double load, double before, double after, double perScore)
    {
        if (after <= 0) return 0;
        if (before > 0 && load > 0) return load * after / before;
        return after * perScore;
    }

    /// <summary>Apply one fuel edit in place; returns the number of cells changed.</summary>
    public static int ApplyFuelEdit(FuelMap f, FuelEdit e)
    {
        var cells = CellsInShape(f, e.Shape);
        foreach (var k in cells)
        {
            if (e.SetType is { } type)
            {
                f.Type[k] = (byte)type;
                if (type is FuelType.NonFuel or FuelType.Water)
                {
                    f.SurfaceHazard[k] = f.NearSurfaceHazard[k] = f.ElevatedHazard[k] = f.BarkHazard[k] = 0;
                    f.SurfaceLoad[k] = f.NearSurfaceLoad[k] = f.ElevatedLoad[k] = f.BarkLoad[k] = 0;
                    f.NearSurfaceHeight[k] = f.ElevatedHeight[k] = 0;
                    f.CanopyCover[k] = 0;
                    f.CanopyHeight[k] = 0;
                }
            }

            void Layer(float[] hazard, float[] load, double? delta, double perScore)
            {
                if (delta is not { } d || d == 0 || double.IsNaN(d)) return;
                double before = hazard[k];
                var after = Clamp4(before + d);
                hazard[k] = (float)after;
                load[k] = (float)Rescale(load[k], before, after, perScore);
            }

            Layer(f.SurfaceHazard, f.SurfaceLoad, e.SurfaceHazardDelta, SurfacePerScore);
            Layer(f.NearSurfaceHazard, f.NearSurfaceLoad, e.NearSurfaceHazardDelta, NearSurfacePerScore);
            Layer(f.ElevatedHazard, f.ElevatedLoad, e.ElevatedHazardDelta, ElevatedPerScore);
            Layer(f.BarkHazard, f.BarkLoad, e.BarkHazardDelta, BarkPerScore);
            if (e.ElevatedHeight is { } h) f.ElevatedHeight[k] = (float)h;
            if (e.SetTimeSinceFire is { } t)
            {
                f.TimeSinceFire[k] = (float)t;
                f.LastFireKind[k] = (byte)FireHistoryKind.PrescribedBurn;
            }
        }

        return cells.Count;
    }

    /// <summary>The base map with all fuel edits applied, as a new map; the base itself without fuel edits; null if its arrays are unusable.</summary>
    public static FuelMap? FuelWithEdits(FuelMap baseMap, IEnumerable<ScenarioEdit> edits)
    {
        var fuelEdits = edits.OfType<FuelEdit>().ToList();
        if (baseMap.Type.Length != baseMap.Grid.Nx * baseMap.Grid.Ny) return null;
        if (fuelEdits.Count == 0) return baseMap;
        var f = CloneFuel(baseMap);
        foreach (var e in fuelEdits) ApplyFuelEdit(f, e);
        return f;
    }
}
