// src/fire/models/afdrsMoisture.ts: the AFDRS moisture provider the fire models call.
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Fire.Models;

public delegate double AfdrsMoistureFn(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain);

public static class AfdrsMoisture
{
    static AfdrsMoistureFn provider = Afdrs.AfdrsMoisture;

    /// <summary>Substitute the M_A function used by the AFDRS index, or restore the fuel/moisture one with null.</summary>
    public static void SetAfdrsMoistureProvider(AfdrsMoistureFn? fn) => provider = fn ?? Afdrs.AfdrsMoisture;

    public static double AfdrsMoistureFor(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain) =>
        provider(family, tC, rh, lmstHour, month, cloudFrac, rain48, hoursSinceRain);
}
