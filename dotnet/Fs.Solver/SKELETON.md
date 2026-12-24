# Fs.Solver: map of the TypeScript files

The TypeScript is frozen (commit 473ddd0). `src/a/bCd.ts` is `Fs.Solver/A/BCd.cs`, namespace `Fs.Solver.A`.
A body that is not ported throws `NotImplementedException`. Areas A1 to A17 are those of `dotnet/reports/3-slice-map.md`, section 3.1.

## Files

| TypeScript (`src/`) | C# (`Fs.Solver/`) | Area |
|---|---|---|
| `atmosphere/atmosphere.ts` | `Atmosphere/Atmosphere.cs` | A16 |
| `atmosphere/base.ts` | `Atmosphere/Base.cs` | A14 |
| `atmosphere/diagnosticWind.ts` | `Atmosphere/DiagnosticWind.cs` | A14 |
| `atmosphere/dynamics.ts` | `Atmosphere/Dynamics.cs` | A17 |
| `atmosphere/grid.ts` | `Atmosphere/Grid.cs` | A12 |
| `atmosphere/index.ts` | `Atmosphere/Index.cs` | A12 |
| `atmosphere/massConsistent.ts` | `Atmosphere/MassConsistent.cs` | A12 |
| `atmosphere/params.ts` | `Atmosphere/Params.cs` | A1/A12 constants |
| `atmosphere/plume.ts` | `Atmosphere/Plume.cs` | A12 |
| `atmosphere/profile.ts` | `Atmosphere/Profile.cs` | A12 |
| `atmosphere/pyrogenic.ts` | `Atmosphere/Pyrogenic.cs` | A14 |
| `atmosphere/solver.ts` | `Atmosphere/Solver.cs` | A13 |
| `atmosphere/surface.ts` | `Atmosphere/Surface.cs` | A12 |
| `atmosphere/testUtils.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `atmosphere/weatherInterp.ts` | `Atmosphere/WeatherInterp.cs` | A12 |
| `core/airPack.ts` | `Core/AirPack.cs` | outside the slice |
| `core/airView.ts` | `Core/AirView.cs` | outside the slice |
| `core/datasets.ts` | `Core/Datasets.cs` | outside the slice |
| `core/fireWind.ts` | `Core/FireWind.cs` | outside the slice |
| `core/geo.ts` | `Core/Geo.cs` | outside the slice (lane K part 2 with A1) |
| `core/grid.ts` | `Core/Grid.cs` | A1 |
| `core/physics.ts` | `Core/Physics.cs` | A1 |
| `core/places.ts` | `Core/Places.cs` | outside the slice |
| `core/rng.ts` | `Core/Rng.cs` | A1 |
| `core/simTypes.ts` | `Core/SimTypes.cs` | A1 |
| `core/sliceRecording.ts` | `Core/SliceRecording.cs` | outside the slice |
| `core/types.ts` | `Core/Types.cs` | A1 |
| `core/units.ts` | `Core/Units.cs` | A1 |
| `embers/EmberModel.ts` | `Embers/EmberModel.cs` | A10, A11 |
| `embers/fuelInfo.ts` | `Embers/FuelInfo.cs` | A9 |
| `embers/index.ts` | no file (re-exports only) | - |
| `embers/params.ts` | `Embers/Params.cs` | A9 |
| `embers/physics.ts` | `Embers/Physics.cs` | A9 |
| `embers/plume.ts` | `Embers/Plume.cs` | A9 |
| `embers/sampling.ts` | `Embers/Sampling.cs` | A9 |
| `embers/stats.ts` | `Embers/Stats.cs` | outside the slice |
| `embers/testing.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `fire/models/afdrsMoisture.ts` | `Fire/Models/AfdrsMoisture.cs` | outside the slice |
| `fire/models/behaviour.ts` | `Fire/Models/Behaviour.cs` | outside the slice |
| `fire/models/common.ts` | `Fire/Models/Common.cs` | A5 |
| `fire/models/factors.ts` | `Fire/Models/Factors.cs` | A5 |
| `fire/models/fbi.ts` | `Fire/Models/Fbi.cs` | outside the slice |
| `fire/models/fuelRef.ts` | `Fire/Models/FuelRef.cs` | A5 |
| `fire/models/grass.ts` | `Fire/Models/Grass.cs` | A5 |
| `fire/models/heath.ts` | `Fire/Models/Heath.cs` | A5 |
| `fire/models/index.ts` | no file (re-exports only) | - |
| `fire/models/kernel.ts` | `Fire/Models/Kernel.cs` | A5 |
| `fire/models/mcarthur.ts` | `Fire/Models/Mcarthur.cs` | outside the slice |
| `fire/models/params.ts` | `Fire/Models/Params.cs` | A5 |
| `fire/models/pine.ts` | `Fire/Models/Pine.cs` | A5 |
| `fire/models/shape.ts` | `Fire/Models/Shape.cs` | A5 |
| `fire/models/spotting.ts` | `Fire/Models/Spotting.cs` | outside the slice |
| `fire/models/testUtil.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `fire/models/vesta2012.ts` | `Fire/Models/Vesta2012.cs` | outside the slice |
| `fire/models/vestaMk2.ts` | `Fire/Models/VestaMk2.cs` | A5 |
| `fire/spread/FireSpreadModel.ts` | `Fire/Spread/FireSpreadModel.cs` | A7, A8 |
| `fire/spread/attribution.ts` | `Fire/Spread/Attribution.cs` | outside the slice |
| `fire/spread/fuelCache.ts` | `Fire/Spread/FuelCache.cs` | A6 |
| `fire/spread/geometry.ts` | `Fire/Spread/Geometry.cs` | A6 |
| `fire/spread/index.ts` | no file (re-exports only) | - |
| `fire/spread/levelSet.ts` | `Fire/Spread/LevelSet.cs` | A6 |
| `fire/spread/math.ts` | `Fire/Spread/Math.cs` | A5 |
| `fire/spread/params.ts` | `Fire/Spread/Params.cs` | A6 |
| `fire/spread/stateRegistry.ts` | `Fire/Spread/StateRegistry.cs` | A6 |
| `fire/spread/testing.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `fire/terrainFeatures.ts` | `Fire/TerrainFeatures.cs` | A3 |
| `fuel/accumulation.ts` | `Fuel/Accumulation.cs` | outside the slice |
| `fuel/catalogue.ts` | `Fuel/Catalogue.cs` | A3 |
| `fuel/demo.ts` | no file here: it needs the data loaders, goes to Fs.Scenario | outside the slice |
| `fuel/edits.ts` | `Fuel/Edits.cs` | outside the slice |
| `fuel/fuelMap.ts` | `Fuel/FuelMap.cs` | A3 |
| `fuel/hazard.ts` | `Fuel/Hazard.cs` | A3 |
| `fuel/history.ts` | `Fuel/History.cs` | outside the slice |
| `fuel/index.ts` | no file (re-exports only) | - |
| `fuel/infer.ts` | `Fuel/Infer.cs` | outside the slice |
| `fuel/moisture/afdrs.ts` | `Fuel/Moisture/Afdrs.cs` | A4 |
| `fuel/moisture/air.ts` | `Fuel/Moisture/Air.cs` | A4 |
| `fuel/moisture/availability.ts` | `Fuel/Moisture/Availability.cs` | A4 |
| `fuel/moisture/cellParams.ts` | `Fuel/Moisture/CellParams.cs` | outside the slice |
| `fuel/moisture/drought.ts` | `Fuel/Moisture/Drought.cs` | A1 |
| `fuel/moisture/fastMath.ts` | `Fuel/Moisture/FastMath.cs` | A4 |
| `fuel/moisture/fuelPhysics.ts` | `Fuel/Moisture/FuelPhysics.cs` | A4 |
| `fuel/moisture/index.ts` | no file (re-exports only) | - |
| `fuel/moisture/model.ts` | `Fuel/Moisture/Model.cs` | A4 |
| `fuel/moisture/night.ts` | `Fuel/Moisture/Night.cs` | A1 |
| `fuel/moisture/params.ts` | `Fuel/Moisture/Params.cs` | A4 |
| `fuel/moisture/testing.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `fuel/moisture/weather.ts` | `Fuel/Moisture/Weather.cs` | A1 |
| `fuel/params.ts` | `Fuel/Params.cs` | A4 |
| `fuel/polygon.ts` | `Fuel/Polygon.cs` | outside the slice |
| `fuel/svtm.ts` | `Fuel/Svtm.cs` | outside the slice |
| `fuel/testing/demoTerrain.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/client.ts` | `Sim/Client.cs` | outside the slice |
| `sim/engineInfo.ts` | `Sim/EngineInfo.cs` | outside the slice |
| `sim/fireWindPublish.ts` | `Sim/FireWindPublish.cs` | outside the slice |
| `sim/host.ts` | `Sim/Host.cs` | outside the slice |
| `sim/index.ts` | no file (re-exports only) | - |
| `sim/params.ts` | `Sim/Params.cs` | A1/A12 constants |
| `sim/perfStats.ts` | `Sim/PerfStats.cs` | outside the slice |
| `sim/protocol.ts` | `Sim/Protocol.cs` | outside the slice |
| `sim/records.ts` | `Sim/Records.cs` | A1 (recordOrder); rest outside the slice |
| `sim/remote/RemoteSimController.ts` | `Sim/Remote/RemoteSimController.cs` | outside the slice |
| `sim/remote/codec.ts` | `Sim/Remote/Codec.cs` | A1 (decode); encode outside the slice |
| `sim/remote/detect.ts` | `Sim/Remote/Detect.cs` | outside the slice |
| `sim/remote/index.ts` | `Sim/Remote/Index.cs` | outside the slice |
| `sim/remote/wire.ts` | `Sim/Remote/Wire.cs` | outside the slice |
| `sim/simulation.ts` | `Sim/Simulation.cs` | A15 |
| `sim/stats.ts` | `Sim/Stats.cs` | A15 |
| `sim/testing/compare.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/testing/hash.ts` | `Hash.cs` (snapshotHash, NaN hashed canonical: card T4.1) | - |
| `sim/testing/scenarios.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/cardData.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/claimsKit.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/fuzzCases.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/golden/engines.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/golden/run.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/golden/specs.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/harness.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/propertyKit.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/validation/randomCases.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `sim/worker.ts` | no file: SimHost runs in process | outside the slice |
| `terrain/analysis.ts` | `Terrain/Analysis.cs` | A2 |
| `terrain/hillshade.ts` | `Terrain/Hillshade.cs` | outside the slice |
| `terrain/index.ts` | no file (re-exports only) | - |
| `terrain/solar.ts` | `Terrain/Solar.cs` | A2 |
| `terrain/testing/demoDem.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `terrain/testing/synthetic.ts` | test kit: goes to Fs.Solver.Tests when a test needs it | - |
| `scenario/weather.ts` | `Scenario/Weather.cs` | A1 |
| `scenario/windDirection.ts` | `Scenario/WindDirection.cs` | outside the slice |
| `scenario/openMeteo.ts` | `Scenario/OpenMeteo.cs` (ClearSkyGhi only; the rest is Fs.Scenario) | outside the slice |

## Names that differ from the file

A function of `x.ts` is a static method of a class named after the file, except:

| TypeScript | C# |
|---|---|
| `core/grid.ts`, `core/units.ts`, `core/physics.ts`, `core/geo.ts`, `core/datasets.ts` | `Grid`, `Units`, `Physics`, `Geo`, `Datasets` |
| `atmosphere/grid.ts` functions | `AtmosGrid` |
| `atmosphere/index.ts` `createAtmosphere` | `Atmosphere.CreateAtmosphere` (partial class in `Atmosphere/Index.cs`), returns `AtmosBase` |
| `embers/physics.ts` | `EmberPhysics` |
| `fire/spread/math.ts` | `SpreadMath` |
| `fire/terrainFeatures.ts` | `TerrainFeaturesExt` (extends `Core.TerrainFeatures`) |
| `fuel/fuelMap.ts` | `FuelMapExt` (extends `Core.FuelMap`) |
| `terrain/hillshade.ts` `hillshade` | `Hillshades.Hillshade` |
| `sim/engineInfo.ts` | `EngineInfoText` |
| `sim/remote/index.ts` | `Remote` |
| `fire/models/behaviour.ts` `vestaMk2`, `heath`, `pine` | methods of `Behaviour`; inside it write `Models.VestaMk2`, `Models.Heath`, `Models.Pine` for the classes |

## Conventions

- **`Terrain` and `Atmosphere`** are also namespaces. In a file of `Fs.Solver.*` put, after the `namespace` line,
  `using Terrain = Fs.Solver.Core.Terrain;` (and `using Atmosphere = Fs.Solver.Atmosphere.Atmosphere;`).
- **Data types** are classes (same identity rules as JavaScript). An object spread is `Copy()`, then set the fields.
- `field?: T` is `T?`. A field typed `T | null` carries `[WireNull]`: the codec writes `null` for it, and omits other nulls.
- A string union is an enum with `[Wire("...")]` on each member; `Wire<T>.Name` and `Wire<T>.Parse` convert both ways.
- A TypeScript `number` is `double`; `int` only for counts and indices.
- A `Partial<Params>` argument is an `Action<Params>?` that changes a copy.
- `FsConv` is `Fs.Solver/FsConv.cs` (it was not in `Fs.Kernel`).
- `Fs.Solver` does not reference `Fs.Explain`: the insight engine is `Sim.IExplainEngine`, given by `SimulationOptions.ExplainFactory`.
- The events of `SimEvents` are `OnReady`, `OnSnapshot`, `OnStatus`, `OnError`, `OnRewound`; each returns the way to unsubscribe.
- Kernels of `Fs.Kernel` to call: the file header of the skeleton file names them.

## Constants and types with another name

| TypeScript | C# |
|---|---|
| `DATASETS_SCHEMA_VERSION` | `Datasets.SchemaVersion` |
| `FUEL_TYPE_COUNT` | `FuelTypes.Count` |
| `DEFAULT_SIM_OPTIONS`, `DEFAULT_FIRE_MODEL_OPTIONS` | `SimOptions.Default()`, `FireModelOptions.Default()` |
| `KnownDatasetId`, `DatasetId` | `string` (the known ones: `Datasets.DatasetIds`) |
| `RoadSurface` | `int` |
| `LevelSetParams` | `Fire.Spread.LevelSetSpreadParams` |
| `HostPort`, `SimController`, `SocketLike` | `IHostPort`, `ISimController`, `ISocketLike` |
| `buildDemoFuel`, `DemoFuel` | in Fs.Scenario |
