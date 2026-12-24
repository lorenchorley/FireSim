using static Fs.Reference.Air.Physics;

namespace Fs.Reference.Air;

/// <summary>
/// Chooses the air step from a measured error (DESIGN.md 2.8): now and then a step is made twice, once whole and once as two halves. The difference over 3 is
/// the error of the halves (order 2). A step above the tolerance is not kept.
/// </summary>
public sealed class StepControl(AirSolver air, double speedTolerance, double thetaTolerance, double firstStep, int every = 8)
{
    public double Dt { get; private set; } = firstStep;
    public int Rejected { get; private set; }
    public double LastError { get; private set; }

    /// <summary>Largest step the advection and viscosity schemes allow now.</summary>
    public double StabilityLimit()
    {
        var (u, v, w) = air.MaxSpeed();
        var g = air.G;
        double dz = double.PositiveInfinity;
        foreach (double d in g.DZ) dz = Math.Min(dz, d);
        double rate = air.LargestAdvectiveRate();
        double visc = air.LargestViscosity * 2 * (1 / (g.Dx * g.Dx) + (g.Ny == 1 ? 0 : 1 / (g.Dy * g.Dy)) + 1 / (dz * dz)) * (air.Options.FilterLength > 0 ? 1 / air.Options.TurbulentPrandtl : 1);
        return Math.Min(rate > 0 ? 1.0 / rate : double.PositiveInfinity, visc > 0 ? 1.0 / visc : double.PositiveInfinity);
    }

    int since;

    /// <summary>Advance to the time given, with a step that ends on it.</summary>
    public void AdvanceTo(double end, CancellationToken stop = default)
    {
        while (air.Time < end - 1e-9)
        {
            stop.ThrowIfCancellationRequested();
            Dt = Math.Min(Dt, StabilityLimit());
            double left = end - air.Time, dt = left <= Dt ? left : left < 2 * Dt ? left / 2 : Dt;
            if (since++ % every != 0) { air.Step(dt); continue; }
            var error = air.StepMeasured(dt);
            LastError = Math.Max(error.Speed / speedTolerance, error.Theta / thetaTolerance);
            if (!double.IsFinite(LastError)) throw new InvalidOperationException($"the air run is no longer finite at {air.Time} s");
            double factor = LastError > 0 ? Math.Clamp(0.9 * Math.Pow(LastError, -1.0 / 3), 0.5, 1.5) : 1.5;
            if (LastError > 1) { air.UndoMeasured(); Rejected++; since = 0; }
            Dt = dt * factor;
        }
    }
}

public sealed partial class AirSolver
{
    double[][]? kept, whole;
    double keptTime;

    /// <summary>Largest |u|/dx + |v|/dy + |vertical speed through the levels|/dz.</summary>
    public double LargestAdvectiveRate()
    {
        var rows = new double[G.Ny];
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
            {
                double most = 0;
                for (int k = 0; k < G.Nz; k++)
                {
                    int o = G.At(0, j, k); double iz = 1 / G.DZ[k];
                    for (int i = 0; i < G.Nx; i++, o++)
                        most = Math.Max(most, Math.Abs(u[o]) / G.Dx + (twoD ? 0 : Math.Abs(v[o]) / G.Dy) + Math.Max(Math.Abs(om[o]), k + 1 < G.Nz ? Math.Abs(om[o + G.RowStride]) : 0) / (db[o] + md[o]) * iz);
                }
                rows[j] = most;
            }
        });
        double r = 0;
        foreach (double x in rows) r = Math.Max(r, x);
        return r;
    }

    /// <summary>One step made whole and as two halves; the halves are kept. Returns the largest estimated error of speed (m/s) and potential temperature (K).</summary>
    public (double Speed, double Theta) StepMeasured(double dt)
    {
        kept ??= [new double[G.Size], new double[G.Size], new double[G.Size], new double[G.Size], new double[G.Size]];
        whole ??= [new double[G.Size], new double[G.Size], new double[G.Size], new double[G.Size]];
        double[][] now = [mu, mv, mw, md, mt];
        for (int n = 0; n < 5; n++) Array.Copy(now[n], kept[n], G.Size);
        keptTime = Time;
        Step(dt);
        double[][] view = [u, v, w, th];
        for (int n = 0; n < 4; n++) Array.Copy(view[n], whole[n], G.Size);
        for (int n = 0; n < 5; n++) Array.Copy(kept[n], now[n], G.Size);
        Diagnose();
        Step(dt / 2); Step(dt / 2);
        Time = keptTime + dt; Steps -= 2;
        double speed = 0, theta = 0;
        for (int j = 0; j < G.Ny; j++)
            for (int k = 0; k < G.Nz; k++)
            {
                int o = G.At(0, j, k);
                for (int i = 0; i < G.Nx; i++, o++)
                {
                    speed = Math.Max(speed, Math.Max(Math.Abs(u[o] - whole[0][o]), Math.Max(Math.Abs(v[o] - whole[1][o]), Math.Abs(w[o] - whole[2][o]))));
                    theta = Math.Max(theta, Math.Abs(th[o] - whole[3][o]));
                }
            }
        return (speed / 3, theta / 3);
    }

    /// <summary>Go back to the start of the last measured step.</summary>
    public void UndoMeasured()
    {
        double[][] now = [mu, mv, mw, md, mt];
        for (int n = 0; n < 5; n++) Array.Copy(kept![n], now[n], G.Size);
        Time = keptTime; Steps--;
        Diagnose();
    }
}
