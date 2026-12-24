// src/fuel/moisture/model.ts: the dead fuel moisture of every cell through time.
using System.Globalization;
using System.Numerics;
using System.Runtime.Intrinsics;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel.Moisture;

using Terrain = Fs.Solver.Core.Terrain;
using AfdrsEq = Fs.Solver.Fuel.Moisture.Afdrs;
using AvailabilityEq = Fs.Solver.Fuel.Moisture.Availability;

public sealed class MoistureBreakdown
{
    public required MoistureFamily Family { get; set; }
    public required double M { get; set; }
    public required double MA { get; set; }
    public required double Anomaly { get; set; }
    public required double MLag { get; set; }
    public required double Lag { get; set; }
    public required double RainMemory { get; set; }
    public required double Dew { get; set; }
    public required double Offset { get; set; }
    public required double AirT { get; set; }
    public required double AirRH { get; set; }
    public required double FuelTemp { get; set; }
    public required double HoursSinceRainEff { get; set; }
}

public sealed class RainEvent
{
    public required double T { get; set; }
    public required double Mm { get; set; }
}

public sealed class MoistureCheckpoint
{
    /// <summary>Always 1.</summary>
    public required int V { get; set; }
    public required float[] MLag { get; set; }
    public required float[] LDew { get; set; }
    public required float[] HE { get; set; }
    public required float[] Field { get; set; }
    public required float[] Afdrs { get; set; }
    public required float[] Anomaly { get; set; }
    public required float[] FuelTemp { get; set; }
    public required float[] AirT { get; set; }
    public required float[] AirRH { get; set; }
    public required float[] Availability { get; set; }
    public required RainEvent[] Rain { get; set; }
    public required double TLastRain { get; set; }
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public required double LastTime { get; set; }
    public required bool Initialised { get; set; }
    public required (double DT, double DTd) AirOffset { get; set; }
    public required double ZS { get; set; }
}

public sealed class MoistureModel
{
    const double HourMs = 3.6e6;
    /// <summary>Height above the valley used for units that never sit in the cold pool (LUT keys).</summary>
    const double NoPool = 1e9;
    /// <summary>Cap of the effective hours-since-rain clock (h).</summary>
    const double HeCap = 1000;
    /// <summary>LAI grid of the per-step canopy beam-transmission table (LAI 0-10 in 0.01 steps).</summary>
    const double LaiInv = 100;
    const int LaiN = 10 * 100 + 2;
    const double LaiTop = LaiN - 2;

    /// <summary>A set of moisture units (fire-grid cells, or spin-up LUT keys): static parameters, state and outputs.</summary>
    internal sealed class UnitSet
    {
        public readonly int N;
        public readonly byte[] Fam;
        public readonly float[] Z, Hav, Cover, Lai, LaiRef, CRef, Wrf;
        /// <summary>1 / (uFDivisor WRF): litter wind u_f = U10 * UFac.</summary>
        public readonly float[] UFac;
        public readonly float[] TauD, TauDRef, SC, Gully, Offset, MLag, LDew, HE, Field, Afdrs, Anomaly, FuelTemp, AirT, AirRH;

        public UnitSet(int n)
        {
            N = n;
            Fam = new byte[n];
            Z = new float[n];
            Hav = new float[n];
            Cover = new float[n];
            Lai = new float[n];
            LaiRef = new float[n];
            CRef = new float[n];
            Wrf = new float[n];
            UFac = new float[n];
            TauD = new float[n];
            TauDRef = new float[n];
            SC = new float[n];
            Gully = new float[n];
            Offset = new float[n];
            MLag = new float[n];
            LDew = new float[n];
            HE = new float[n];
            Field = new float[n];
            Afdrs = new float[n];
            Anomaly = new float[n];
            FuelTemp = new float[n];
            AirT = new float[n];
            AirRH = new float[n];
        }
    }

    /// <summary>Domain forcing of one kernel step.</summary>
    internal sealed class StepForcing
    {
        public required double DtS;
        public required bool Init;
        public required double TS;
        public required double TdS;
        public required double ZS;
        public required double Lapse;
        public required double DTheta;
        public required double HInv;
        public required double SunElev;
        public required double CloudFrac;
        public required int Period;
        public required bool AfdrsNight;
        public required double Mc2;
        public required double P48;
        public required double StepRain;
        public required double Damp;
        public required double GullyFade;
        public required bool AnomalyOn;
        public double DirectRef;
        public double DiffuseRef;
        public float[]? Direct;
        public float[]? Total;
        public float[]? U10;
        public required double U10Scalar;
        public float[]? AirT;
        public byte[]? Burnt;
    }

    /// <summary>Dead fine (surface litter) moisture M (%) used for spread.</summary>
    public float[] Field => cells.Field;
    /// <summary>AFDRS-equivalent value M_A (%).</summary>
    public float[] Afdrs => cells.Afdrs;
    /// <summary>Physical anomaly A (pp) added to M_A.</summary>
    public float[] Anomaly => cells.Anomaly;
    /// <summary>Fuel-surface temperature T_f (°C).</summary>
    public float[] FuelTemp => cells.FuelTemp;
    /// <summary>Cell air temperature (°C) and relative humidity (%).</summary>
    public float[] AirT => cells.AirT;
    public float[] AirRH => cells.AirRH;
    /// <summary>Fuel availability FA per cell.</summary>
    public float[] Availability { get; }
    /// <summary>Start-up notes (calibration hook, missing inputs).</summary>
    public List<string> Warnings { get; } = [];
    public MoistureParams Params { get; }

    readonly Terrain terrain;
    readonly FuelMap fuel;
    readonly TerrainDerived derived;
    readonly MoistureCellResolver resolve;
    readonly UnitSet cells;
    readonly MoistureFamily[] moistureFamilies;
    readonly float[] faBlend;
    readonly double relief;
    readonly double medianZ;
    /// <summary>Mean elevation (m): the altitude of the clear-sky irradiance inside terrain insolation().</summary>
    readonly double meanZ;
    readonly double kRef;
    double zS;
    List<RainEvent> rain = [];
    double tLastRain = double.NegativeInfinity;
    double kbdi = 60;
    double df = 7;
    double lastTime = double.NaN;
    bool initialised;
    double airOffsetT;
    double airOffsetTd;
    readonly float[] zeroRad;
    /// <summary>Per-step table e^(-0.4 LAI / sin h) over LAI (beam transmission of the canopy foliage).</summary>
    readonly double[] beamTab = new double[LaiN];
    /// <summary>Mean dry-forest reference column (calibration hook), resolved lazily; unset until then.</summary>
    (double CRef, double Wrf, double Lai)? forestRef;
    bool forestRefSet;

