using Fs.Reference.Air;

namespace Fs.Reference.Coupled;

/// <summary>Which wind drives the fire (DESIGN.md section 4): the formulas already contain the draught a fire makes for itself.</summary>
public enum WindRule
{
    /// <summary>The wind of the run without fire.</summary>
    WithoutFire,

    /// <summary>All of the wind, but where the front runs at 0.8 of the head speed or more, the fire-made part along the front's normal is left out.</summary>
    AsApplication,

    /// <summary>All of the wind.</summary>
    All,
}

/// <summary>
/// One site and one fire, without any cell size: the levels of detail are made from it. Metres from the south-west corner of the site, z above the zero of the ground heights.
/// </summary>
public sealed record Case
{
    public required string Name { get; init; }

    /// <summary>Site where the fire may burn (m). The inner air box is <see cref="InnerMargin"/> wider on each side, the outer one <see cref="OuterMargin"/>.</summary>
    public required double Width { get; init; }
    public required double Height { get; init; }
    public required double InnerMargin { get; init; }
    public required double OuterMargin { get; init; }
    public required double AirTop { get; init; }

    /// <summary>Ground height. Beyond the site it must be defined too.</summary>
    public required Func<double, double, double> Ground { get; init; }

    /// <summary>Slope of the ground for the spread formulas (dz/dx, dz/dy).</summary>
    public required Func<double, double, (double X, double Y)> Slope { get; init; }

    public required Sounding Sounding { get; init; }

    /// <summary>Background wind at a height above the ground (m/s, towards east and north).</summary>
    public required Func<double, (double U, double V)> Wind { get; init; }

    /// <summary>Fuel at a place; null where nothing burns.</summary>
    public required Func<double, double, Fuel?> Fuel { get; init; }

    /// <summary>First burning area: negative inside, about the distance from its edge (m).</summary>
    public required Func<double, double, double> Ignition { get; init; }

    /// <summary>Air runs this long before the ignition (s).</summary>
    public required double SpinUp { get; init; }
    public required double Duration { get; init; }
    public double Roughness { get; init; } = 0.1;

    /// <summary>Height above the ground of the wind that is brought down to 10 m by the logarithmic law (application: 50 m, or 20 m above the trees).</summary>
    public double WindHeight { get; init; } = 50;

    /// <summary>Depth over which the heat of the fire is spread upward (application, from WRF-Fire: 50 m).</summary>
    public double HeatDepth { get; init; } = 50;

    /// <summary>Share of the heat that warms the air (application: 0.85).</summary>
    public double WarmShare { get; init; } = 0.85;

    /// <summary>Turbulence and drag of the air. Changed only in the study of DESIGN.md section 12.</summary>
    public double SmagorinskyConstant { get; init; } = 0.18;
    public bool WallLength { get; init; } = true;
    public bool GroundDrag { get; init; } = true;

    /// <summary>Middle of the first burning area: the winds of the history are read around it.</summary>
    public (double X, double Y) Centre { get; init; } = (350, 600);

    /// <summary>The wind that the fire makes is averaged between these two times after the ignition (s). Off unless a case sets them.</summary>
    public double WindFrom { get; init; } = double.PositiveInfinity;
    public double WindTo { get; init; } = double.PositiveInfinity;

    /// <summary>First level of detail of this case.</summary>
    public Level First { get; init; } = Cases.FirstLevel;

    public WindRule Rule { get; init; } = WindRule.AsApplication;

    /// <summary>The spread rates are distances along the ground, not on the map. The application takes them on the map.</summary>
    public bool RatesOnGround { get; init; }
}

/// <summary>Cell sizes and steps of one level of detail; every next level halves all of them.</summary>
public sealed record Level(int Number, double OuterCell, int Levels, double Lowest, double FireCell, double Step)
{
    public double InnerCell => OuterCell / 2;
    public Level Finer() => new(Number + 1, OuterCell / 2, Levels * 2, Lowest / 2, FireCell / 2, Step / 2);
}
