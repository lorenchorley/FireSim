using Fs.Reference.Air;
using Fs.Solver.Core;
using Fs.Solver.Fuel;

namespace Fs.Reference.Coupled;

/// <summary>Small made-up cases for the checks and the command line. The fuel is the application's own grassland class; the site and the weather are chosen, not measured.</summary>
public static class Cases
{
    /// <summary>Grassland of the application's table, fully cured.</summary>
    public static Fuel Grass(double moisture)
    {
        var c = Catalogue.ResolveClass(Catalogue.GenericClassOf(FuelType.Grassland)); var p = FuelMapExt.MakeCellFuelParams();
        p.Type = c.Id; p.FuelClass = c.ClassId; p.Family = c.Family; p.MoistureFamily = c.MoistureFamily;
        p.SurfaceLoad = c.Surface.Load; p.NearSurfaceLoad = c.NearSurface.Load; p.HNs = c.NearSurfaceHeight; p.Wrf = c.Wrf; p.GrassWaf = c.GrassWaf ?? 1;
        p.GrassState = c.GrassStateFixed ?? FuelMapExt.GrassStateFromLoad(p.SurfaceLoad + p.NearSurfaceLoad);
        p.Curing = 100; p.TauF = c.FlameResidence; p.Receptivity = c.Receptivity;
        return new(p, moisture, 1, 10);
    }

    /// <summary>Grass fire from a circle of 40 m, 1.6 km site, on flat ground or on the flank of a hill of 100 m.</summary>
    public static Case GrassFire(bool hill, double minutes = 6)
    {
        const double wind10 = 4, z0 = 0.1, moisture = 8;
        // hill: a bell of 100 m, half width 400 m, east of the ignition
        double Ground(double x, double y) => hill ? 100 / (1 + ((x - 1100) * (x - 1100) + (y - 800) * (y - 800)) / 160_000) : 0;
        var fuel = Grass(moisture);
        return new()
        {
            Name = hill ? "grass-hill" : "grass-flat", Width = 1600, Height = 1600, InnerMargin = 800, OuterMargin = 1600, AirTop = 2400,
            Ground = Ground, Slope = (x, y) => ((Ground(x + 5, y) - Ground(x - 5, y)) / 10, (Ground(x, y + 5) - Ground(x, y - 5)) / 10),
            Sounding = new LayeredSounding([0, 1000, 3000], [303, 303.5, 311]),
            Wind = z => (wind10 * Math.Log((Math.Min(z, 500) + z0) / z0) / Math.Log((10 + z0) / z0), 0),
            Fuel = (_, _) => fuel, Ignition = (x, y) => Math.Sqrt((x - 500) * (x - 500) + (y - 800) * (y - 800)) - 40,
            SpinUp = 240, Duration = 60 * minutes, Roughness = z0,
        };
    }

    public static Case ByName(string name) => name switch
    {
        "grass-flat" => GrassFire(false),
        "grass-hill" => GrassFire(true),
        _ => throw new ArgumentException($"no case named {name}: grass-flat, grass-hill"),
    };

    /// <summary>First level for these small cases: 100 m and 50 m in the air, 10 m for the fire, 2 s.</summary>
    public static readonly Level FirstLevel = new(1, 100, 24, 40, 10, 2);
}