    /// <param name="terrain">fire-grid terrain (the fuel map has the same grid)</param>
    /// <param name="fuel">fire-grid fuel map</param>
    /// <param name="derived"><c>terrainDerived(terrain)</c></param>
    /// <param name="opts">overrides of MOISTURE_PARAMS</param>
    /// <param name="resolve">per-cell parameters (default <c>fuelParamsAt</c>)</param>
    public MoistureModel(Terrain terrain, FuelMap fuel, TerrainDerived derived, Action<MoistureParams>? opts = null, MoistureCellResolver? resolve = null)
    {
        int n = terrain.Elevation.Length;
        if (fuel.Type.Length != n) throw new ArgumentException($"MoistureModel: fuel grid ({fuel.Type.Length}) differs from terrain grid ({n})");
        this.terrain = terrain;
        this.fuel = fuel;
        this.derived = derived;
        Params = MoistureParams.Resolve(opts);
        this.resolve = resolve ?? ResolveFromFuel;
        cells = new UnitSet(n);
        Availability = new float[n];
        faBlend = new float[n];
        moistureFamilies = new MoistureFamily[n];
        zeroRad = new float[n];
        relief = Math.Max(1, terrain.MaxElevation - terrain.MinElevation);
        medianZ = Air.MedianOf(terrain.Elevation);
        double zSum = 0;
        for (int k = 0; k < n; k++) zSum += terrain.Elevation[k];
        meanZ = n > 0 ? zSum / n : 0;
        zS = medianZ;
        kRef = FuelPhysics.ReferenceRate(Params);
        UnitSet c = cells;
        terrain.Elevation.CopyTo(c.Z, 0);
        derived.HeightAboveValley.CopyTo(c.Hav, 0);
        RefreshFuel();
        ComputeAvailability();
    }

    static MoistureCellParams ResolveFromFuel(FuelMap fuel, int k)
    {
        CellFuelParams p = FuelMapExt.FuelParamsAt(fuel, k);
        return new MoistureCellParams
        {
            Type = p.Type, Family = p.Family, MoistureFamily = p.MoistureFamily, Cover = p.Cover, Lai = p.Lai,
            Wrf = p.Wrf, CRef = p.CRef, MoistureOffset = p.MoistureOffset, CoverFromChm = p.CoverFromChm,
        };
    }

    /// <summary>Re-resolve the static per-cell fuel parameters (after fuel edits); <paramref name="cells"/> = changed cells, default all.</summary>
    public void RefreshFuel(int[]? cells = null)
    {
        int n = this.cells.N;
        if (cells != null) for (int q = 0; q < cells.Length; q++) ResolveCell(cells[q]);
        else for (int k = 0; k < n; k++) ResolveCell(k);
        forestRefSet = false;
        forestRef = null;
        if (initialised) ComputeAvailability(cells);
    }

    void ResolveCell(int k)
    {
        MoistureParams P = Params;
        UnitSet c = cells;
        MoistureCellParams p = resolve(fuel, k);
        MFam fam = AfdrsEq.FamilyCode(p.MoistureFamily);
        int type = (int)p.Type;
        FuelTypeInfo? ft = type >= 0 && type < Catalogue.FuelTypes.Count ? Catalogue.FuelTypes[type] : null;
        double cRaw = Math.Min(1, Math.Max(0, OrZero(p.Cover)));
        double cType = ft != null ? ft.CanopyCover : cRaw;
        // A CHM cover may thin the type's canopy by at most (1 - chmCoverFloor), never densify it (spec 5.4).
        bool chm = p.CoverFromChm == true && ft != null;
        double cover = chm ? Math.Min(cType, Math.Max(P.ChmCoverFloor * cType, cRaw)) : cRaw;
        double lai = chm ? (cType > 1e-3 ? (ft!.Lai * cover) / cType : ft!.Lai) : Math.Max(0, OrZero(p.Lai));
        double cRef = Math.Min(1, Math.Max(0, OrZero(p.CRef)));
        moistureFamilies[k] = p.MoistureFamily;
        c.Fam[k] = (byte)fam;
        c.Cover[k] = (float)cover;
        c.Lai[k] = (float)lai;
        c.CRef[k] = (float)cRef;
        // LAI of the family reference column: the catalogue density at the reference cover, not the cell's own.
        double laiType = ft != null ? ft.Lai : lai;
        c.LaiRef[k] = (float)(cType > 1e-3 ? (laiType * cRef) / cType : laiType);
        c.Wrf[k] = (float)(p.Wrf > 0 ? p.Wrf : 1);
        c.UFac[k] = (float)(1 / (P.UFDivisor * c.Wrf[k]));
        c.TauD[k] = (float)FuelPhysics.DiffuseTransmittance(cover, lai, P);
        c.TauDRef[k] = (float)FuelPhysics.DiffuseTransmittance(cRef, c.LaiRef[k], P);
        c.SC[k] = (float)FuelPhysics.InterceptionCapacity(cover, P);
        var lf = (Landform)terrain.Landform[k];
        bool vesta = p.Family == FuelFamily.Vesta2 || fam == MFam.Forest || fam == MFam.WetForest;
        c.Gully[k] = (float)(vesta ? FuelPhysics.GullyOffsetBase(derived.TpiSmall[k], lf == Landform.Gully || lf == Landform.ValleyFloor, P) : 0);
        c.Offset[k] = (float)(double.IsFinite(p.MoistureOffset) ? p.MoistureOffset : 0);
        faBlend[k] = (float)(fam == MFam.WetForest ? AvailabilityEq.FaBlendWeight(derived.TpiSmall[k], terrain.AspectDeg[k]) : 0);
    }

    // JavaScript's `x || 0`: 0, -0 and NaN give +0.
    static double OrZero(double x) => x > 0 || x < 0 ? x : 0;

    /// <summary>FA per cell for the current DF/KBDI (spec 5.9).</summary>
    void ComputeAvailability(int[]? cells = null)
    {
        if (cells != null) for (int q = 0; q < cells.Length; q++) SetAvailability(cells[q]);
        else for (int k = 0; k < this.cells.N; k++) SetAvailability(k);
    }

    void SetAvailability(int k) =>
        Availability[k] = (float)AvailabilityEq.CellAvailability(moistureFamilies[k], df, kbdi, cells.Wrf[k], faBlend[k]);

