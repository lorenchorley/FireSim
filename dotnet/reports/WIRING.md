# What is left to connect

Each lane works alone, so some parts end at an interface with nothing behind it yet. This list is for the lane that connects them. Remove a line when it is done.

| From | To connect |
|---|---|
| Host | `SimHost` behind `IEngineCore` (`NotPortedEngineCore` throws today). Building a scenario must watch `IEngineCorePort.Stopping`. The two "could not encode/send" sentences of `engineWorker.ts` go there. Keep one copy of the memory estimate constants (`SessionEstimate.cs`, `Fs.Scenario`) |
| Host | Port `linkMeasure.ts` and `measureSession.ts` (they need the simulation) |
| Screens | The real engine and builder as another `IServiceSource`; `Codec.EncodeValue` in place of the stopgap `FrameEncoder` |
| Screens | Delete the stand-ins `Core/Units.cs`, `Rng.cs`, `Grids.cs`, `WeatherSeries.cs`, `MockWindDirection`; move `ScenarioRequest` and `BuildProgress` to `Fs.Scenario` |
| Setup | Register `ISetupData` (data plan, storage rows) and `ISetupDesktop` (desktop rows). Until then Setup says "The data plan is not available right now." |
| Setup | Replace the copies: demo sites, presets, replays, provider addresses, fire-cell rule, `formatBytes`, `isoDate`, haversine |
| Setup | Scripted `IShortLinkTransport` in `Fs.Web`, then switch on the 9 short-link browser tests; the shells register `NativeShortLinkTransport` |
| Setup | Browser tests still marked `fixme`: picture quality (4), data plan and saved areas, pasted place in a run |
| Simulation screen (statistics, model card) | Set `RunReports.Current` to an `IRunReport` (members in `RunReport.cs`) while a run is on screen; `DatasetTargets` calls the map's `datasetTargets`, `HeatPreview` its `heatPreview`, `CurrentWorkingMemory` gives the memory card |
| Data sets | A shell registers `IPhoneStorage` (storage report) with the `ISetupData` of Setup: one implementation should serve both |
| Mock | Port `mockDatasets.ts` (`Mock/MockDatasets.cs`) once the data-set statistics and the memory model are in C#; then the demo engine has an inventory and `/dev/u4` needs no recorded one |
| Shell | `FireSimApp.Open` awaits between "is it open?" and "add it": two quick taps add two overlays (`dotnet/e2e/model-card.spec.ts`, `fixme`). TypeScript opens one |
| Desktop | `ModelInfo` holds a copy of `modelCardWords` of `desktopDetail.ts`; `DebugStats` takes the desktop's words as text |
| Simulation screen | `MapOptions.Quality = SettingsModel.ResolveRenderQuality(...)`; marker of the user's position |
| Solver tests | The two Katoomba terrain cases, the Gospers replay and the determinism cases need the demo data loader; so do `katoomba.test.ts` and `replay.test.ts` of the moisture |
| All | A trimmed or AOT build (MAUI, WebAssembly) must keep the data types of `Fs.Solver`: the codec uses reflection |
| All | `InvariantGlobalization` is on: `String.Normalize` returns its input unchanged. Use `CompatForms.Plain` |
| Speed | Nothing of the solver has been timed since the prototype. `Model.cs` calls `FsConv.ToInt32` in its hot loop |
| Embers | `SetEnvironment` must get the simulation's own `uRidge` and `sep` arrays, not copies, else embers drift after about 60 s. The statistics call changes recorded state: call it at the same moments as the TypeScript |
| Air | Not compared one by one: the JSON call records of A12 to A14, `airView`, `fireWind`, `vcycle`, `relax`, `build`. They rest on whole runs (lane P8). `diagnostics()` returns the model's own `heatFlux` array, as in the TypeScript |
| Data | No bit comparison for demo fuel maps, remote canopy and downloads. Never run on Windows or Android. A reference cycle in the cache is written as null |
| Data | Some time-outs of the tests of `NswContextTests` are looser than in TypeScript, and an upper bound was dropped. The product's own limits are the same |
| Cliffs from a photo | Not connected to the screens or the map: `Fs.Cliffs/MAP.md` says what the map needs. The walls are a likeness, not a measurement (marks M5 and M6 missed): every screen that shows them says so, and the fire never uses them. The question before a photo is sent must keep saying what the `claude` program sends by itself |
| Every area | A browser test that opens all nine areas with the real engine, with a preset and with a historic day, and own coordinates, and checks the ground that was built (not only the name). The unit tests of `SetupModel` cover the choice only |
| Air views | `AirParticlesPanel`, `FrontSectionPanel`, `CompareRunsPanel`, `RunPlaybackBar` are on `/dev/air` and `/dev/compare` only: put them in the simulation screen (`SCREENS.md`, section V). `RunPlaybackBar` needs an `IStoredRun` over the snapshot store: `MemoryRun` has no size limit |
| Air views | The browser test "phone-light, the moving air follows the height band" fails: the page draws so slowly without a graphics card that it loses its server. Check it again in the Windows program, which has no server. Never measured on a real graphics card, in WebView2 or on Android |
| Map | `tsc -p dotnet/Fs.Map/tsconfig.json` is not part of the build: four wrong calls of `bridge.ts` were found only by lane V. Add it to the gate |
| Air, high tier | One recorded run with fire (900 s, Katoomba with its escarpment) matches on 1 and 4 threads. The recording is not committed: `node dotnet/ts-export/run.mjs export katoomba3-high --to 900 --dir p-katoomba3-high-900 --keep 60,300,600,900 --out <folder>`, then `FS_SIM_REC=<folder>` |
| Solver tests | Without `FS_FIRE_REC`, `FS_SIM_REC` and `FIX` the run comparisons are inconclusive, not failed: a gate must set them |
| Explanations | Every engine that the app makes sets `SimulationOptions.ExplainFactory = InsightEngine.Create`, else no card appears |
| Time zones | Times on cards and days of data were compared on Linux only. On Windows and Android, check that the zone "Australia/Sydney" is found: without it the cards are one hour off in summer (`Text.cs` of `Fs.Explain`, `Time.cs` and `Datasets.LocalDay`) |
| Solver tests | The replay of the explanations needs `FS_EXPLAIN_REC` (how to record: `dotnet/ts-export/explain`) |
| Desktop link | Each shell registers its `DesktopShell`. Port `desktop-real` and `host-browser` (e2e) once the host runs the real engine. The owner's phone check of the link comes before any change of its behaviour |
| Air tools, layers, wind panels | On `/dev/panels` only. To show them in `SimScreen`: one `MapPanelContext`, an `IPanelSession` over `SimSession`, the `Run` store fed from `SimSession.State`, the slots `map-legend`, `wind-detail`, `layers-panel`, `wind-panel`, `air-panel`, the map tap while a line is placed, Back and Escape |
| Air tools, layers, wind panels | Browser specs not carried over: `air-slice`, `airslice-panel`, `air-view`, `air-curtain-gpu`, `wind-detail*`, `wind-felt`, `wind-glyphs`, `wind-map`, `wind-motion`, and most of `layers`, `air-tool`, `wind-direction`: they need the real screen with calculated air |
| Map | `SceneView.JsMap` (U5) and `SceneView.Handle` (U3) are the same: keep one |

