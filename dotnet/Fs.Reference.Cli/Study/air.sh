#!/bin/bash
# air.sh make | run NAME TIER SIDE [CONSTANT=value ...] | pulses NAME TIER CELL [CONSTANT=value ...] : the study of Fs.Reference/DESIGN.md section 12. Run it in dotnet/.
# make: a copy of the source in $STUDY, in which some constants of the application's air model are read from the environment (S_<name>). The product itself is not changed.
STUDY=${STUDY:-/tmp/air-study}
if [ "$1" = make ]; then
  rm -rf "$STUDY"; mkdir -p "$STUDY"; tar --exclude=node_modules --exclude=reports -cf - Directory.Build.props global.json BannedSymbols.txt Fs.Analyzers Fs.Kernel Fs.Solver Fs.Explain Fs.Reference Fs.Reference.Cli | tar -xf - -C "$STUDY"
  cd "$STUDY" || exit 1; A=Fs.Solver/Atmosphere
  cat > $A/Study.cs <<'C'
namespace Fs.Solver.Atmosphere;
public static class Study
{
    public static double D(string name, double value) => System.Environment.GetEnvironmentVariable("S_" + name) is { Length: > 0 } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : value;
    public static int I(string name, int value) => (int)D(name, value);
    public static readonly double Length = D("Length", 0);
    public static readonly double CapH = D("CapH", 1), CapV = D("CapV", 1);
    public static readonly bool Pieces = D("Pieces", 0) != 0;
    // How often the limit decides: cells in the plume, and of these the ones whose mixing of momentum and of heat, across and up, is cut
    public static readonly bool Evenly = D("Evenly", 0) != 0;
    public static double Released(double from, double to, double tau, double cross)
    {
        double E(double x) => FsMath.Exp(-x / tau);
        double G(double x) => x <= cross ? (x - tau * (1 - E(x))) / cross : 1 - tau / cross * (E(x - cross) - E(x));
        return cross > 0 ? G(to) - G(from) : E(from) - E(to);
    }
    static readonly long[] count = new long[7]; static double time;
    static Study() => System.AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        double n = System.Math.Max(1, count[0]); if (count[5] == 0) return;
        System.Console.WriteLine($"   mean step {time / count[5]:F1} s; mixing cut by the limit in the plume: momentum across {count[1] / n:P0}, up {count[2] / n:P0}; heat across {count[3] / n:P0}, up {count[4] / n:P0}; most pieces {count[6]}");
    };
    public static void Step(double dt) { time += dt; count[5]++; }
    public static void Cell(float th, double mh, double mv, double limH, double limV, double invPr)
    {
        if (!(th > 1)) return;
        count[0]++; if (mh > limH) count[1]++; if (mv > limV) count[2]++; if (System.Math.Min(mh, limH) * invPr > limH) count[3]++; if (System.Math.Min(mv, limV) * invPr > limV) count[4]++;
    }
    public static int PiecesOf(float[] K, double c)
    {
        float most = 0; foreach (float k in K) if (k > most) most = k;
        int n = System.Math.Max(1, (int)System.Math.Ceiling(most * c / 0.2)); if (n > count[6]) count[6] = n; return n;
    }
    public static double L2(double dx, double dz, double z)
    {
        double cell = Length > 0 ? Length : System.Math.Cbrt(dx * dx * dz), far = AtmosParams.SmagCs * cell, wall = 0.4 * (z + 0.1);
        return 1 / (1 / (far * far) + 1 / (wall * wall));
    }
}
C
  for n in SmagCs SmagLimit Prandtl FireAlphaMin ProjTol NudgeTauS ThetaCap AtmosTop DtMax DtMin MinCellSize PyroK PyroSourceTauS; do
    sed -i -E "s/public const double $n = ([^;]*);/public static readonly double $n = Study.D(\"$n\", \1);/" $A/Params.cs; done
  for n in ProjExtraCycles DaviesSteps; do sed -i -E "s/public const int $n = ([^;]*);/public static readonly int $n = Study.I(\"$n\", \1);/" $A/Params.cs; done
  sed -i -E 's/(Standard = new\(\) \{ )NTier = 45, Levels = 20, Dz1 = 30, VCycles = 1/\1NTier = Study.I("NTier", 45), Levels = Study.I("Levels", 20), Dz1 = Study.D("Dz1", 30), VCycles = Study.I("VCycles", 1)/' $A/Params.cs
  sed -i -E 's/(High = new\(\) \{ )NTier = 60/\1NTier = Study.I("NTierHigh", 60)/' $A/Params.cs
  sed -i 's/double cd = Math.Min(AtmosParams.CdMax, k \* k);/double cd = Study.D("CdTimes", 1) * Math.Min(AtmosParams.CdMax, k * k);/' $A/Grid.cs
  sed -i 's/double cs2v = csdz \* csdz;/double cs2v = csdz * csdz; if (Study.Length != 0) cs2h = cs2v = Study.L2(dx, dz, g.ZetaC[k] * J);/' $A/Dynamics.cs
  sed -i 's#double limH = (AtmosParams.SmagLimit \* dx \* dx) / dt;#double limH = Study.CapH * (AtmosParams.SmagLimit * dx * dx) / dt; Study.Step(dt);#; s#double limV = (AtmosParams.SmagLimit \* dz \* dz) / dt;#double limV = Study.CapV * (AtmosParams.SmagLimit * dz * dz) / dt;#' $A/Dynamics.cs
  sed -i 's#^\( *\)double a = cs2h \* r;#\1double a = cs2h * r; Study.Cell(th[o], a, cs2v * r, limH, limV, invPr);#' $A/Dynamics.cs
  sed -i 's#^\( *\)double c = dt / (dx \* dx);#\1double c = dt / (dx * dx);\n        if (Study.Pieces \&\& Study.PiecesOf(K, c) is > 1 and var pieces) { var from = src.AsSpan(0, nxF * nyF * nzF).ToArray(); for (int p = 0; p < pieces; p++) { DiffuseH(g, dt / pieces, K, from, dst, nxF, nyF, nzF, ox, oy, oz); dst.AsSpan(0, from.Length).CopyTo(from); } return; }#' $A/Dynamics.cs
  # Order 2: the heat of a cell starts evenly over the time that the front needs to cross the cell, instead of all at once
  F=Fs.Solver/Fire/Spread/FireSpreadModel.Arrival.cs
  sed -i 's#^\( *\)double end = tA + HP.CutoffTau \* tau;#\1double cross = Fs.Solver.Atmosphere.Study.Evenly \&\& tA > 0 ? _h / Math.Max(1e-3, FsConv.D(f.Ros[k]) ) : 0;\n\1double end = tA + HP.CutoffTau * tau + cross;#; s#(FsMath.Exp(-(aa - tA) / tau) - FsMath.Exp(-(bb - tA) / tau))#Fs.Solver.Atmosphere.Study.Released(aa - tA, bb - tA, tau, cross)#' $F
  echo "constants read from the environment: $(grep -c 'Study\.' $A/Params.cs) in Params, $(grep -c 'Study\.' $A/Grid.cs) in Grid, $(grep -c 'Study\.' $A/Dynamics.cs) in Dynamics"
  dotnet build Fs.Reference.Cli -c Release -m:2 -p:RunAnalyzers=false -p:TreatWarningsAsErrors=false 2>&1 | grep -E "error|rror.s" | sort -u | head -20
elif [ "$1" = run ] || [ "$1" = pulses ]; then
  what=inflow; [ "$1" = pulses ] && what=pulses
  name=$2 tier=$3 side=$4; shift 4; v=(); for a in "$@"; do v+=("S_$a"); done
  env "${v[@]}" dotnet "$STUDY/Fs.Reference.Cli/bin/Release/net11.0/Fs.Reference.Cli.dll" $what "$name" "$tier" "$side"
fi