    /// <summary>Domain offset (K) on the grid-point T and T_d, e.g. from belt-kit readings.</summary>
    public void SetAirOffset(double dT, double dTd)
    {
        airOffsetT = double.IsFinite(dT) ? dT : 0;
        airOffsetTd = double.IsFinite(dTd) ? dTd : 0;
    }

    /// <summary>Current domain drought state.</summary>
    public (double Kbdi, double Df) Drought => (kbdi, df);

    /// <summary>Moisture family of a cell.</summary>
    public MoistureFamily FamilyAt(int k) => moistureFamilies[k];

    // Rain history (domain)

    /// <summary>Add the rain of a step ending at t (rate mm/h over dt s) and prune the 48 h window. Returns the step rain.</summary>
    double AddRain(double t, double rateMmH, double dtS)
    {
        double r = double.IsFinite(rateMmH) && rateMmH > 0 ? rateMmH : 0;
        double mm = (r * dtS) / 3600;
        if (mm > 0) rain.Add(new RainEvent { T = t, Mm = mm });
        if (r > Params.RainResetRate && dtS > 0) tLastRain = t;
        double cut = t - Params.RainWindowH * HourMs;
        int drop = 0;
        while (drop < rain.Count && rain[drop].T <= cut) drop++;
        if (drop != 0) rain.RemoveRange(0, drop);
        return mm;
    }

    double Rain48(double t)
    {
        double cut = t - Params.RainWindowH * HourMs;
        double s = 0;
        foreach (RainEvent e in rain) if (e.T > cut && e.T <= t) s += e.Mm;
        return s;
    }

    double HoursSinceRain(double t) => double.IsFinite(tLastRain) ? Math.Max(0, (t - tLastRain) / HourMs) : HeCap;

    // Kernel

    // float32 to double without the x64 false dependency of a plain conversion (plan 10.4).
    static double R(float[] a, int i) => Vector128.WidenLower(Vector128.CreateScalarUnsafe(a[i])).ToScalar();

