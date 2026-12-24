namespace Fs.Reference.Air;

/// <summary>Physical constants. The same values as the application (src/core/physics.ts), so that a difference between the two is never a constant.</summary>
public static class Physics
{
    public const double G = 9.81;
    public const double Cp = 1005;
    public const double Rd = 287.0;
    public const double Cv = Cp - Rd;
    public const double Gamma = Cp / Cv;
    public const double P0 = 1e5;
    public const double Karman = 0.4;
}
