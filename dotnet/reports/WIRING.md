# What is left to connect

Each lane works alone, so some parts end at an interface with nothing behind it yet. This list is for the lane that connects them. Remove a line when it is done.

| From | To connect |
|---|---|
| Host | Port `linkMeasure.ts` and `measureSession.ts` (they need the simulation) |
| Screens | Delete the stand-ins `Core/Units.cs`, `Core/Grids.cs`, `WeatherSeries.cs`, `MockWindDirection` once no lane uses them (the demo engine, the simulation screen, the air views and the desktop link still do); move `ScenarioRequest` and `BuildProgress` to `Fs.Scenario` (`LocalEngine.cs` translates them until then) |
| Simulation screen | `SetScenario` must ask for the aerial photo when the ground is real: `Frames.Encode(Host.Services.ScenarioSource == "real" ? new { scenario = Scenario, photo = true, demoSiteId = Host.DemoSiteId } : new { scenario = Scenario })`. Without it the map has no photo |
| Shells | Call `Assets.SetNodePublicDir` with the folder of the bundled data and `Cache.SetCacheFolder` before the first build, and serve `demo/<site>/imagery.*` to the page: `Fs.Web/Program.cs` shows how |
| Setup | Register `ISetupData` (data plan, storage rows) and `ISetupDesktop` (desktop rows). Until then Setup says "The data plan is not available right now." |
| Setup | Replace the copies: demo sites, presets, replays, provider addresses, fire-cell rule, `formatBytes`, `isoDate`, haversine |
| Setup | Scripted `IShortLinkTransport` in `Fs.Web`, then switch on the 9 short-link browser tests; the shells register `NativeShortLinkTransport` |
| Setup | Browser tests still marked `fixme`: picture quality (4), data plan and saved areas, pasted place in a run |
| Data sets | A shell registers `IPhoneStorage` (storage report) with the `ISetupData` of Setup: one implementation should serve both |
| Mock | Port `mockDatasets.ts` (`Mock/MockDatasets.cs`) once the data-set statistics and the memory model are in C#; then the demo engine has an inventory and `/dev/u4` needs no recorded one |
| Shell | `FireSimApp.Open` awaits between "is it open?" and "add it": two quick taps add two overlays (`dotnet/e2e/model-card.spec.ts`, `fixme`). TypeScript opens one |
| Desktop | `ModelInfo` holds a copy of `modelCardWords` of `desktopDetail.ts`; `DebugStats` takes the desktop's words as text |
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
| Air views | The browser test "phone-light, the moving air follows the height band" fails in the container: the page draws so slowly without a graphics card that it loses its server. In the Windows program, on a real graphics card, the same numbers were read in the simulation screen and are inside its limits. Never measured on Android |
| Map | `tsc -p dotnet/Fs.Map/tsconfig.json` is not part of the build: four wrong calls of `bridge.ts` were found only by lane V. Add it to the gate |
| Air, high tier | One recorded run with fire (900 s, Katoomba with its escarpment) matches on 1 and 4 threads. The recording is not committed: `node dotnet/ts-export/run.mjs export katoomba3-high --to 900 --dir p-katoomba3-high-900 --keep 60,300,600,900 --out <folder>`, then `FS_SIM_REC=<folder>` |
| Solver tests | Without `FS_FIRE_REC`, `FS_SIM_REC` and `FIX` the run comparisons are inconclusive, not failed: a gate must set them |
| Time zones | On Windows the zone is found by its Windows name. Compared with the IANA data for every hour of 1970 to 2035, that zone is one hour off from 26 Aug to 28 Oct 2000, from 25 Mar to 1 Apr 2006, and for 1 to 5 weeks around March or October of most years before 1996 (the summers of 1970 and 1971 too); it is right everywhere else. `Text.Clock`, `Datasets.LocalDay` and `Fs.App/Format.cs` follow it; `Time.cs` is right, it has a table. A "past day" of Setup can be that old. Let the three use the offset of `Time.cs` (its table moved down to `Fs.Solver`). `Fs.Desktop.Check zones` shows it. Not checked on Android |
| Solver tests | The replay of the explanations needs `FS_EXPLAIN_REC` (how to record: `dotnet/ts-export/explain`) |
| Desktop link | Each shell registers its `DesktopShell`. Port `desktop-real` and `host-browser` (e2e) once the host runs the real engine. The owner's phone check of the link comes before any change of its behaviour |
| Air tools, layers, wind panels | On `/dev/panels` only. To show them in `SimScreen`: one `MapPanelContext`, an `IPanelSession` over `SimSession`, the `Run` store fed from `SimSession.State`, the slots `map-legend`, `wind-detail`, `layers-panel`, `wind-panel`, `air-panel`, the map tap while a line is placed, Back and Escape |
| Air tools, layers, wind panels | Browser specs not carried over: `air-slice`, `airslice-panel`, `air-view`, `air-curtain-gpu`, `wind-detail*`, `wind-felt`, `wind-glyphs`, `wind-map`, `wind-motion`, and most of `layers`, `air-tool`, `wind-direction`: they need the real screen with calculated air |
| Map | `SceneView.JsMap` (U5) and `SceneView.Handle` (U3) are the same: keep one |
| Simulation screen | `IRunReport.CurrentWorkingMemory` is not given (no memory card): `MemoryModel` is in `Fs.Scenario`, which `Fs.App` does not reference |
| Simulation screen | Look at the aerial photo and its credit in a real run, for a demo area, for one's own place, and for a historic day |