    /// <summary>Advance a unit set by one step (no allocation; every loop-invariant is hoisted into a local).</summary>
    internal static void Advance(UnitSet u, StepForcing F, MoistureParams P, double kRef, double[] beamTab, float[] zeroRad)
    {
        int n = u.N;
        bool day = F.SunElev > 0;
        bool night = F.SunElev < 0;
        double sinH = Math.Max(P.SinSunFloor, FsMath.Sin((F.SunElev * Math.PI) / 180));
        if (day) FastMath.FillExpTable(beamTab, -P.BeamExtinction / sinH, 1 / LaiInv);
        double lwSky = night ? 1 - Math.Min(1, Math.Max(0, F.CloudFrac)) : 0;
        double lwOpen = P.LwCoolOpen * lwSky;
        double lwCan = P.LwCoolCanopy * lwSky;
        double dtS = F.DtS > 0 ? F.DtS : 0; // a negative or NaN step never advances the state
        double dtH = dtS / 3600;
        double invDtH = 1 / Math.Max(dtH, 1e-9);
        double lapse = F.Lapse / 1000;
        double dewL = P.DewLapse / 1000;
        double tS = F.TS;
        double tdS = F.TdS;
        double zS = F.ZS;
        double hInv = F.HInv;
        double dTheta = F.DTheta;
        bool pool = dTheta > 0 && hInv > 0;
        double poolSn = Math.Min(1, dTheta / Physics.StableNightParams.SnScaleK);
        double invHInv = hInv > 0 ? 1 / hInv : 0;
        double stepRain = F.StepRain;
        double stepRate = stepRain * invDtH; // domain rain rate of the step (mm/h)
        double p48 = F.P48;
        double before48 = p48 - stepRain;
        int period = F.Period;
        bool afdrsNight = F.AfdrsNight;
        double mc2 = F.Mc2;
        bool anomalyOn = F.AnomalyOn;
        double damp = F.Damp;
        double gullyFade = F.GullyFade;
        double directRef = F.DirectRef;
        double diffuseRef = F.DiffuseRef;
        bool init = F.Init;
        double uScalar = F.U10Scalar >= 0 ? F.U10Scalar : 0; // NaN/negative grid-point wind -> calm
        bool hasDirect = F.Direct != null;
        float[] direct = F.Direct ?? zeroRad;
        float[] total = F.Total ?? zeroRad;
        bool hasU = F.U10 != null && F.U10.Length == n;
        float[] u10a = F.U10 ?? zeroRad;
        bool hasAirT = F.AirT != null && F.AirT.Length == n;
        float[] airTa = F.AirT ?? zeroRad;
        bool hasBurnt = F.Burnt != null && F.Burnt.Length == n; // an empty mask = no fire
        byte[] burnt = F.Burnt ?? [];
        double aS = P.AS;
        double bU = P.BU;
        // Relaxation exponent x = dt/tau = dt (k/k_ref)/tau0 with k/k_ref = 1/f_tau clamped to [1/f_max, 1/f_min].
        double invKRef = 1 / kRef;
        double gMin = 1 / P.FTauMax;
        double gMax = 1 / P.FTauMin;
        double xDry = (dtH / P.TauDry) * ExpNegTable.XInv;
        double xWet = (dtH / P.TauWet) * ExpNegTable.XInv;
        double mEqMin = P.MEqMin;
        double resetRate = P.RainResetRate;
        double heRef = P.HeSfRef;
        double heInvScale = 1 / P.HeSfScale;
        double heMin = P.HeRateMin;
        double heMax = P.HeRateMax;
        double dewMax = P.DewRateMax;
        double dewCoef = P.DewRateCoef;
        double dewDry = P.DewDryBase * dtH;
        double dewInvSf = 1 / P.DewDrySf;
        double dewScale = 100 / P.DewStoreMm;
        double dewCap = P.DewMaxPp;
        double mMin = P.MMin;
        double mMax = P.MMax;
        byte[] fam = u.Fam;
        float[] z = u.Z, hav = u.Hav, cover = u.Cover, lai = u.Lai, laiRef = u.LaiRef, cRef = u.CRef, uFac = u.UFac, tauD = u.TauD, tauDRef = u.TauDRef;
        float[] sC = u.SC, gully = u.Gully, offset = u.Offset, mLag = u.MLag, lDew = u.LDew, hE = u.HE;
        float[] field = u.Field, afdrs = u.Afdrs, anomaly = u.Anomaly, fuelTemp = u.FuelTemp, airT = u.AirT, airRH = u.AirRH;
        const double tLo = FastTables.TLo;
        const double tInv = FastTables.TInv;
        const double hInvTab = FastTables.HInv;
        const double laiInv = LaiInv;
        const double laiTop = LaiTop;
        double tTop = FastTables.TTop;
        double hTop = FastTables.HTop;
        double xTop = ExpNegTable.XTop;
        double[] esat = FastTables.Esat, rateT = FastTables.RateT, edk = FastTables.Edk, expNeg = ExpNegTable.Table;
        // Inline table lookups: x = fractional index (clamped), i = floor(x), f = x - i.
        double x = 0;
        int i = 0;
        double f = 0;
        for (int k = 0; k < n; k++)
        {
            if (hasBurnt && burnt[k] != 0) continue;
            // 5.2 air temperature and dew point (lapse + cold pool; isothermal shift weighted by sn, see Air)
            double zq = R(z, k);
            double dPool = 0;
            double hv = R(hav, k);
            if (pool && hv < hInv)
            {
                double h = hv > 0 ? hv : 0;
                zq += poolSn * (hInv - h);
                dPool = dTheta * (1 - h * invHInv);
            }
            double dz = zq - zS;
            // The atmosphere's T replaces the lapse T where it is finite (a NaN from the solver falls back to 5.2).
            double tLapse = tS - lapse * dz - dPool;
            double tAtm = hasAirT ? R(airTa, k) : double.NaN;
            double t = !double.IsNaN(tAtm) ? tAtm : tLapse;
            double td = tdS - dewL * dz;
            if (td > t) td = t;
            x = (t - tLo) * tInv;
            x = x > 0 ? (x < tTop ? x : tTop) : 0;
            i = FsConv.ToInt32(x);
            double eT = esat[i] + (esat[i + 1] - esat[i]) * (x - i);
            x = (td - tLo) * tInv;
            x = x > 0 ? (x < tTop ? x : tTop) : 0;
            i = FsConv.ToInt32(x);
            double e = esat[i] + (esat[i + 1] - esat[i]) * (x - i);
            double rh = (100 * e) / eT;
            airT[k] = (float)t;
            airRH[k] = (float)rh;
            // 5.4 fuel temperature of the cell
            // A non-finite or negative per-cell wind falls back to the grid-point wind.
            double uc = hasU ? R(u10a, k) : uScalar;
            double u10 = uc >= 0 ? uc : uScalar;
            double uF = u10 * R(uFac, k);
            double cc = R(cover, k);
            double sF = 0;
            if (day)
            {
                x = R(lai, k) * laiInv;
                x = x < laiTop ? x : laiTop;
                i = FsConv.ToInt32(x);
                double tb = 1 - cc + cc * (beamTab[i] + (beamTab[i + 1] - beamTab[i]) * (x - i));
                double dir = hasDirect ? R(direct, k) : directRef;
                double dif = hasDirect ? R(total, k) - dir : diffuseRef;
                sF = tb * dir + R(tauD, k) * (dif > 0 ? dif : 0);
            }
            double windDiv = aS / (1 + bU * uF);
            double tF = t + sF * windDiv - (night ? lwOpen * (1 - cc) + lwCan * cc : 0);
            fuelTemp[k] = (float)tF;
            byte fk = fam[k];
            if (fk == (byte)MFam.None)
            {
                field[k] = 0;
                afdrs[k] = 0;
                anomaly[k] = 0;
                continue;
            }
            x = (tF - tLo) * tInv;
            x = x > 0 ? (x < tTop ? x : tTop) : 0;
            i = FsConv.ToInt32(x);
            f = x - i;
            double esTf = esat[i] + (esat[i + 1] - esat[i]) * f;
            double rateTf = rateT[i] + (rateT[i + 1] - rateT[i]) * f;
            double hF = (100 * e) / esTf;
            hF = hF < 1 ? 1 : hF > 100 ? 100 : hF;
            // Humidity node of H_f: Van Wagner E_d parts [0, 1] and drying-rate parts [2, 3].
            x = hF * hInvTab;
            x = x < hTop ? x : hTop;
            i = FsConv.ToInt32(x);
            double fH = x - i;
            int jH = 4 * i;
            // 5.3 AFDRS-equivalent value
            double mA = AfdrsEq.AfdrsMoistureCode((MFam)fk, t, rh, period, afdrsNight, mc2);
            // 5.4 anomaly against the family reference column (flat, open sky, reference canopy)
            double a = 0;
            if (anomalyOn)
            {
                double eCell = edk[jH] + (edk[jH + 4] - edk[jH]) * fH + (21.1 - tF) * (edk[jH + 1] + (edk[jH + 5] - edk[jH + 1]) * fH);
                double cr = R(cRef, k);
                double sFr = 0;
                if (day)
                {
                    x = R(laiRef, k) * laiInv;
                    x = x < laiTop ? x : laiTop;
                    i = FsConv.ToInt32(x);
                    sFr = (1 - cr + cr * (beamTab[i] + (beamTab[i + 1] - beamTab[i]) * (x - i))) * directRef + R(tauDRef, k) * diffuseRef;
                }
                double tFr = t + sFr * windDiv - (night ? lwOpen * (1 - cr) + lwCan * cr : 0);
                x = (tFr - tLo) * tInv;
                x = x > 0 ? (x < tTop ? x : tTop) : 0;
                i = FsConv.ToInt32(x);
                double hFr = (100 * e) / (esat[i] + (esat[i + 1] - esat[i]) * (x - i));
                hFr = hFr < 1 ? 1 : hFr > 100 ? 100 : hFr;
                x = hFr * hInvTab;
                x = x < hTop ? x : hTop;
                i = FsConv.ToInt32(x);
                f = x - i;
                int j = 4 * i;
                double eRef = edk[j] + (edk[j + 4] - edk[j]) * f + (21.1 - tFr) * (edk[j + 1] + (edk[j + 5] - edk[j + 1]) * f);
                a = (eCell - eRef) * damp + R(gully, k) * gullyFade;
            }
            double mEq0 = mA + a;
            double mEq = mEq0 > mEqMin ? mEq0 : mEqMin;
            // 5.5 time lag (exact exponential, Van Wagner rate ratio f_tau = k_ref / k(H_f, U10, T_f))
            double m = R(mLag, k);
            if (init) m = mEq;
            else
            {
                double sqW = Math.Sqrt(u10 * 3.6);
                double kk;
                if (m < mEq)
                {
                    // wetting: k with H -> 100 - H
                    x = (100 - hF) * hInvTab;
                    x = x > 0 ? x : 0;
                    i = FsConv.ToInt32(x);
                    f = x - i;
                    int j = 4 * i;
                    kk = (edk[j + 2] + (edk[j + 6] - edk[j + 2]) * f + (edk[j + 3] + (edk[j + 7] - edk[j + 3]) * f) * sqW) * rateTf;
                }
                else kk = (edk[jH + 2] + (edk[jH + 6] - edk[jH + 2]) * fH + (edk[jH + 3] + (edk[jH + 7] - edk[jH + 3]) * fH) * sqW) * rateTf;
                double g = kk * invKRef; // 1 / f_tau
                g = g < gMin ? gMin : g > gMax ? gMax : g;
                x = g * (m > mEq ? xDry : xWet);
                double decay = 0;
                if (x < xTop)
                {
                    i = FsConv.ToInt32(x);
                    decay = expNeg[i] + (expNeg[i + 1] - expNeg[i]) * (x - i);
                }
                m = mEq + (m - mEq) * decay;
            }
            mLag[k] = (float)m;
            // Rain memory (non-heath families; heath's M_A already carries MC2)
            double rMem = 0;
            if (fk != (byte)MFam.Heath)
            {
                double sc = R(sC, k);
                double tfNow = p48 > sc ? p48 - sc : 0;
                double he = R(hE, k);
                if (stepRate > 0 && (tfNow - (before48 > sc ? before48 - sc : 0)) * invDtH > resetRate) he = 0;
                else
                {
                    double rate = 1 + (sF - heRef) * heInvScale;
                    rate = rate < heMin ? heMin : rate > heMax ? heMax : rate;
                    he += dtH * rate;
                    if (he > HeCap) he = HeCap;
                }
                hE[k] = (float)he;
                if (tfNow > 0) rMem = 67.128 * (1 - FsMath.Exp(-3.132 * tfNow)) * FsMath.Exp(-0.0858 * he);
            }
            // Dew store
            double ld = R(lDew, k);
            if (tF < td)
            {
                double q = dewCoef * (td - tF);
                ld += (q < dewMax ? q : dewMax) * dtH;
                lDew[k] = (float)ld;
            }
            else if (tF > td && ld > 0)
            {
                ld -= dewDry * (1 + sF * dewInvSf);
                if (ld < 0) ld = 0;
                lDew[k] = (float)ld;
            }
            double dTerm = ld * dewScale;
            double mm = m + rMem + (dTerm < dewCap ? dTerm : dewCap) + R(offset, k);
            field[k] = (float)(mm < mMin ? mMin : mm > mMax ? mMax : mm);
            afdrs[k] = (float)mA;
            anomaly[k] = (float)a;
        }
    }

