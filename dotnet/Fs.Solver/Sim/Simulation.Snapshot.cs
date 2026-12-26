// src/sim/simulation.ts, the pictures: the state view, the statistics, the snapshots and the engine information.
using Fs.Solver.Atmosphere;
using Fs.Solver.Embers;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Scenario;

namespace Fs.Solver.Sim;

using Atmos3d = Fs.Solver.Atmosphere.Atmosphere;
using FireStatistics = Fs.Solver.Sim.Stats;
using ScenarioWeather = Fs.Solver.Scenario.Weather;

public sealed partial class Simulation
{
    /// <summary>Perf counters when the atmosphere of the current tier was built (per-tier means).</summary>
    readonly record struct TierCounters(int Steps, double AtmMs, double StepMs, double Sim, double Wall);

    /// <summary>The last outer step (s).</summary>
    double _lastDt = double.NaN;
    /// <summary>Spread models of the working fuel map (reset by fuel changes) and the heath option they were made with.</summary>
    (HeathModel Heath, SpreadModelUse[] List)? _spreadUse;
    double _weatherStampS = double.NaN;
    TierCounters _engBase;
    /// <summary>Last memory measurement and its wall time (refreshed at most every 30 s).</summary>
    EngineMemoryInfo? _memInfo;
    double _memWall = double.NegativeInfinity;
    (double Wall, double Sim) _lastSnapPerf;

    /// <summary>The atmosphere's speed of the slope flow, signed along the fall line by the sign of the surface heat flux.</summary>
    float[] SignedSlopeFlow(AtmosDiagnostics d)
    {
        float[] sf = d.SlopeFlow;
        float[] qh = d.HeatFlux;
        float[] @out = _slopeFlowSigned;
        if (sf.Length != @out.Length || qh.Length != @out.Length) return sf;
        for (int k = 0; k < @out.Length; k++) @out[k] = qh[k] < 0 ? -sf[k] : sf[k];
        return @out;
    }

    /// <summary>
    /// The wind direction changes the explain engine may count at step time: those made before it
    /// (min(madeAt ?? time, time) &lt; time). A pure function of the records and time, so a replay says the same.
    /// </summary>
    (double? FromMs, IReadOnlyList<SimWindChange>? Changes) WindKnown(double time)
    {
        List<WindDirectionEdit>? known = null;
        for (int i = 0; i < _records.Count; i++)
        {
            if (_records.GetAt(i).Value.Body is not RecordBody.Edit { ScenarioEdit: WindDirectionEdit e }) continue;
            if (WindDirection.WindRerunFrom(e) >= time - Eps) continue;
            known ??= [];
            // A later record with the id of an earlier one replaces it and goes to the end.
            int at = known.FindIndex(x => x.Id == e.Id);
            if (at >= 0) known.RemoveAt(at);
            known.Add(e);
        }
        if (known is null) return (null, null);
        string key = TurnKey(known);
        if (key != _wkKey)
        {
            _wkKey = key;
            double? from = WindDirection.WindOverrideFrom(known);
            _wkFromMs = from is double f ? _startMs + f * 1000 : null;
            _wkChanges = WindDirection.UserWindChanges(_scenario.Weather, _startMs, known, tMs => ScenarioWeather.WeatherAt(_scenario.Weather, tMs).WindSpeed10);
        }
        return (_wkFromMs, _wkChanges);
    }

