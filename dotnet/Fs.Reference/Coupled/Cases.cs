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

    /// <summary>Grass fire from a circle (60 m radius unless another is given), 1.2 km site, on flat ground or towards a hill of 100 m. The margins hold the strips of the first level.</summary>
    public static Case GrassFire(bool hill, double minutes = 4, double radius = 60)
    {
        const double wind10 = 4, z0 = 0.1, moisture = 8;
        // hill: a bell of 100 m, half width 400 m, east of the ignition
        double Ground(double x, double y) => hill ? 100 / (1 + ((x - 850) * (x - 850) + (y - 600) * (y - 600)) / 160_000) : 0;
        var fuel = Grass(moisture);
        return new()
        {
            Name = (hill ? "grass-hill" : "grass-flat") + (radius == 60 ? "" : $"-{radius:F0}"), Width = 1200, Height = 1200, InnerMargin = 1200, OuterMargin = 2400, AirTop = 2400,
            Ground = Ground, Slope = (x, y) => ((Ground(x + 5, y) - Ground(x - 5, y)) / 10, (Ground(x, y + 5) - Ground(x, y - 5)) / 10),
            Sounding = new LayeredSounding([0, 1000, 3000], [303, 303.5, 311]),
            Wind = z => (wind10 * Math.Log((Math.Min(z, 500) + z0) / z0) / Math.Log((10 + z0) / z0), 0),
            Fuel = (_, _) => fuel, Ignition = (x, y) => Math.Sqrt((x - 350) * (x - 350) + (y - 600) * (y - 600)) - radius,
            SpinUp = 120, Duration = 60 * minutes, Roughness = z0,
        };
    }

    /// <summary>grass-flat on a smaller site with margins (m) that hold the strips of smaller cells only: for inner cells of 12.5 m. The fire starts at (150, 200).</summary>
    public static Case Small(double innerMargin, double minutes = 1) => GrassFire(false, minutes) with
    {
        Name = "grass-small", Width = 400, Height = 400, InnerMargin = innerMargin, OuterMargin = 2 * innerMargin, SpinUp = 20, Centre = (150, 200),
        Ignition = (x, y) => Math.Sqrt((x - 150) * (x - 150) + (y - 200) * (y - 200)) - 60,
    };

    /// <summary>Heath of the application's table.</summary>
    public static Fuel Heath(double moisture)
    {
        var c = Catalogue.ResolveClass(Catalogue.GenericClassOf(FuelType.Heath)); var p = FuelMapExt.MakeCellFuelParams();
        p.Type = c.Id; p.FuelClass = c.ClassId; p.Family = c.Family; p.MoistureFamily = c.MoistureFamily;
        p.SurfaceLoad = c.Surface.Load; p.NearSurfaceLoad = c.NearSurface.Load; p.ElevatedLoad = c.Elevated.Load; p.HNs = c.NearSurfaceHeight; p.HEl = c.ElevatedHeight; p.Wrf = c.Wrf;
        p.TauF = c.FlameResidence; p.Receptivity = c.Receptivity;
        return new(p, moisture, 1, 10);
    }

    /// <summary>10 m wind of <see cref="HeathCalm"/> (m/s).</summary>
    public const double CalmWind = 2;

    /// <summary>Heath fire from a circle of 60 m radius in a weak wind, flat ground: the wind that the fire makes matters (DESIGN.md section 11). The air is evenly mixed up to 1500 m, as the application takes it
    /// by day when no sounding is given, and gets 3.3 K warmer for each km above.</summary>
    public static Case HeathCalm()
    {
        const double z0 = 0.1; var fuel = Heath(8);
        return new()
        {
            Name = "heath-calm", Width = 800, Height = 800, InnerMargin = 1200, OuterMargin = 2400, AirTop = 3000, First = new(1, 200, 20, 60, 5, 2),
            Ground = (_, _) => 0, Slope = (_, _) => (0, 0), Sounding = new LayeredSounding([0, 1500, 3000], [303, 303, 307.95]),
            Wind = z => (CalmWind * Math.Log((Math.Min(z, 500) + z0) / z0) / Math.Log((10 + z0) / z0), 0),
            Fuel = (_, _) => fuel, Ignition = (x, y) => Math.Sqrt((x - 300) * (x - 300) + (y - 400) * (y - 400)) - 60, Centre = (300, 400),
            SpinUp = 120, Duration = 390, WindFrom = 180, WindTo = 360, Roughness = z0,
        };
    }

    public static Case ByName(string name) => name switch
    {
        "grass-flat" => GrassFire(false),
        "grass-hill" => GrassFire(true),
        "heath-calm" => HeathCalm(),
        "grass-wide" => GrassFire(false, 4, 240),
        _ => throw new ArgumentException($"no case named {name}: grass-flat, grass-hill, grass-wide, heath-calm"),
    };

    /// <summary>First level for these small cases: 200 m and 100 m in the air, 5 m for the fire, 2 s. The air is coarse so that three levels run in about an hour; fire cells cost little,
    /// and with 20 m they set the error of the arrival times (command arrival).</summary>
    public static readonly Level FirstLevel = new(1, 200, 16, 60, 5, 2);
}