    void Advance(UnitSet u, StepForcing F) => Advance(u, F, Params, kRef, beamTab, zeroRad);

    /// <summary>Domain part of the forcing from an (interpolated) weather hour.</summary>
    StepForcing BaseForcing(WeatherHour w, double time, double dtS, double sunElev, double lmst, int month, double cloudFrac, StableNightState night, double kbdi, double df)
    {
        double stepRain = AddRain(time, w.Precipitation ?? 0, dtS);
        double p48 = Rain48(time);
        double td = w.DewPoint ?? Physics.DewPointC(w.Temperature, w.RelativeHumidity);
        return new StepForcing
        {
            DtS = dtS,
            Init = !initialised,
            TS = w.Temperature + airOffsetT,
            TdS = td + airOffsetTd,
            ZS = zS,
            Lapse = Air.LapseRate(sunElev, relief, w.BoundaryLayerHeight, Params),
            DTheta = night.DTheta,
            HInv = night.HInv,
            SunElev = sunElev,
            CloudFrac = cloudFrac,
            Period = AfdrsEq.ForestPeriod(lmst, month, cloudFrac, Params.Period1CloudMax),
            AfdrsNight = AfdrsEq.IsAfdrsNight(lmst),
            Mc2 = AfdrsEq.RainMemoryMc2(p48, HoursSinceRain(time)),
            P48 = p48,
            StepRain = stepRain,
            Damp = FuelPhysics.DroughtDamping(df, Params),
            GullyFade = FuelPhysics.GullyKbdiFade(kbdi, Params),
            AnomalyOn = true,
            U10Scalar = w.WindSpeed10,
        };
    }

    // Public API

    /// <summary>
    /// Advance the moisture field by <paramref name="dtSeconds"/> ending at <c>ctx.Time</c> (spec 5.1: every 600 s).
    /// With dt = 0 the state is unchanged and only the diagnosed outputs are re-evaluated.
    /// </summary>
    public void Update(WeatherHour w, InsolationResult sun, double dtSeconds, MoistureContext ctx)
    {
        int n = cells.N;
        // Fire-grid arrays of the wrong size are a wiring error; an empty burnt mask means no fire.
        if (sun.Direct.Length != n || sun.Total.Length != n) throw new ArgumentException($"MoistureModel.update: insolation arrays ({sun.Direct.Length}) differ from the fire grid ({n})");
        if (ctx.U10.Length != n) throw new ArgumentException($"MoistureModel.update: ctx.u10 ({ctx.U10.Length}) differs from the fire grid ({n})");
        if (ctx.AirT != null && ctx.AirT.Length != n) throw new ArgumentException($"MoistureModel.update: ctx.airT ({ctx.AirT.Length}) differs from the fire grid ({n})");
        if (ctx.Burnt.Length != n && ctx.Burnt.Length != 0) throw new ArgumentException($"MoistureModel.update: ctx.burnt ({ctx.Burnt.Length}) differs from the fire grid ({n})");
        if (ctx.Kbdi != kbdi || ctx.Df != df)
        {
            kbdi = ctx.Kbdi;
            df = ctx.Df;
            ComputeAvailability();
        }
        StepForcing F = BaseForcing(w, ctx.Time, dtSeconds, ctx.SunElevation, ctx.LmstHour, ctx.Month, ctx.CloudFrac, ctx.Night, ctx.Kbdi, ctx.Df);
        double sinH = FsMath.Sin((ctx.SunElevation * Math.PI) / 180);
        F.DirectRef = ctx.SunElevation > 0 ? sun.Dni * sinH : 0;
        F.DiffuseRef = ctx.SunElevation > 0 ? sun.Dhi : 0;
        F.Direct = sun.Direct;
        F.Total = sun.Total;
        F.U10 = ctx.U10;
        F.AirT = ctx.AirT;
        F.Burnt = ctx.Burnt;
        Advance(cells, F);
        initialised = true;
        lastTime = ctx.Time;
    }

