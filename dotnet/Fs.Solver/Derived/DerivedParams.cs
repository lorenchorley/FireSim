// The coefficients of the two derived fields. Each one has its source, or the word "chosen" when none was found.
// README.md in this folder has the same list with the ranges and with what a look must say.
namespace Fs.Solver.Derived;

/// <summary>Ash that falls (H13).</summary>
public static class AshParams
{
    /// <summary>Share of the burnt fuel that leaves as charred particles. Lynch, Clark and Stocks 2004: about 2 % of the fuel consumed in crown fires. (Scordo et al. 2026 used 5 to 7 % in their own terms.)</summary>
    public const double AirborneShare = 0.02;
    /// <summary>Density of a flake (kg/m³). Scordo et al. 2026: 150 to 300, best match 300.</summary>
    public const double FlakeDensity = 300;
    /// <summary>Smallest flake (m). Scordo et al. 2026 give 10 to 2000 µm; below 100 µm it stays in the smoke here (chosen).</summary>
    public const double DiameterMin = 100e-6;
    /// <summary>Largest flake (m). Scordo et al. 2026.</summary>
    public const double DiameterMax = 2000e-6;
    /// <summary>Size classes; equal mass in equal steps of the logarithm of the size (chosen).</summary>
    public const int SizeClasses = 8;
    /// <summary>Air density (kg/m³) and dynamic viscosity (Pa s) for the settling speed: dry air near 20 °C.</summary>
    public const double AirDensity = 1.2, AirViscosity = 1.8e-5;
    /// <summary>Side spread: 0.08 x (1 + 0.0001 x)^(-1/2) m, x the travel (m). Briggs 1973, open country, class D, 100 m to 10 km.</summary>
    public const double SigmaA = 0.08, SigmaB = 0.0001;
    /// <summary>Reach of the spread in standard deviations (chosen).</summary>
    public const double KernelReach = 2.5;
    /// <summary>Parcels per simulated minute, longest move of a parcel (s), most parcels in the air (chosen: cost).</summary>
    public const int ParcelsPerMinute = 24, MaxParcels = 4096;
    public const double MoveSeconds = 20;
}

/// <summary>The leaves of one kind of vegetation (H15).</summary>
/// <param name="MassPerArea">Dry mass per one-sided area (kg/m²).</param>
/// <param name="Water">Water per dry mass (kg/kg).</param>
/// <param name="Width">Width of a leaf along the wind (m).</param>
public readonly record struct LeafKind(double MassPerArea, double Water, double Width);

/// <summary>Leaves that dry before the front arrives (H15).</summary>
public static class LeafParams
{
    /// <summary>Flame temperature (K): AS 3959, as quoted by Sharples 2017. Tan et al. 2005 use 1200 K.</summary>
    public const double FlameTempK = 1090;
    /// <summary>Flame emissivity: Tan et al. 2005 (AS 3959).</summary>
    public const double FlameEmissivity = 0.95;
    /// <summary>Share of the radiation that passes the air. Chosen; the formula of Fuss and Hamins 2002 gives 0.79 to 0.83 between 20 and 60 m.</summary>
    public const double Transmissivity = 0.8;
    /// <summary>Leaf emissivity. Idso et al. 1969: 0.938 to 0.995 for 34 species.</summary>
    public const double LeafEmissivity = 0.96;
    /// <summary>Mean projection of a leaf turned at random (geometry).</summary>
    public const double Projection = 0.5;
    /// <summary>Gas temperature rise on the plume axis: K I^(2/3) / s. Van Wagner 1973: 11.6 with I in kcal/s/m, 4.47 with kW/m.</summary>
    public const double PlumeK = 4.47;
    /// <summary>Tilt of the plume: sin² A = b I / (b I + U³). Van Wagner 1973: 0.107 with kcal/s/m, 0.0256 with kW/m. The author calls it weak.</summary>
    public const double TiltB = 0.0256;
    /// <summary>Profile across a line plume: exp(-41 (r/s)²). Rouse, Yih and Humphreys 1952.</summary>
    public const double PlumeWidth = 41;
    /// <summary>Highest gas temperature rise (K), chosen: the flame temperature less the air.</summary>
    public const double MaxGasRise = 800;
    /// <summary>Laminar flat plate, Nu = 0.664 Re^(1/2) Pr^(1/3), with dry air at about 60 °C: h = 3.85 √(u/w) W m⁻² K⁻¹.</summary>
    public const double PlateH = 3.85;
    /// <summary>Lowest wind at a leaf (m/s), chosen.</summary>
    public const double MinLeafWind = 0.5;
    /// <summary>Boiling point of the leaf water (°C); the leaf holds it while it dries (Albini 1985, De Mestre et al. 1989).</summary>
    public const double Boil = 100;
    /// <summary>Heat to boil water off (J/kg), heat capacity of water and of dry leaf (J/kg/K; the dry leaf is chosen).</summary>
    public const double Latent = 2.257e6, WaterHeat = 4186, DryHeat = 1500;
    /// <summary>The leaves are worked out once in this time (s), in parts with one flame distance each. In a part the front moves at most <see cref="PartMetres"/>; there are at most <see cref="MostParts"/>. Chosen: in the fast tier an update each step cost more than 5 % of it.</summary>
    public const double UpdateSeconds = 30, PartMetres = 10;
    public const int MostParts = 12;
    /// <summary>Air temperature (°C) up to which the reach of a block holds; hotter cells are always worked out. Cost only, no effect on the result.</summary>
    public const float ReachAir = 45;
    /// <summary>Height of the leaves of a cell as a share of the height of the layer: trees, shrubs and grass (chosen).</summary>
    public const double TreeLevel = 0.7, LowLevel = 0.5;

    /// <summary>Eucalypts: mass per area from Schulze et al. 2006 (2 to 6 m²/kg, middle 4); water between the two thresholds of Nolan et al. 2016 (1.015 and 1.561). Width chosen.</summary>
    public static readonly LeafKind Forest = new(0.25, 1.2, 0.02);
    /// <summary>Chosen.</summary>
    public static readonly LeafKind Heath = new(0.2, 1.0, 0.005);
    /// <summary>Chosen.</summary>
    public static readonly LeafKind Pine = new(0.25, 1.0, 0.002);
    /// <summary>Chosen; the green part of the grass only.</summary>
    public static readonly LeafKind Grass = new(0.06, 1.0, 0.005);
}

/// <summary>Which derived fields a run computes. All off unless a look or a test asks for them.</summary>
public sealed class DerivedOptions
{
    public bool Ash { get; set; }
    public bool LeafDrying { get; set; }
    /// <summary>Simulated time (s) between two updates of the leaves; 0: each step, which only a test needs.</summary>
    public double LeafUpdateSeconds { get; set; } = LeafParams.UpdateSeconds;
}