    SimStateView View(double time)
    {
        SpreadEnvironment env = _env;
        FireSpreadModel fire = _fire;
        AtmosDiagnostics d = _diag ?? _atm.Diagnostics();
        _diag = d;
        EmberStats emberStats = _embers.Stats().Base;
        (FireField field, FireAux aux) = fire.Shown();
        float[] slopeFlow = SignedSlopeFlow(d);
        (double? fromMs, IReadOnlyList<SimWindChange>? changes) = WindKnown(time);
        return new SimStateView
        {
            Time = time,
            Terrain = _terrain,
            Derived = _derived,
            Features = _features,
            Fuel = _fuel,
            Fire = field,
            Aux = aux,
            Moisture = _moisture.Field,
            MoistureAfdrs = _moisture.Afdrs,
            MoistureAnomaly = _moisture.Anomaly,
            Availability = _moisture.Availability,
            WindU = env.WindU,
            WindV = env.WindV,
            WindBgU = env.WindBgU,
            WindBgV = env.WindBgV,
            FireIndU = env.FireIndU,
            FireIndV = env.FireIndV,
            URidge = env.URidge,
            SurfaceHeatFlux = d.HeatFlux,
            SlopeFlowS = slopeFlow,
            AirT = env.AirT,
            AirRH = _moisture.AirRH,
            Weather = env.Weather,
            Series = _scenario.Weather,
            WindOverrideFromMs = fromMs,
            WindUserChanges = changes,
            DroughtFactor = _droughtFactor,
            Kbdi = _kbdi,
            SunElevation = env.SunElevation,
            LmstHour = env.LmstHour,
            CloudFrac = env.CloudFrac,
            Night = _night,
            SpotFires = _spots,
            EmberStats = emberStats,
            AtmosDiag = d,
            Tier = _tierNow,
            Coupling = _opts.Coupling,
            FactorsAt = k => fire.FactorsAt(k),
            EvaluateCell = k => fire.EvaluateCell(k, env),
            HeadOnceNothingBurns = _headFire == HeadFireRule.AsInTypeScript ? null : () =>
            {
                FireStats fs = FireStatistics.FireStats(field, aux, time, k => HeadFire.SpeedNow(fire, env, field, k));
                return (fs.HeadIndex, fs.HeadRos);
            },
        };
    }

    SimStats MakeStats()
    {
        (FireField f, FireAux aux) = _fire.Shown();
        FireStats fs = FireStatistics.FireStats(f, aux, _t, _headFire == HeadFireRule.AsInTypeScript ? null : k => HeadFire.SpeedNow(_fire, _env, f, k));
        EmberStats es = _embers.Stats().Base;
        WeatherHour w = WeatherNow(_startMs + _t * 1000);
        double u10kmh = 3.6 * w.WindSpeed10;
        string rating = "No rating";
        try
        {
            rating = Fbi.AfdrsFbi(_fbiFuel, w, _lon, _droughtFactor, _kbdi).Rating;
        }
        catch (Exception)
        {
            // keep the default
        }
        double wallPerMin = _snapSim > 0 ? _snapWall / _snapSim * 60 : 0;
        return new SimStats
        {
            Time = _t,
            BurntAreaHa = fs.BurntAreaHa,
            BurningCells = fs.BurningCells,
            PerimeterKm = fs.PerimeterKm,
            MaxRos = fs.MaxRos,
            MaxIntensity = fs.MaxIntensity,
            HeadDir = fs.HeadDir,
            HeadRos = fs.HeadRos,
            ActiveEmbers = _opts.Embers ? es.Active : 0,
            SpotFires = _spots.Count,
            EmbersLeftDomain = es.LeftDomain,
            ConvectiveNumber = fs.ConvectiveNumber,
            Weather = w,
            DeadFuelMoistureMean = FireStatistics.MoistureMean(_moisture.Field, f, aux.FrontDist, fs.BurntCells > 0),
            Ffdi = Mcarthur.Ffdi(w.Temperature, w.RelativeHumidity, u10kmh, _droughtFactor),
            FireDangerRating = rating,
            MsPerSimMinute = wallPerMin,
        };
    }

    /// <summary>Hand a snapshot to the receiver (bookkeeping for run-end snapshots and coalescing).</summary>
    void EmitSnapshot(SimSnapshot snap)
    {
        _lastSnapT = snap.Time;
        _lastSnapWall = _clock();
        _hooks.Snapshot?.Invoke(snap);
    }

    /// <summary>Skip this cadence snapshot? (The first of every keyframe window is always kept.)</summary>
    bool CoalesceNow()
    {
        if (_minSnapshotWallMs <= 0) return false;
        const double K = SimParams.KeyframeIntervalS;
        if (Math.Floor(_t / K + Eps) > Math.Floor(Math.Max(_lastSnapT, 0) / K + Eps)) return false;
        return _clock() - _lastSnapWall < _minSnapshotWallMs;
    }

    /// <summary>
    /// The host calls this when a run completes or is paused: if the newest snapshot the receiver holds is older than the
    /// time reached, one is emitted for exactly that time. No side effect on the simulation. True when emitted.
    /// </summary>
    public bool EmitRunEnd()
    {
        if (!_ready || _hooks.Snapshot is null) return false;
        // Nothing to add when the receiver has this time already, or in the middle of a silent replay.
        if (_t <= _lastSnapT + Eps || _t < _suppressUntil - Eps) return false;
        EmitSnapshot(MakeSnapshot(true));
        return true;
    }