    /// <summary>
    /// Spin-up to t0 (spec 5.6): hourly from max(seriesStart, t0 - 168 h), a LUT before the final 48 h, per cell with
    /// per-cell insolation inside it; the stable-night state is re-integrated alongside. Sets KBDI/DF and FA.
    /// </summary>
    public void Initialise(WeatherSeries series, double t0, (double Kbdi, double Df) drought, StableNightState night)
    {
        MoistureParams P = Params;
        WeatherHour[] hs = series.Hours;
        if (hs.Length == 0) throw new ArgumentException("MoistureModel.initialise: the weather series has no hours");
        Warnings.Clear(); // notes of this initialisation only
        kbdi = drought.Kbdi;
        df = drought.Df;
        ComputeAvailability();
        zS = series.SourceElevation is { } se && double.IsFinite(se) ? se : medianZ;
        if (series.SourceElevation == null) Warnings.Add($"Weather elevation unknown: lapse rates referenced to the domain median {ToFixed(medianZ, 0)} m.");
        rain = [];
        tLastRain = double.NegativeInfinity;
        initialised = false;
        // Sun geometry and the solar clock of the domain (LMST at the domain longitude).
        double lat = terrain.Grid.Origin.Lat;
        double lon = terrain.Grid.Origin.Lon;
        double seriesStart = hs[0].Time;
        double tStart = Math.Max(seriesStart, t0 - P.SpinUpHours * HourMs);
        if (tStart > t0) tStart = t0;
        SeedRainHistory(series, tStart, t0, lon);
        double hsr = HoursSinceRain(tStart);
        Array.Fill(cells.HE, (float)hsr);
        Array.Fill(cells.LDew, 0f);
        double tWin = t0 - P.PerCellHours * HourMs;
        bool useLut = P.SpinUpLut && tWin > tStart;
        (UnitSet Units, int[] KeyOf)? lut = useLut ? BuildLut() : null;
        if (lut is { } l)
        {
            Array.Fill(l.Units.HE, (float)hsr);
            Array.Fill(l.Units.LDew, 0f);
        }
        StableNightState ns = Physics.InitialStableNight(new NightTemplate { DThetaMax = night.DThetaMax, HInv = night.HInv });
        // Clear-sky irradiance at the altitude insolation() uses, so the flat reference column and the cells agree.
        double meanAlt = meanZ;
        double calibSum = 0;
        int calibN = 0;
        double tPrev = tStart;
        bool inWindow = !useLut;
        bool first = true;
        for (double t = tStart; ; first = false)
        {
            double dtS = first ? 0 : (t - tPrev) / 1000;
            if (!first) Night.IntegrateStableNight(ns, series, tPrev, t, P.NightSubStepS);
            WeatherHour w = Weather.SeriesWeatherAt(series, t);
            SolarPosition sunPos = Solar.SolarPosition(t, lat, lon);
            double sunElev = sunPos.Elevation;
            double lmst = Physics.LmstHour(t, lon);
            int month = DayOf(t + (lon / 15) * HourMs).Month;
            double cloudFrac = Math.Min(1, Math.Max(0, (w.CloudCover ?? 0) / 100));
            StepForcing F = BaseForcing(w, t, dtS, sunElev, lmst, month, cloudFrac, ns, kbdi, df);
            var radOpts = new InsolationOptions { CloudCover = w.CloudCover };
            if (w.Clearness is { } kt && double.IsFinite(kt)) radOpts.Ghi = kt * Solar.HorizontalIrradiance(sunPos, meanAlt, new InsolationOptions()).Ghi;
            Irradiance flat = Solar.HorizontalIrradiance(sunPos, meanAlt, radOpts);
            F.DirectRef = sunElev > 0 ? flat.Dni * FsMath.Sin((sunElev * Math.PI) / 180) : 0;
            F.DiffuseRef = sunElev > 0 ? flat.Dhi : 0;
            if (!inWindow && t >= tWin && lut is { } enter)
            {
                CopyLutToCells(enter);
                inWindow = true;
            }
            if (!inWindow && lut is { } coarse)
            {
                F.AnomalyOn = false;
                F.DTheta = 0;
                Advance(coarse.Units, F);
            }
            else
            {
                if (sunElev > 0)
                {
                    InsolationResult sun = Solar.Insolation(terrain, t, radOpts);
                    F.Direct = sun.Direct;
                    F.Total = sun.Total;
                    // Reference column from the same horizontal irradiance as the cells (as update() does).
                    F.DirectRef = sun.Dni * FsMath.Sin((sunElev * Math.PI) / 180);
                    F.DiffuseRef = sun.Dhi;
                }
                else
                {
                    F.Direct = zeroRad;
                    F.Total = zeroRad;
                }
                Advance(cells, F);
            }
            if (F.Period == 1 && F.StepRain == 0)
            {
                double d = CalibrationDeviation(w, F);
                if (double.IsFinite(d))
                {
                    calibSum += d;
                    calibN++;
                }
            }
            initialised = true;
            tPrev = t;
            if (t >= t0) break;
            t = Math.Min(t0, t + Math.Max(0.25, P.SpinUpStepH) * HourMs);
        }
        if (lut is { } rest && !inWindow) CopyLutToCells(rest);
        double bias = calibN != 0 ? calibSum / calibN : 0;
        if (Math.Abs(bias) > P.CalibrationWarnPp)
        {
            Warnings.Add(FormattableString.Invariant(
                $"Moisture calibration: the dry-forest reference column departs from the AFDRS period-1 value by {ToFixed(bias, 2)} pp on average over {calibN} dry-afternoon hours (> {P.CalibrationWarnPp} pp); a_s not re-tuned (spec §5.4)."));
        }
        lastTime = t0;
    }

