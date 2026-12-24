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
| Simulation screen | `MapOptions.Quality = SettingsModel.ResolveRenderQuality(...)`; marker of the user's position |
| Solver tests | The two Katoomba terrain cases, the Gospers replay and the determinism cases need the demo data loader; so do `katoomba.test.ts` and `replay.test.ts` of the moisture |
| All | A trimmed or AOT build (MAUI, WebAssembly) must keep the data types of `Fs.Solver`: the codec uses reflection |
| All | `InvariantGlobalization` is on: `String.Normalize` returns its input unchanged. Use `CompatForms.Plain` |
| Speed | Nothing of the solver has been timed since the prototype. `Model.cs` calls `FsConv.ToInt32` in its hot loop |
