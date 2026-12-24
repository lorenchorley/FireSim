// src/atmosphere/massConsistent.ts: the mass-consistent background wind over the terrain.
namespace Fs.Solver.Atmosphere;

public sealed class ResolvedWindEdit
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Radius { get; set; }
    public required double Speed { get; set; }
    public required double Dir { get; set; }
    public required double StartMs { get; set; }
}

public sealed class BgWind
{
    public required double Time { get; set; }
    public required BackgroundProfile Profile { get; set; }
    public required float[] U { get; set; }
    public required float[] V { get; set; }
    public required float[] W { get; set; }
    public required float[] Uc { get; set; }
    public required float[] Vc { get; set; }
    public required float[] Wc { get; set; }
    public required double[] Phi { get; set; }
    public required double AlphaV { get; set; }
    public required SolveResult Result { get; set; }
}

public static class MassConsistent
{
    public static ResolvedWindEdit[] ResolveWindEdits(WindEdit[] edits, double scenarioStartMs) => throw new NotImplementedException();
    public static void SetGroundW(AtmosGrid g, float[] u, float[] v, float[] w) => throw new NotImplementedException();
    public static void FacesToCentres(AtmosGrid g, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc) => throw new NotImplementedException();
}

public sealed class MassConsistentSolver
{
    public AtmosGrid G { get; }
    public EllipticSolver Solver { get; }

    public MassConsistentSolver(AtmosGrid g) => throw new NotImplementedException();

    public void FirstGuess(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, float[] u, float[] v, float[] w) => throw new NotImplementedException();
    public BgWind Solve(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, double[]? warm) => throw new NotImplementedException();
    public BgWind FromPotential(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, double[] phi) => throw new NotImplementedException();
}
