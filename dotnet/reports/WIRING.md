# What is left to connect

Each lane works alone, so some parts end at an interface with nothing behind it yet. This list is for the lane that connects them. Remove a line when it is done.

| From | To connect |
|---|---|
| Host | On a fine grid (10 m cells over 6 km, `conformance/link.mjs`) the C# host peaks at about 1,070 MiB where Node peaks at 760 to 770: find out why, or show that the collector gives it back under pressure. At 30 m cells it uses less than Node |
| Screens | Delete the stand-ins `Core/Units.cs`, `Core/Grids.cs`, `WeatherSeries.cs`, `MockWindDirection` once no lane uses them (the demo engine, the simulation screen, the air views and the desktop link still do); move `ScenarioRequest` and `BuildProgress` to `Fs.Scenario` (`LocalEngine.cs` translates them until then) |
| Shells | Call `Assets.SetNodePublicDir` with the folder of the bundled data and `Cache.SetCacheFolder` before the first build (`Fs.Web/Program.cs` and `Fs.Desktop/Program.cs` do; Android). The aerial photos ship with `Fs.Map` |
| Shells | Android: register `NativeShortLinkTransport` as `IShortLinkTransport` (the Windows program does): without it Setup says that a short link needs the application |
| Cards, both applications | A card that comes back more severe is lost when both arrive in one picture, which happens when the engine runs fast: `fresh` in `OnSnapshot` (`Session.cs`, as in `src/ui/session.ts`) looks for the milder card among those already kept, not among those of the same picture. Seen: "Tall understorey", info at 240 s and watch at 300 s, the watch card missing in at least 3 runs of 16 (cause read in the code, no unit test). To be corrected in C# (decided on 2026-12-26); the frozen TypeScript application keeps it |
| Mock | Port `mockDatasets.ts` (`Mock/MockDatasets.cs`) once the data-set statistics and the memory model are in C#; then the demo engine has an inventory and `/dev/u4` needs no recorded one |
| Desktop | `ModelInfo` holds a copy of `modelCardWords` of `desktopDetail.ts`; `DebugStats` takes the desktop's words as text |
| Solver tests | The two Katoomba terrain cases, the Gospers replay and the determinism cases need the demo data loader; so do `katoomba.test.ts` and `replay.test.ts` of the moisture |
| All | A trimmed or AOT build (MAUI, WebAssembly) must keep the data types of `Fs.Solver`: the codec uses reflection |
| All | `InvariantGlobalization` is on: `String.Normalize` returns its input unchanged. Use `CompatForms.Plain` |
| Speed | Timed against Node with `Fs.Perf` in a loaded container: on one thread the standard and high air models take 0.66 to 0.68 of Node's time, the 6 km fast run 0.94, the 3 km fast run 1.49 (too noisy to judge). Still to do on a quiet computer: whether 4 threads pay (there they were often slower than 1 on standard and high), the embers and the cards (`explain`) on the fast tier, and `TieredCompilation=false` |
| Embers | `SetEnvironment` must get the simulation's own `uRidge` and `sep` arrays, not copies, else embers drift after about 60 s. The statistics call changes recorded state: call it at the same moments as the TypeScript |
| Air | Not compared one by one: the JSON call records of A12 to A14, `airView`, `fireWind`, `vcycle`, `relax`, `build`. They rest on whole runs (lane P8). `diagnostics()` returns the model's own `heatFlux` array, as in the TypeScript |
| Data | No bit comparison for demo fuel maps, remote canopy and downloads. On Windows: ground, roads and vegetation of one place away from the demo areas were downloaded and built, not compared bit by bit. Never run on Android. A reference cycle in the cache is written as null |
| Data | Some time-outs of the tests of `NswContextTests` are looser than in TypeScript, and an upper bound was dropped. The product's own limits are the same |
| Cliffs from a photo | Not connected to the screens or the map: `Fs.Cliffs/MAP.md` says what the map needs. The walls are a likeness, not a measurement (marks M5 and M6 missed): every screen that shows them says so, and the fire never uses them. The question before a photo is sent must keep saying what the `claude` program sends by itself |
| Air views | The browser test "phone-light, the moving air follows the height band" fails in the container: the page draws so slowly without a graphics card that it loses its server. In the Windows program, on a real graphics card, the same numbers were read in the simulation screen and are inside its limits. Never measured on Android |
| Map | `tsc -p dotnet/Fs.Map/tsconfig.json` is not part of the build: four wrong calls of `bridge.ts` were found only by lane V. Add it to the gate |
| Air, high tier | One recorded run with fire (900 s, Katoomba with its escarpment) matches on 1 and 4 threads. The recording is not committed: `node dotnet/ts-export/run.mjs export katoomba3-high --to 900 --dir p-katoomba3-high-900 --keep 60,300,600,900 --out <folder>`, then `FS_SIM_REC=<folder>` |
| Solver tests | Without `FS_FIRE_REC`, `FS_SIM_REC` and `FIX` the run comparisons are inconclusive, not failed: a gate must set them |
| Solver tests | The replay of the explanations needs `FS_EXPLAIN_REC` (how to record: `dotnet/ts-export/explain`) |
| Desktop link | Each shell registers its `DesktopShell`. Port `desktop-real` and `host-browser` (e2e) once the host runs the real engine. The owner's phone check of the link comes before any change of its behaviour |