    /// <summary>
    /// Calibration hook (spec 5.4): E_ref - M_A (pp) of the dry-forest family reference column at the domain median
    /// elevation for the current period-1 forcing (NaN when there is no forest).
    /// </summary>
    double CalibrationDeviation(WeatherHour w, StepForcing F)
    {
        if (!forestRefSet)
        {
            UnitSet c = cells;
            int n = 0;
            double cRef = 0;
            double wrf = 0;
            double lai = 0;
            for (int k = 0; k < c.N; k++)
            {
                if (c.Fam[k] != (byte)MFam.Forest) continue;
                n++;
                cRef += c.CRef[k];
                wrf += c.Wrf[k];
                lai += c.LaiRef[k];
            }
            forestRef = n > 0 ? (cRef / n, wrf / n, lai / n) : null;
            forestRefSet = true;
        }
        if (forestRef is not { } reference) return double.NaN;
        double tC = F.TS - (F.Lapse * (medianZ - F.ZS)) / 1000;
        double td = Math.Min(tC, F.TdS - (Params.DewLapse * (medianZ - F.ZS)) / 1000);
        double rh = (100 * FastMath.EsatFast(td)) / FastMath.EsatFast(tC);
        var col = FuelPhysics.ColumnEmc(
            new ColumnInput
            {
                TC = tC, Rh = rh, Direct = F.DirectRef, Diffuse = F.DiffuseRef, Cover = reference.CRef, Lai = reference.Lai,
                SunElevDeg = F.SunElev, UF = FuelPhysics.LitterWind(w.WindSpeed10, reference.Wrf, Params), CloudFrac = F.CloudFrac,
            },
            Params);
        return col.E - AfdrsEq.ForestMoisture(1, tC, rh);
    }

    /// <summary>Seed the domain rain history with rain in the 48 h before the spin-up start (hours, else daily at 18:00).</summary>
    void SeedRainHistory(WeatherSeries series, double tStart, double t0, double lon)
    {
        MoistureParams P = Params;
        double cut = tStart - P.RainWindowH * HourMs;
        foreach (WeatherHour h in series.Hours)
        {
            if (h.Time > cut && h.Time <= tStart && (h.Precipitation ?? 0) > 0)
            {
                rain.Add(new RainEvent { T = h.Time, Mm = h.Precipitation!.Value });
                if (h.Precipitation!.Value > P.RainResetRate) tLastRain = h.Time;
            }
        }
        if (t0 - series.Hours[0].Time >= 24 * HourMs) return;
        // Short series (replays start at 00:00 of the date): rain of the last two days before the series, assumed to
        // have stopped at 18:00 LMST of its day.
        string firstDay = LocalSolarDate(series.Hours[0].Time, lon);
        var days = new List<(string Date, double Rain)>();
        if (series.Daily is { Length: > 0 })
        {
            foreach (DailyWeather d in series.Daily)
            {
                if (string.CompareOrdinal(d.Date, firstDay) < 0) days.Add((d.Date, d.Rain));
            }
        }
        else if (series.RainLast20 is { Length: > 0 } r)
        {
            double y = ParseDateMs(LocalSolarDate(t0, lon));
            for (int i = 1; i <= Math.Min(2, r.Length); i++)
            {
                string date = IsoDate(y - i * 86400000.0);
                if (string.CompareOrdinal(date, firstDay) < 0) days.Add((date, r[r.Length - i]));
            }
            days.Reverse();
        }
        for (int i = Math.Max(0, days.Count - 2); i < days.Count; i++)
        {
            var d = days[i];
            if (!(d.Rain > 0)) continue;
            double tStop = ParseDateMs(d.Date) - (lon / 15) * HourMs + P.DailyRainStopHour * HourMs;
            if (tStop <= cut || tStop > tStart) continue;
            rain.Add(new RainEvent { T = tStop, Mm = d.Rain });
            if (tStop > tLastRain) tLastRain = tStop;
        }
        // A stable sort by time, as Array.prototype.sort is (List.Sort is not).
        for (int i = 1; i < rain.Count; i++)
        {
            RainEvent e = rain[i];
            int j = i - 1;
            while (j >= 0 && rain[j].T - e.T > 0)
            {
                rain[j + 1] = rain[j];
                j--;
            }
            rain[j + 1] = e;
        }
    }

    /// <summary>Spin-up LUT over (moisture family, elevation band, canopy-cover decile), key means of z, cover, LAI, WRF.</summary>
    (UnitSet Units, int[] KeyOf) BuildLut()
    {
        MoistureParams P = Params;
        UnitSet c = cells;
        int n = c.N;
        var keyOf = new int[n];
        var index = new Dictionary<double, int>();
        double zMin = terrain.MinElevation;
        double bins = P.LutCoverBins;
        for (int k = 0; k < n; k++)
        {
            double band = Math.Max(0, Math.Floor((c.Z[k] - zMin) / P.LutElevBand));
            double dec = Math.Min(bins - 1, Math.Floor(c.Cover[k] * bins));
            double key = (band * bins + dec) * 8 + c.Fam[k];
            if (!index.TryGetValue(key, out int id))
            {
                id = index.Count;
                index.Add(key, id);
            }
            keyOf[k] = id;
        }
        int m = index.Count;
        var u = new UnitSet(m);
        var cnt = new double[m];
        var acc = new double[m * 5];
        for (int k = 0; k < n; k++)
        {
            int id = keyOf[k];
            cnt[id]++;
            acc[id * 5] += c.Z[k];
            acc[id * 5 + 1] += c.Cover[k];
            acc[id * 5 + 2] += c.Lai[k];
            acc[id * 5 + 3] += c.Wrf[k];
            acc[id * 5 + 4] += c.SC[k];
            u.Fam[id] = c.Fam[k];
        }
        for (int id = 0; id < m; id++)
        {
            double q = 1 / cnt[id];
            u.Z[id] = (float)(acc[id * 5] * q);
            u.Cover[id] = (float)(acc[id * 5 + 1] * q);
            u.Lai[id] = (float)(acc[id * 5 + 2] * q);
            u.Wrf[id] = (float)(acc[id * 5 + 3] * q);
            u.UFac[id] = (float)(1 / (P.UFDivisor * u.Wrf[id]));
            u.SC[id] = (float)(acc[id * 5 + 4] * q);
            u.Hav[id] = (float)NoPool;
            u.TauD[id] = (float)FuelPhysics.DiffuseTransmittance(u.Cover[id], u.Lai[id], P);
        }
        return (u, keyOf);
    }

    void CopyLutToCells((UnitSet Units, int[] KeyOf) lut)
    {
        UnitSet c = cells;
        UnitSet u = lut.Units;
        for (int k = 0; k < c.N; k++)
        {
            int id = lut.KeyOf[k];
            c.MLag[k] = u.MLag[id];
            c.LDew[k] = u.LDew[id];
            c.HE[k] = u.HE[id];
        }
    }

