// src/fire/models/behaviour.ts: the fire behaviour of one input by model.
// In this class VestaMk2, Heath and Pine are methods: write Models.VestaMk2 to reach the class of the same name.
using Fs.Solver.Fuel.Moisture;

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
    static string ModelName(FuelFamily family) => family switch
    {
        FuelFamily.Vesta2 => "Vesta Mk2",
        FuelFamily.Grass => "CSIRO grassland",
        FuelFamily.Heath => "AFDRS heath",
        FuelFamily.Pine => "AFDRS pine",
        _ => "none",
    };

    /// <summary>The CellFuelParams of an object-API input (optionally forcing a model family).</summary>
    public static CellFuelParams CellParamsFromInput(FireBehaviourInput input, FuelFamily? familyOverride = null)
    {
        FuelType type = input.FuelType;
        int cls = input.FuelClass ?? (int)type;
        ModelFuelRow row = FuelRef.FuelRow(type);
        ModelClassOverrides? ov = FuelRef.ClassOverrides(cls);
        FuelFamily family = familyOverride ?? ov?.Family ?? row.Family;
        MoistureFamily moistureFamily = familyOverride == FuelFamily.Pine ? MoistureFamily.Pine : ov?.MoistureFamily ?? row.MoistureFamily;
        double? s = input.SurfaceLoad;
        double? ns = input.NearSurfaceLoad;
        double? el = input.ElevatedLoad;
        double scale = 1;
        if (s == null && ns == null && el == null)
        {
            double tot = row.S + row.Ns + row.El;
            if (tot > 0 && double.IsFinite(input.FineFuelLoad) && input.FineFuelLoad >= 0) scale = input.FineFuelLoad / tot;
            s = row.S * scale;
            ns = row.Ns * scale;
            el = row.El * scale;
        }
        else
        {
            s ??= row.S;
            ns ??= row.Ns;
            el ??= row.El;
        }
        double cover = double.IsFinite(input.CanopyCover) ? input.CanopyCover : row.Cover;
        double hO = double.IsFinite(input.CanopyHeight) ? input.CanopyHeight : row.HO;
        bool wet = input.WetForest ?? moistureFamily == MoistureFamily.WetForest;
        return new CellFuelParams
        {
            Type = type, FuelClass = cls, Family = family,
            MoistureFamily = family != FuelFamily.Vesta2 ? moistureFamily : wet ? MoistureFamily.WetForest : moistureFamily == MoistureFamily.WetForest ? MoistureFamily.Forest : moistureFamily,
            SurfaceLoad = s.Value, NearSurfaceLoad = ns.Value, ElevatedLoad = el.Value, BarkLoad = input.BarkLoad ?? row.Bark * scale, CanopyLoad = input.CanopyLoad ?? row.Canopy,
            FhsS = input.SurfaceHazard, FhsNs = input.NearSurfaceHazard, FhsEl = input.ElevatedHazard, BarkHazard = input.BarkHazard,
            HNs = input.NearSurfaceHeight, HEl = input.ElevatedHeight, HO = hO, HOEff = input.CanopyHeightEff ?? row.HO, Cover = cover, Lai = row.Lai,
            Wrf = input.Wrf ?? ov?.Wrf ?? row.Wrf,
            GrassState = input.GrassState ?? ov?.GrassState ?? row.GrassState ?? Grass.GrassStateFromLoad(s.Value + ns.Value),
            GrassWaf = FuelRef.GrassWafFor(type, cover), Curing = input.Curing, UnderWoodland = input.UnderWoodland ?? false, WetSubmodel = wet,
            Spotting = ov?.Spotting ?? row.Spotting, BarkClass = row.BarkClass, TauF = row.TauF, Receptivity = row.Receptivity, CRef = row.CRef,
            FaBlendW = 0, MoistureOffset = 0, Flags = 0, TimeSinceFire = double.NaN,
        };
    }

    /// <summary>Fuel availability of an object-API input (spec 5.9 without the topographic blend).</summary>
    public static double AvailabilityFor(FireBehaviourInput input, CellFuelParams p)
    {
        if (input.FuelAvailability is { } given) return given;
        double kbdi = input.Kbdi ?? FireModelParams.Availability.DefaultKbdi;
        if (p.Family == FuelFamily.Pine) return Availability.FuelAvailabilityWet(input.DroughtFactor, kbdi, p.Wrf);
        if (p.Family == FuelFamily.Vesta2)
            return p.MoistureFamily == MoistureFamily.WetForest ? Availability.FuelAvailabilityWet(input.DroughtFactor, kbdi, p.Wrf) : Availability.FuelAvailabilityMk2(input.DroughtFactor);
        return 1;
    }

    // Run fn with temporary model switches (restored afterwards).
    static T WithOptions<T>(FireModelOptionsPatch? opts, Func<T> fn)
    {
        if (opts == null) return fn();
        FireModelOptions saved = FireModelOptions.GetFireModelOptions().Copy();
        FireModelOptions.SetFireModelOptions(opts);
        try
        {
            return fn();
        }
        finally
        {
            FireModelOptions.SetFireModelOptions(new FireModelOptionsPatch
            {
                Mk2Mixing = saved.Mk2Mixing, HeathModel = saved.HeathModel, EatenOutLowWind = saved.EatenOutLowWind, FbiTables = saved.FbiTables,
            });
        }
    }

    static SpreadFactors ZeroFactors() => new() { Base = 0, Wind = 1, Moisture = 1, Fuel = 1, Slope = 1, Terrain = 1, Direction = 1, FireWindShare = 0 };

    static FireBehaviourOutput Evaluate(FireBehaviourInput input, FuelFamily? familyOverride)
    {
        CellFuelParams p = CellParamsFromInput(input, familyOverride);
        FuelFamily family = p.Family;
        if (family == FuelFamily.None)
        {
            return new FireBehaviourOutput
            {
                RosHead = 0, RosBack = 0, RosFlank = 0, LengthBreadth = 1, FuelConsumed = 0, Intensity = 0, FlameHeight = 0, Phase = 0, SpottingDistance = 0,
                Factors = ZeroFactors(), Model = ModelName(FuelFamily.None), Ros0 = 0, FuelAvailability = 0, Fbi = 0,
                Rating = Wire<FireDangerRatingName>.Name(Fbi.RatingFromFbi(0)), Validated = true,
            };
        }
        double u10 = 3.6 * (input.WindSpeed10 > 0 ? input.WindSpeed10 : 0);
        double m = input.DeadFuelMoisture;
        double df = input.DroughtFactor;
        double fa = AvailabilityFor(input, p);
        HeadKernelOut k = Kernel.CreateHeadKernelOut();
        Kernel.HeadRosKernel(p, u10, m, fa, k, df);

        double theta = input.SlopeDeg ?? 0;
        double sf = Common.SlopeFactor(theta);
        double rH = k.Rw * sf;
        bool capped = false;
        if ((family == FuelFamily.Vesta2 || family == FuelFamily.Pine) && rH > FireModelParams.ForestCapMh)
        {
            rH = FireModelParams.ForestCapMh;
            capped = true;
        }
        double lb = Shape.LengthToBreadth(family, u10);
        EllipseCoeffs e = Shape.EllipseCoefficients(lb, Shape.CreateEllipseCoeffs());
        double rB = Math.Min(rH, Math.Max(e.Cb * k.Rw, k.R0) * Common.SlopeFactor(-theta));
        double rF = e.H * k.Rw;

        IntensityOut it = Kernel.CreateIntensityOut();
        Kernel.IntensityKernel(p, rH, k.Fa, it, df, k.Rw > 0 ? k.RSurf / k.Rw : 1);
        double spotting = p.Spotting ? Spotting.SpottingEnvelope(rH, u10, p.FhsS) : 0;

        ReferenceFactorsOut rf = Factors.ReferenceFactors(p, u10, m, fa, Factors.CreateReferenceFactorsOut(), df);
        double product = rf.Base * 3600 * rf.Wind * rf.Fuel * rf.Moisture * sf;
        var factors = new SpreadFactors
        {
            Base = rf.Base, Wind = rf.Wind, Moisture = rf.Moisture, Fuel = rf.Fuel, Slope = sf,
            Terrain = product > 0 ? rH / product : 1, Direction = 1, FireWindShare = 0,
        };

        FbiTableId? tableId = Fbi.FbiTableFor(p.Type, p.FuelClass, family);
        FbiTable? table = tableId is { } id ? Fbi.FbiTables(FireModelOptions.GetFireModelOptions().FbiTables)[id] : null;
        double fbi = table != null ? Fbi.FbiFromMetric(table.Metric == FbiMetric.Ros ? rH : it.Intensity, table) : 0;

        bool c1Bad = (family == FuelFamily.Pine || p.MoistureFamily == MoistureFamily.WetForest) && input.FuelAvailability == null && Common.WetC1OutOfDomain(p.Wrf);
        bool validated = k.Valid == 1 && theta <= FireModelParams.Slope.ValidMaxDeg && theta >= FireModelParams.Slope.ValidMinDeg && !Common.SlopeFactorCapped(theta) && !capped && !c1Bad;

        double? moistureFactor = family == FuelFamily.Vesta2 || family == FuelFamily.Pine
            ? Models.VestaMk2.Mk2PhiM(m)
            : family == FuelFamily.Grass ? Grass.GrassPhiM(m, u10) : null;
        string heathName = FireModelOptions.GetFireModelOptions().HeathModel == HeathModel.V1 ? "AFDRS heath (FBI-TG v1.0)" : "AFDRS heath (2024 refit)";
        var result = new FireBehaviourOutput
        {
            RosHead = rH / 3600,
            RosBack = rB / 3600,
            RosFlank = rF / 3600,
            LengthBreadth = lb,
            FuelConsumed = it.W,
            Intensity = it.Intensity,
            FlameHeight = it.FlameHeight,
            Phase = k.Phase,
            SpottingDistance = spotting,
            Factors = factors,
            Model = family == FuelFamily.Heath ? heathName : ModelName(family),
            Ros0 = k.R0 / 3600,
            FuelAvailability = k.Fa,
            Fbi = fbi,
            Rating = Wire<FireDangerRatingName>.Name(Fbi.RatingFromFbi(fbi)),
            Validated = validated,
        };
        if (family == FuelFamily.Vesta2 || family == FuelFamily.Pine)
        {
            result.P2 = k.P2;
            result.P3 = k.P3;
        }
        if (moistureFactor != null) result.MoistureFactor = moistureFactor;
        return result;
    }

    /// <summary>Dispatch on the class family (spec 6.1). <paramref name="opts"/> temporarily overrides the model switches.</summary>
    public static FireBehaviourOutput FireBehaviour(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => WithOptions(opts, () => Evaluate(input, null));

    /// <summary>Vesta Mk2 for any fuel input (forest family forced).</summary>
    public static FireBehaviourOutput VestaMk2(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => WithOptions(opts, () => Evaluate(input, FuelFamily.Vesta2));

    /// <summary>CSIRO grassland for any fuel input (grass family forced).</summary>
    public static FireBehaviourOutput Grassland(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => WithOptions(opts, () => Evaluate(input, FuelFamily.Grass));

    /// <summary>Heath (2024 refit by default; HeathModel V1 for FBI-TG v1.0), heath family forced.</summary>
    public static FireBehaviourOutput Heath(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => WithOptions(opts, () => Evaluate(input, FuelFamily.Heath));

    /// <summary>Pine plantation model (pine family forced).</summary>
    public static FireBehaviourOutput Pine(FireBehaviourInput input, FireModelOptionsPatch? opts = null) => WithOptions(opts, () => Evaluate(input, FuelFamily.Pine));

    /// <summary>Both heath forms and whether the screen should show the "model spread" note (spec 6.6).</summary>
    public static (double Refit, double V1, double Ratio, bool ShowSpread) HeathModelSpread(FireBehaviourInput input)
    {
        double waf = Models.Heath.HeathWaf(input.UnderWoodland ?? false);
        double u10 = 3.6 * input.WindSpeed10;
        double refit = Models.Heath.HeathRefitRos(u10, input.DeadFuelMoisture, input.ElevatedHeight, waf) / 3600;
        double v1 = Models.Heath.HeathV1Ros(u10, input.DeadFuelMoisture, input.ElevatedHeight, waf) / 3600;
        double hi = Math.Max(refit, v1);
        double ratio = hi > 0 ? Math.Min(refit, v1) / hi : 1;
        return (refit, v1, ratio, hi > 0 && 1 - ratio > FireModelParams.Heath.SpreadNoteFraction);
    }

    /// <summary>
    /// Vesta 2012 comparison model (spec 6.3): AFDRS availability unless FuelAvailability is given, forest LB,
    /// intensity gating with the flame height of spec 6.2.
    /// </summary>
    public static FireBehaviourOutput Vesta2012Behaviour(FireBehaviourInput input)
    {
        CellFuelParams p = CellParamsFromInput(input, FuelFamily.Vesta2);
        double u10 = 3.6 * input.WindSpeed10;
        double kbdi = input.Kbdi ?? FireModelParams.Availability.DefaultKbdi;
        double fa = input.FuelAvailability ?? Common.FuelAvailabilityAfdrs(input.DroughtFactor, p.MoistureFamily == MoistureFamily.WetForest, kbdi, p.Wrf);
        double flat = Vesta2012.Vesta2012Ros(u10, p.FhsS, p.FhsNs, 100 * p.HNs, input.DeadFuelMoisture, fa, p.Wrf);
        double r0 = Vesta2012.Vesta2012R0(0, p.FhsS, p.FhsNs, 100 * p.HNs, fa, p.Wrf) * Vesta2012.Vesta2012PhiM(input.DeadFuelMoisture);
        double theta = input.SlopeDeg ?? 0;
        double sf = Common.SlopeFactor(theta);
        double rH = Math.Min(flat * sf, FireModelParams.ForestCapMh);
        double lb = Shape.LbForest(u10);
        EllipseCoeffs e = Shape.EllipseCoefficients(lb, Shape.CreateEllipseCoeffs());
        IntensityOut it = Kernel.CreateIntensityOut();
        Kernel.IntensityKernel(p, rH, fa, it);
        return new FireBehaviourOutput
        {
            RosHead = rH / 3600, RosBack = Math.Min(rH, Math.Max(e.Cb * flat, r0) * Common.SlopeFactor(-theta)) / 3600, RosFlank = (e.H * flat) / 3600,
            LengthBreadth = lb, FuelConsumed = it.W, Intensity = it.Intensity, FlameHeight = it.FlameHeight, Phase = 0,
            SpottingDistance = p.Spotting ? Spotting.SpottingEnvelope(rH, u10, p.FhsS) : 0,
            Factors = new SpreadFactors { Base = r0 / 3600, Wind = r0 > 0 ? flat / r0 : 1, Moisture = 1, Fuel = 1, Slope = sf, Terrain = flat * sf > 0 ? rH / (flat * sf) : 1 },
            Model = "Vesta 2012", Ros0 = r0 / 3600, FuelAvailability = fa, Validated = flat * sf <= FireModelParams.ForestCapMh,
        };
    }

    /// <summary>
    /// McArthur Mk5 comparison model (spec 6.4): FFDI from T/RH/U10/DF, R = 0.0012 FFDI W km/h with W = FineFuelLoad,
    /// the workbook intensity, slope via SF.
    /// </summary>
    public static FireBehaviourOutput McArthurMk5Behaviour(FireBehaviourInput input)
    {
        double u10 = 3.6 * input.WindSpeed10;
        double f = Mcarthur.Ffdi(input.Temperature, input.RelativeHumidity, u10, input.DroughtFactor);
        double w = input.FineFuelLoad;
        Mk5Result r = Mcarthur.Mk5(f, w);
        double r0 = Mcarthur.Mk5(Mcarthur.Ffdi(input.Temperature, input.RelativeHumidity, 0, input.DroughtFactor), w).RosMh;
        double theta = input.SlopeDeg ?? 0;
        double sf = Common.SlopeFactor(theta);
        double rH = r.RosMh * sf;
        double lb = Shape.LbForest(u10);
        EllipseCoeffs e = Shape.EllipseCoefficients(lb, Shape.CreateEllipseCoeffs());
        double wc = w * Math.Min(1, input.DroughtFactor / 10);
        return new FireBehaviourOutput
        {
            RosHead = rH / 3600, RosBack = Math.Min(rH, Math.Max(e.Cb * r.RosMh, 0) * Common.SlopeFactor(-theta)) / 3600, RosFlank = (e.H * r.RosMh) / 3600,
            LengthBreadth = lb, FuelConsumed = wc, Intensity = Common.Byram * wc * rH, FlameHeight = r.FlameHeight, Phase = 0, SpottingDistance = 1000 * r.SpottingKm,
            Factors = new SpreadFactors { Base = r0 / 3600, Wind = r0 > 0 ? r.RosMh / r0 : 1, Moisture = 1, Fuel = 1, Slope = sf, Terrain = 1 },
            Model = "McArthur Mk5", Ros0 = r0 / 3600, Validated = true,
        };
    }

    /// <summary>Vesta flame height (ROS m/h, H_el m).</summary>
    public static double VestaFlameHeight(double rosMh, double hElM) => Common.FlameHeightVesta(rosMh, hElM);

    /// <summary>Default FireBehaviourInput for a fuel type at its steady state (tests, previews).</summary>
    public static FireBehaviourInput DefaultBehaviourInput(FuelType type, DefaultWeatherInput weather)
    {
        ModelFuelRow r = FuelRef.FuelRow(type);
        return new FireBehaviourInput
        {
            FuelType = type, SurfaceHazard = r.FhsS, NearSurfaceHazard = r.FhsNs, NearSurfaceHeight = r.HNs, ElevatedHazard = r.FhsEl, ElevatedHeight = r.HEl,
            BarkHazard = 0, FineFuelLoad = r.S + r.Ns + r.El, DeadFuelMoisture = weather.MPct, WindSpeed10 = weather.U10Ms, DroughtFactor = weather.Df,
            Curing = weather.Curing ?? 100, Temperature = weather.TC ?? 30, RelativeHumidity = weather.Rh ?? 20, CanopyCover = r.Cover, CanopyHeight = r.HO,
            SurfaceLoad = r.S, NearSurfaceLoad = r.Ns, ElevatedLoad = r.El, BarkLoad = r.Bark, CanopyLoad = r.Canopy, Wrf = r.Wrf,
        };
    }
}
