// src/sim/simulation.ts, the tiers: building the atmosphere and the ember model, the Auto decision, a change of tier.
using Fs.Kernel.Air;
using Fs.Solver.Atmosphere;
using Fs.Solver.Embers;

namespace Fs.Solver.Sim;

using Atmos3d = Fs.Solver.Atmosphere.Atmosphere;
using ScenarioWeather = Fs.Solver.Scenario.Weather;

public sealed partial class Simulation
{
    AtmosBase BuildAtmosphere(QualityTier tier)
    {
        ScenarioData s = _scenario;
        WindEdit[] wind = Records.ActiveEdits(_records, _applied).Wind;
        _atmWindKey = WindKey(wind);
        AtmosBase a = Atmos3d.CreateAtmosphere(_terrain, s.TerrainHiRes, _fuel, _features, tier, s.Extent, s.Weather, _rngs.Atmosphere, new AtmosphereOptions
        {
            Coupling = _opts.Coupling,
            ScenarioStartMs = _startMs,
            WindEdits = wind,
        });
        // The atmosphere keeps the forecast for its static fields; its stamps come from wx.
        WeatherHour[] hs = _wx.Hours;
        double tMs = _startMs + _t * 1000;
        _stampIdx = Math.Max(0, Math.Min(ScenarioWeather.StampIndex(hs, tMs), hs.Length - 2));
        a.SetAmbient(hs[_stampIdx], hs[Math.Min(_stampIdx + 1, hs.Length - 1)]);
        a.SetTime(tMs);
        a.SetNightState(_night);
        if (_threads > 1 && a is Atmos3d full) full.Exec = AirExec.ParVec(_threads);
        // Engine info: the per-tier means start again with a new atmosphere.
        _engBase = new TierCounters(_perfSteps, AtmModuleMs(), _perfWall, _perfSim, _perfWall);
        _perfStats?.StartTier();
        return a;
    }

    /// <summary>The atmosphere is about to be rebuilt for another tier after the start: count it and say so.</summary>
    void NoteTierSwitch(double simT)
    {
        if (_perfStats is not { } stats) return;
        stats.NoteTierSwitch();
        stats.Event(PerfEventKind.Tier, simT,
            $"The atmosphere changed to {(_tierNow == QualityTier.Fast ? "the fast model" : "the detailed 3-D air")} at {EngineInfoText.FormatSimTime(simT)} of simulated time.");
    }

    EmberModel BuildEmbers(QualityTier tier)
    {
        var m = new EmberModel(_terrain, _fuel, new EmberModelOptions
        {
            MaxEmbers = _opts.MaxEmbersUser ?? SimParams.MaxEmbersByTier(tier),
            Tier = tier,
            Loft = SimParams.EmberLoft == EmberLoftMode.Briggs ? EmberLoft.Briggs : EmberLoft.Auto,
            OnLanding = _testHooks.EmberLanding,
        }, _rngs.Embers);
        m.SetEnvironment(EmberEnv());
        return m;
    }

    EmberEnvironment EmberEnv()
    {
        WeatherHour w = _env.Weather;
        return new EmberEnvironment
        {
            Weather = w,
            URidge = _env.URidge,
            Sep = _fire.Aux().Sep,
            Crest = _features.Crest,
            MountainPhenomena = _opts.MountainPhenomena,
            TemperatureC = w.Temperature,
            // Every scalar is always given: SetEnvironment merges with the previous one, and a key missing here would
            // survive a restore.
            NSquared = _diag is { } d && double.IsFinite(d.NSquared) && d.NSquared > 0 ? d.NSquared : 1e-4,
            ModelTopAGL = _tierNow != QualityTier.Fast ? _simOptions.AtmosTop : double.PositiveInfinity,
        };
    }

    /// <summary>
    /// The one decision that reads the wall clock: from the times of the first spin-up steps, keep the 3-D air or switch
    /// to the fast tier. True when it switched.
    /// </summary>
    bool AutoTuneDecide()
    {
        AutoTuneDecision d = EngineInfoText.AutoTuneDecision(_spinTimes[.._spinTimed], _duration);
        _autoTune = new SimPerfAutoTune { StepMs = d.StepMs, PredictedS = d.PredictedS, BudgetS = d.BudgetS, Chosen = d.Chosen, WarmupMeanMs = d.WarmupMeanMs };
        _perfStats?.Event(PerfEventKind.Tier, 0, EngineInfoText.AutoTuneEventText(d));
        if (d.Chosen != QualityTier.Fast) return false;
        _tierNow = QualityTier.Fast;
        _atm = BuildAtmosphere(QualityTier.Fast);
        _embers = BuildEmbers(QualityTier.Fast);
        UpdatePyrogenic();
        FireWinds();
        return true;
    }

    void FinishSpinUp()
    {
        if (_ready) return;
        _ready = true;
        _cp0 = MakeCheckpoint();
    }

    /// <summary>Record-driven tier change at time t: rebuild the atmosphere and embers, spin 900 s again (3-D tiers).</summary>
    void SwitchTier(QualityTier tier, double t)
    {
        if (tier == _tierNow) return;
        object emberState = _embers.Checkpoint();
        _tierNow = tier;
        NoteTierSwitch(t);
        _atm = BuildAtmosphere(tier);
        _embers = BuildEmbers(tier);
        _embers.Restore(emberState);
        if (_opts.MaxEmbersUser is null) _embers.SetMaxEmbers(SimParams.MaxEmbersByTier(tier));
        UpdatePyrogenic();
        if (tier == QualityTier.Fast) return;
        // The insolation of the last solar update (computed again after a restore, when there is none).
        double sunMs = double.IsFinite(_lastSunMs) ? _lastSunMs : _startMs + t * 1000;
        var sun = _lastSun ?? SolarAt(sunMs, false);
        if (_heatingOn) _atm.SetSurfaceHeating(sun, _env.Weather, _kbdi, _night);
        double s = 0;
        while (s < SimParams.SpinUpS - Eps)
        {
            double dt = Math.Min(Math.Min(_atm.MaxStableDt(), SimParams.DtMaxS), SimParams.SpinUpS - s);
            if (_opts.Coupling > 0) _atm.AddFireHeat(_terrain.Grid, _heatPrev, _crownPrev);
            _atm.Step(dt);
            s += dt;
        }
    }
}