    /// <summary>Breakdown of a cell's moisture (explain).</summary>
    public MoistureBreakdown Breakdown(int k)
    {
        UnitSet c = cells;
        MoistureParams P = Params;
        double t = double.IsFinite(lastTime) ? lastTime : 0;
        double p48t = Math.Max(0, Rain48(t) - c.SC[k]);
        double rainMem = c.Fam[k] == (byte)MFam.Heath || c.Fam[k] == (byte)MFam.None ? 0 : p48t > 0 ? 67.128 * (1 - FsMath.Exp(-3.132 * p48t)) * FsMath.Exp(-0.0858 * c.HE[k]) : 0;
        double dew = Math.Min(P.DewMaxPp, (100.0 * c.LDew[k]) / P.DewStoreMm);
        double mEq = Math.Max(P.MEqMin, (double)c.Afdrs[k] + c.Anomaly[k]);
        return new MoistureBreakdown
        {
            Family = AfdrsEq.FamilyName((MFam)c.Fam[k]),
            M = c.Field[k],
            MA = c.Afdrs[k],
            Anomaly = c.Anomaly[k],
            MLag = c.MLag[k],
            Lag = c.MLag[k] - mEq,
            RainMemory = rainMem,
            Dew = dew,
            Offset = c.Offset[k],
            AirT = c.AirT[k],
            AirRH = c.AirRH[k],
            FuelTemp = c.FuelTemp[k],
            HoursSinceRainEff = c.HE[k],
        };
    }

    /// <summary>Snapshot of the model state (array copies).</summary>
    public MoistureCheckpoint Checkpoint()
    {
        UnitSet c = cells;
        return new MoistureCheckpoint
        {
            V = 1,
            MLag = (float[])c.MLag.Clone(),
            LDew = (float[])c.LDew.Clone(),
            HE = (float[])c.HE.Clone(),
            Field = (float[])c.Field.Clone(),
            Afdrs = (float[])c.Afdrs.Clone(),
            Anomaly = (float[])c.Anomaly.Clone(),
            FuelTemp = (float[])c.FuelTemp.Clone(),
            AirT = (float[])c.AirT.Clone(),
            AirRH = (float[])c.AirRH.Clone(),
            Availability = (float[])Availability.Clone(),
            Rain = CopyRain(rain),
            TLastRain = tLastRain,
            Kbdi = kbdi,
            Df = df,
            LastTime = lastTime,
            Initialised = initialised,
            AirOffset = (airOffsetT, airOffsetTd),
            ZS = zS,
        };
    }

    static RainEvent[] CopyRain(IReadOnlyList<RainEvent> source)
    {
        var copy = new RainEvent[source.Count];
        for (int i = 0; i < copy.Length; i++) copy[i] = new RainEvent { T = source[i].T, Mm = source[i].Mm };
        return copy;
    }

    /// <summary>Restore a <see cref="Checkpoint"/>; output arrays keep their identity (values are copied in).</summary>
    public void Restore(object cp)
    {
        if (cp is not MoistureCheckpoint s || s.V != 1 || s.MLag.Length != cells.N) throw new ArgumentException("MoistureModel.restore: incompatible checkpoint");
        UnitSet c = cells;
        s.MLag.CopyTo(c.MLag, 0);
        s.LDew.CopyTo(c.LDew, 0);
        s.HE.CopyTo(c.HE, 0);
        s.Field.CopyTo(c.Field, 0);
        s.Afdrs.CopyTo(c.Afdrs, 0);
        s.Anomaly.CopyTo(c.Anomaly, 0);
        s.FuelTemp.CopyTo(c.FuelTemp, 0);
        s.AirT.CopyTo(c.AirT, 0);
        s.AirRH.CopyTo(c.AirRH, 0);
        s.Availability.CopyTo(Availability, 0);
        rain = [.. CopyRain(s.Rain)];
        tLastRain = s.TLastRain;
        kbdi = s.Kbdi;
        df = s.Df;
        lastTime = s.LastTime;
        initialised = s.Initialised;
        airOffsetT = s.AirOffset.DT;
        airOffsetTd = s.AirOffset.DTd;
        zS = s.ZS;
    }

    // Dates as JavaScript's Date gives them: the time is truncated toward zero to whole milliseconds.
    static DateOnly DayOf(double ms)
    {
        if (!double.IsFinite(ms)) throw new ArgumentException("Invalid time value");
        return DateOnly.FromDayNumber(UnixEpochDayNumber + FsConv.ToInt32(Math.Floor(Math.Truncate(ms) / 86400000)));
    }

    const int UnixEpochDayNumber = 719162;

    static string IsoDate(double ms) => DayOf(ms).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Local mean solar calendar date 'yyyy-mm-dd' of a unix ms time.</summary>
    static string LocalSolarDate(double ms, double lon) => IsoDate(ms + (lon / 15) * HourMs);

    // Date.parse of `${date}T00:00:00Z`; NaN for a text that is not a date. A day up to 31 runs into the next month.
    internal static double ParseDateMs(string date)
    {
        if (date.Length != 10 || date[4] != '-' || date[7] != '-') return double.NaN;
        if (!int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int y) || y < 1) return double.NaN;
        if (!int.TryParse(date.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int m) || m < 1 || m > 12) return double.NaN;
        if (!int.TryParse(date.AsSpan(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int d) || d < 1 || d > 31) return double.NaN;
        return (new DateOnly(y, m, 1).DayNumber - UnixEpochDayNumber + d - 1) * 86400000.0;
    }

    // Number.prototype.toFixed: the nearest, halves away from zero, from the exact value of the double.
    internal static string ToFixed(double x, int digits)
    {
        if (!double.IsFinite(x)) return x.ToString(CultureInfo.InvariantCulture);
        long bits = BitConverter.DoubleToInt64Bits(x);
        int exponent = (int)((bits >> 52) & 0x7ff);
        long mantissa = bits & 0xfffffffffffffL;
        if (exponent == 0) exponent = 1;
        else mantissa |= 1L << 52;
        exponent -= 1075;
        BigInteger n = mantissa * BigInteger.Pow(10, digits);
        if (exponent >= 0) n <<= exponent;
        else
        {
            BigInteger den = BigInteger.One << -exponent;
            n = (2 * n + den) / (2 * den);
        }
        string s = n.ToString(CultureInfo.InvariantCulture).PadLeft(digits + 1, '0');
        if (digits > 0) s = s[..^digits] + "." + s[^digits..];
        return x < 0 ? "-" + s : s;
    }
}