    SimSnapshot MakeSnapshot(bool runEnd)
    {
        // Wall time per simulated minute over the last snapshot interval.
        double wall = _perfWall;
        double sim = _perfSim;
        _snapWall = wall - _lastSnapPerf.Wall;
        _snapSim = sim - _lastSnapPerf.Sim;
        _lastSnapPerf = (wall, sim);
        FireField f = _fire.Shown().Field;
        GridSpec grid = f.Grid.Copy();
        grid.Origin = grid.Origin.Copy();
        var fire = new FireField
        {
            Grid = grid,
            ArrivalTime = Copy(f.ArrivalTime),
            BurnState = Copy(f.BurnState),
            Ros = Copy(f.Ros),
            Intensity = Copy(f.Intensity),
            FlameHeight = Copy(f.FlameHeight),
            SpreadDir = Copy(f.SpreadDir),
            Driver = Copy(f.Driver),
            Phase = Copy(f.Phase),
        };
        FireAux aux = _fire.Aux();
        var layers = new OrderedDictionary<string, float[]>(StringComparer.Ordinal)
        {
            ["vls"] = Copy(aux.Vls),
            ["attach"] = Copy(aux.Attach),
            ["trench"] = Copy(_features.Trench),
            ["landing"] = _opts.Embers ? (runEnd ? _embers.PeekLanding() : Copy(_embers.Overlays().Landing)) : new float[_n],
        };
        if (_explain.Layers().TryGetValue("dmz", out float[]? dmz)) layers["dmz"] = Copy(dmz);
        _derivedFields?.AddLayers(layers);
        // The air's own time travels with it: the picture can be composed from an older keyframe.
        AtmosphereView atmosphere = _atm.View().Copy();
        atmosphere.Time = _t;
        double cells = (double)atmosphere.Grid.Nx * atmosphere.Grid.Ny * Math.Max(1, atmosphere.Nz);
        bool decimated = cells > SimParams.AtmosViewMaxCells;
        if (decimated) atmosphere = DecimateView(atmosphere);
        EmberParticles embers = _opts.Embers ? _embers.Particles() : new EmberParticles { Count = 0, Data = [] };
        Insight[] insights = _pendingInsights.ToArray();
        _pendingInsights = [];
        SimStats stats = MakeStats();
        float[] moisture = Copy(_moisture.Field);
        SpotFire[] spots = CopySpots(_spots).ToArray();
        // The wind the fire feels: a pure read of the fire-grid wind the spread model was last given.
        FireWindRaster fireWind = FireWindPublish.PublishFireWind(_terrain.Grid, _env.WindU, _env.WindV, _t);
        return new SimSnapshot
        {
            Time = _t,
            Fire = fire,
            Moisture = moisture,
            Atmosphere = atmosphere,
            Embers = embers,
            SpotFires = spots,
            Stats = stats,
            Insights = insights,
            Layers = layers,
            FireWind = fireWind,
            Engine = BuildEngineInfo(stats, decimated),
        };
    }

    static T[] Copy<T>(T[] a) => a.AsSpan().ToArray();

    /// <summary>Wall ms spent in the atmosphere module so far.</summary>
    double AtmModuleMs() => _perfMods.GetValueOrDefault("atmosphere") + _perfMods.GetValueOrDefault("surfaceWind") + _perfMods.GetValueOrDefault("fireHeat");

