// src/fire/models/behaviour.ts: the fire behaviour of one input by model.
// In this class VestaMk2, Heath and Pine are methods: write Models.VestaMk2 to reach the class of the same name.
namespace Fs.Solver.Fire.Models;

public sealed class DefaultWeatherInput
{
    public required double U10Ms { get; set; }
    public required double MPct { get; set; }
    public required double Df { get; set; }
    public double? TC { get; set; }
    public double? Rh { get; set; }
    public double? Curing { get; set; }
}

public static class Behaviour
{
    public static CellFuelParams CellParamsFromInput(FireBehaviourInput input, FuelFamily? familyOverride = null) => throw new NotImplementedException();
    public static double AvailabilityFor(FireBehaviourInput input, CellFuelParams p) => throw new NotImplementedException();
    public static FireBehaviourOutput FireBehaviour(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => throw new NotImplementedException();
    public static FireBehaviourOutput VestaMk2(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => throw new NotImplementedException();
    public static FireBehaviourOutput Grassland(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => throw new NotImplementedException();
    public static FireBehaviourOutput Heath(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => throw new NotImplementedException();
    public static FireBehaviourOutput Pine(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => throw new NotImplementedException();
    public static (double Refit, double V1, double Ratio, bool ShowSpread) HeathModelSpread(FireBehaviourInput input) => throw new NotImplementedException();
    public static FireBehaviourOutput Vesta2012Behaviour(FireBehaviourInput input) => throw new NotImplementedException();
    public static FireBehaviourOutput McArthurMk5Behaviour(FireBehaviourInput input) => throw new NotImplementedException();
    public static double VestaFlameHeight(double rosMh, double hElM) => throw new NotImplementedException();
    public static FireBehaviourInput DefaultBehaviourInput(FuelType type, DefaultWeatherInput weather) => throw new NotImplementedException();
}
