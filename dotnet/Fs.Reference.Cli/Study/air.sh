#!/bin/bash
# air.sh make | run NAME TIER SIDE [CONSTANT=value ...] : the study of Fs.Reference/DESIGN.md section 12. Run it in dotnet/.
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
  sed -i 's/double cd = Math.Min(AtmosParams.CdMax, k \* k);/double cd = Study.D("CdTimes", 1) * Math.Min(AtmosParams.CdMax, k * k);/' $A/Grid.cs
  sed -i 's/double cs2v = csdz \* csdz;/double cs2v = csdz * csdz; if (Study.Length != 0) cs2h = cs2v = Study.L2(dx, dz, g.ZetaC[k] * J);/' $A/Dynamics.cs
  echo "constants read from the environment: $(grep -c 'Study\.' $A/Params.cs) in Params, $(grep -c 'Study\.' $A/Grid.cs) in Grid, $(grep -c 'Study\.' $A/Dynamics.cs) in Dynamics"
  dotnet build Fs.Reference.Cli -c Release -m:2 -p:RunAnalyzers=false -p:TreatWarningsAsErrors=false 2>&1 | grep -E "error|rror.s" | sort -u | head -20
elif [ "$1" = run ]; then
  name=$2 tier=$3 side=$4; shift 4; v=(); for a in "$@"; do v+=("S_$a"); done
  env "${v[@]}" dotnet "$STUDY/Fs.Reference.Cli/bin/Release/net11.0/Fs.Reference.Cli.dll" inflow "$name" "$tier" "$side"
fi