    /// <summary>What the engine really runs now (SimSnapshot.engine), read from the modules.</summary>
    EngineInfo BuildEngineInfo(SimStats stats, bool viewDecimated)
    {
        AtmosBase atm = _atm;
        AtmosGrid g = atm.Grid;
        GridSpec fg = _terrain.Grid;
        bool fast = _tierNow == QualityTier.Fast;
        double? dt = double.IsFinite(_lastDt) && _lastDt > 0 ? _lastDt : null;
        // The tier in force: the last applied quality record (a change during the run), else how it was chosen at the start.
        double? changedAt = null;
        for (int i = _applied.Count - 1; i >= 0; i--)
        {
            if (_records.TryGetValue(_applied[i], out SimRecord? r) && r.Body is RecordBody.Quality)
            {
                changedAt = r.Time;
                break;
            }
        }
        TierCause cause = changedAt is not null ? TierCause.Changed
            : _tierReq != TierRequest.Auto ? TierCause.Requested
            : _autoTune is not null ? TierCause.AutoTune
            : !_ready && _spinTotal > 0 ? TierCause.AutoPending
            : TierCause.AutoDefault;
        EngineAutoTune? autoTune = _autoTune is { } a
            ? new EngineAutoTune
            {
                StepMs = a.StepMs, PredictedS = a.PredictedS, BudgetS = a.BudgetS, Chosen = a.Chosen,
                Steps = SimParams.AutoTuneSteps, WarmupSteps = SimParams.AutoTuneWarmupSteps, WarmupMeanMs = a.WarmupMeanMs,
            }
            : null;
        // Per-tier means since this tier's atmosphere was built.
        TierCounters b = _engBase;
        int steps = _perfSteps - b.Steps;
        double wall = _perfWall - b.Wall;
        double sim = _perfSim - b.Sim;
        // The level set's CFL bound of its last sub-step (no front: no sub-step).
        double bound = _fire.LevelSet.BandCount > 0 && double.IsFinite(_fire.LevelSet.LastBound) ? _fire.LevelSet.LastBound : double.NaN;
        HeathModel heath = FireModelOptions.GetFireModelOptions().HeathModel;
        if (_spreadUse is null || _spreadUse.Value.Heath != heath) _spreadUse = (heath, EngineInfoText.SpreadModelUse(_fuel.Type, _fuel.FuelClass, heath));
        if (!double.IsFinite(_weatherStampS)) _weatherStampS = EngineInfoText.MedianStampS(_scenario.Weather);
        double now = _clock();
        if (now - _memWall >= EngineInfoText.MemoryRefreshWallMs || _memInfo is null)
        {
            try
            {
                _memInfo = EngineInfoText.EngineMemory(MemoryReport(), _t);
            }
            catch (Exception)
            {
                _memInfo = null; // as the TypeScript: the figure is left out
            }
            _memWall = now;
        }
        TransportParams ep = _embers.Params.Transport;
        SpreadParams spread = SpreadParams.Default;
        EnginePerfInfo? perf = _perfStats?.Report(new PerfReportInput
        {
            NowMs = now, StepStartMs = _stepStartMs, SpinUpWallS = _perfInit.GetValueOrDefault("spinUp") / 1000, BurningCells = stats.BurningCells,
        });
        return new EngineInfo
        {
            Tier = _tierNow,
            TierRequested = _tierReq,
            TierCause = cause,
            TierReason = EngineInfoText.TierReasonText(_tierNow, cause, autoTune, changedAt, _duration),
            AutoTune = autoTune,
            TierChangedAt = changedAt,
            Atmosphere = new EngineAtmosphereInfo
            {
                Kind = fast ? AtmosphereEngineKind.Diagnostic : AtmosphereEngineKind.ThreeD,
                Nx = g.Nx,
                Ny = g.Ny,
                Nz = g.Nz,
                DxM = g.Dx,
                DzFirstM = g.Dz1,
                TopM = g.Hp,
                Stretch = g.Stretch,
                CurrentStepS = dt,
                MeanStepMs = steps > 0 ? (AtmModuleMs() - b.AtmMs) / steps : null,
                SpunUp = atm.SpunUp,
                UpperAir = _diag?.UpperAirSource ?? _scenario.Weather.UpperAirSource ?? UpperAirSource.None,
                ViewDecimated = viewDecimated,
            },
            Fire = new EngineFireInfo
            {
                Nx = fg.Nx,
                Ny = fg.Ny,
                CellM = fg.CellSize,
                CurrentSubStepS = double.IsFinite(bound) && dt is double step ? Math.Min(bound, step) : null,
                MaxSpreadRate = spread.LevelSet.RosMaxMs,
                ForestHeadCapMs = spread.ForestCapMh / 3600,
                ValidSlopeDeg = (spread.Validation.HeadSlopeMinDeg, spread.Validation.HeadSlopeMaxDeg),
            },
            Embers = new EngineEmberInfo
            {
                On = _opts.Embers,
                Active = stats.ActiveEmbers,
                Max = MaxEmbersNow(),
                StepS = _opts.Embers ? dt : null,
                SubStepMinS = ep.DtMin,
                SubStepMaxS = ep.DtMax,
                Classes = [.. EmberConstants.EmberClasses],
            },
            Cadence = new EngineCadenceInfo
            {
                DisplayStepS = SnapshotStep(),
                SolverMaxStepS = _opts.MaxStepS,
                SolverBoundS = fast ? atm.MaxStableDt() : SimParams.DtMaxS,
                SolverFloorS = fast ? atm.MaxStableDt() : AtmosParams.DtMin,
                MoistureUpdateS = SimParams.SolarIntervalS,
                DetectorsS = SimParams.MinuteS,
                CheckpointS = SimParams.CheckpointIntervalS,
                CheckpointRing = SimParams.CheckpointRing,
                WeatherStampS = _weatherStampS,
                WeatherInterpolation = "linear",
            },
            Run = new EngineRunInfo
            {
                Seed = _simOptions.Seed,
                Deterministic = true,
                SimSecondsPerWallSecond = wall > 50 && sim > 0 ? sim / (wall / 1000) : null,
                Steps = _perfSteps,
                MeanStepMs = steps > 0 ? (_perfWall - b.StepMs) / steps : null,
                Checkpoints = _ring.Count + (_cp0 is null ? 0 : 1),
                CheckpointBytes = CheckpointBytes(),
                SpinUpS = fast ? 0 : SimParams.SpinUpS,
            },
            Models = new EngineModelsInfo
            {
                Spread = _spreadUse.Value.List.Select(m => new SpreadModelUse { Family = m.Family, Model = m.Model, Cells = m.Cells, Share = m.Share }).ToArray(),
                Coupling = _opts.Coupling,
                MountainPhenomena = _opts.MountainPhenomena,
                EmbersOn = _opts.Embers,
                Pyrogenic = _env.PyrogenicOn,
                HeathModel = heath,
            },
            Memory = _memInfo is null ? null : new EngineMemoryInfo
            {
                MeasuredAt = _memInfo.MeasuredAt,
                Parts = _memInfo.Parts.Select(p => new MemoryPart { Name = p.Name, Bytes = p.Bytes }).ToArray(),
                TotalBytes = _memInfo.TotalBytes,
            },
            Perf = perf,
        };
    }

    /// <summary>Halve the horizontal resolution of an atmosphere view (block means of 2 x 2 columns).</summary>
    public static AtmosphereView DecimateView(AtmosphereView v)
    {
        GridSpec g = v.Grid;
        int nx2 = (g.Nx + 1) / 2;
        int ny2 = (g.Ny + 1) / 2;
        int nz = v.Nz;
        int plane2 = nx2 * ny2;
        void Down2(ReadOnlySpan<float> f, Span<float> @out)
        {
            for (int j = 0; j < ny2; j++)
            {
                for (int i = 0; i < nx2; i++)
                {
                    double s = 0;
                    int c = 0;
                    for (int dj = 0; dj < 2; dj++)
                    {
                        for (int di = 0; di < 2; di++)
                        {
                            int ii = 2 * i + di;
                            int jj = 2 * j + dj;
                            if (ii < g.Nx && jj < g.Ny)
                            {
                                s += FsConv.D(f[jj * g.Nx + ii]);
                                c++;
                            }
                        }
                    }
                    @out[j * nx2 + i] = c != 0 ? (float)(s / c) : 0;
                }
            }
        }
        float[] Plane(float[] f)
        {
            var @out = new float[plane2];
            Down2(f, @out);
            return @out;
        }
        float[] Volume(float[] f)
        {
            if (f.Length == 0 || nz == 0) return Copy(f);
            var @out = new float[plane2 * nz];
            int plane = g.Nx * g.Ny;
            for (int l = 0; l < nz; l++) Down2(f.AsSpan(l * plane, plane), @out.AsSpan(l * plane2, plane2));
            return @out;
        }
        GridSpec grid = g.Copy();
        grid.Nx = nx2;
        grid.Ny = ny2;
        grid.CellSize = g.CellSize * 2;
        grid.X0 = g.X0 + g.CellSize / 2;
        grid.Y0 = g.Y0 + g.CellSize / 2;
        // Block means keep a terrain-following view consistent, so layout, kind, top, datum and time carry over.
        return new AtmosphereView
        {
            Grid = grid,
            Nz = nz,
            Levels = Copy(v.Levels),
            Layout = v.Layout,
            Kind = v.Kind,
            TopM = v.TopM,
            BaseM = v.BaseM,
            Time = v.Time,
            TerrainHeight = Plane(v.TerrainHeight),
            SurfaceU = Plane(v.SurfaceU),
            SurfaceV = Plane(v.SurfaceV),
            U = Volume(v.U),
            V = Volume(v.V),
            W = Volume(v.W),
            ThetaAnomaly = Volume(v.ThetaAnomaly),
            Smoke = Volume(v.Smoke),
        };
    }
}
