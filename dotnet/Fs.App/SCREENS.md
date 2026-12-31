# The .NET screens (`dotnet/Fs.App`)

For the lanes that write screens on top of this foundation. `src/ui` (frozen) is the specification: same DOM (ids,
classes, `data-*`, roles, labels, text), so that the style sheets and the tests of `e2e/` keep working.

## The pieces

| Piece | Where | Note |
|---|---|---|
| Screens | `Fs.App` | Razor class library; the same code in the Windows, Android and test shells |
| Map | `Fs.Map` | `src/render` bundled by `build-map.mjs` behind `bridge/bridge.ts`; C# side `SceneView` |
| Test host | `Fs.Web` | `http://127.0.0.1:4180/?mock=1`; never shipped |
| Browser tests | `dotnet/e2e` | `dotnet build ../Fs.Web -c Release`, then Playwright with this folder's config |
| Unit tests | `Fs.App.Tests` | the plain C# (view models, Back, settings, demo engine, frames) |

`src/styles/*.css` is copied into `wwwroot/styles` by the build (git-ignored). Never edit the copy.
The bundle needs the repository's packages (`npm ci` at the root) and Node 22 (`NODE22`, else `node` on the path).
It is rebuilt when `bridge/`, `build-map.mjs` or `src/**/*.ts` change.

## How to write a screen

1. **Logic first.** What a `*Model.ts` computes goes to a plain C# class with the same name, with the tests of its
   `.test.ts`. Keep components thin.
2. **One component per screen** in `Screens/` (`Screens/Sim/` for the simulation). Start from the stub that is there:
   replace its content, keep its name and parameters, and `FireSimApp.razor` needs no change.
3. **Ask the shell through `IAppHost`** (cascading parameter): open a full screen, show the notice, build and run,
   go back to Setup, announce to screen readers, read `Params`, `Services`, `Scenario`.
4. **Primitives** are in `Components/` (`Button`, `IconButton`, `ListRow`, `Segmented`, `ChipChoice`, `Toggle`,
   `Slider`, `NumberField`, `CompassRose`, `BottomSheet`, `Stat`, `Meter`, `OriginChip`, …). `Css(...)` joins classes.
5. **Back button and Escape:** every menu, sheet, popover or detail page that can be closed pushes a `BackLayer` on the
   injected `BackStack` and calls the returned action when it closes by itself. A full screen implements
   `IOverlayScreen.Back()` for its inner steps; the simulation screen implements `ISimScreen`.
6. **Confirmations:** `await Dialogs.Confirm(new ConfirmOptions(title, body, confirmLabel))`.
7. **Settings and preferences:** `SettingsStore` (Get, Set with `s with { … }`, Subscribe) and `Prefs`.
8. **The device** is behind interfaces in `Contracts/Services.cs` (`ILocationProvider`, `IFileSave`, `IClipboard`,
   `IPreferenceStore`, `IClock`). A shell registers its own before `AddFireSimApp()`.
9. **Things only the page can do** (focus, pointer drags, scrolling a row) go to `wwwroot/js/app.js`. A screen with
   much of its own uses a collocated module (`MyScreen.razor.js`, imported in `OnAfterRenderAsync`, disposed with the
   component). No JavaScript call per animation frame.
10. **Engine events arrive on any thread:** go through `InvokeAsync`. Coalesce snapshots (see the snapshot subscription of `SimScreen.razor`).
11. **The map:** `Fs.Map.SceneView` has the operations of `SceneViewApi`. Scenario, fuel and snapshot cross as one
    binary frame (`IFrameEncoder`). Canvas drawing stays in JavaScript: add an export to `bridge/bridge.ts`
    (`weatherChart`, `heatPreview`, `sliceDraw`, `slicePanelModel` are there) rather than porting pixels to C#.

The data and the engine interface are those of `Fs.Solver` (`Fs.Solver.Core`, `ISimController` of `Fs.Solver.Sim`);
`Contracts/` adds what the solver has no part in (`IScenarioBuilder`, `ScenarioRequest`, `IServiceSource`, the device).
`Core/Units.cs` and `Core/Grids.cs` are the screens' own copies. `LocalServiceSource` (`LocalEngine.cs`) gives the real builder and
solver, and the demo ones with `?mock=1`. A shell that has others registers its own `IServiceSource`.

## Every file of `src/ui`

State: **done** = ported; **part** = only what the foundation needed, the rest to do; **stub** = a frame only;
**JS** = stays TypeScript and ships in the map bundle; **none** = not needed in .NET; **to do**.

### U1, foundation

| `src/ui` | Target | State |
|---|---|---|
| `app.ts` | `FireSimApp.razor`, `AppHost.cs`, `AppParams.cs` | done for the flow and the simulation; the desktop link is U6's |
| `backStack.ts` | `BackStack.cs` | done (`escapeStep` is replaced by `IOverlayScreen.Back`) |
| `dom.ts` | none | Razor replaces it |
| `primitives.ts` | `Primitives.cs`, `Components/` | done |
| `widgets.ts` | `Components/`, `Dialogs.cs`, `CompassDial.cs` | done, except what a screen still finds missing |
| `icons.ts` | `Icons.cs` (generated from it) | done |
| `store.ts` | `Store.cs` | done |
| `prefs.ts` | `Prefs.cs` | done |
| `settings.ts` | `Settings.cs` | done |
| `format.ts` | `Format.cs` | done |
| `labels.ts` | `Labels.cs` | done |
| `content.ts` | `Content.cs` | part: safety notice, presets, replays, attributions, references; help and glossary to do |
| `brushGeometry.ts` | `BrushGeometry.cs` | done, without its tests (a point is `(X, Y)`) |
| `weatherCalc.ts` | `WeatherCalc.cs` | part: all but dead fuel moisture and plume regime |
| `weatherSeries.ts` | `WeatherSeries.cs` | done |
| `mockSim.ts`, `mockFire.ts`, `mockScenario.ts`, `mocks.ts` | `Mock/` | done on synthetic ground (no bundled elevation, no data-set list) |
| `modules.ts` | `Contracts/Services.cs`, `LocalEngine.cs`, `Mock/MockServices.cs` | done |
| `mockScene.ts` | map bundle | JS |
| `imagery.ts` | map bundle | JS |
| `screens/notice.ts` | `Screens/NoticeDialog.razor` | done |
| `screens/building.ts` | `Screens/BuildingScreen.razor`, `BuildingModel.cs` | done |

### U2, setup, settings, data sets, model card, help, statistics, start-up

| `src/ui` | Target | State |
|---|---|---|
| `screens/setup.ts` | `Screens/SetupScreen.razor` | done, on seams that nothing registers yet: the data plan, saved areas and storage (`ISetupData`), the desktop rows (`ISetupDesktop`), short links (`IShortLinkTransport`, phone and desktop shells) |
| `setupModel.ts` | `SetupModel.cs` | done; the cases that need the builder or the data planner are not tested |
| `location.ts`, `nsw.ts`, `mapsLink.ts`, `mapsShortLink.ts` | same names in PascalCase | done |
| `screens/settings.ts` | `Screens/SettingsScreen.razor`, with `GraphicsSection.razor` (computer) and `PhonePictureSection.razor` (phone), which are new in .NET | done |
| `buildInfo.ts` | `BuildInfo.cs` | done |
| `screens/datasets.ts`, `screens/datasetsModel.ts` | `Screens/DatasetsScreen.razor`, `DatasetsModel.cs` | done; storage (`IPhoneStorage`) and the plan before a run (`ISetupData`) wait for a shell, "show on map" and the heat preview for the simulation screen |
| `screens/datasetViz.ts` | map bundle (`heatPreview`) | JS |
| `mockDatasets.ts` | `Mock/MockDatasets.cs` | to do (needs the data-set statistics and the memory model of `scenario/`) |
| `screens/modelCard.ts`, `modelInfo.ts`, `validityCard.ts` | `Screens/ModelCardScreen.razor`, `ModelInfo.cs`, `ValidityCard.cs` | done; live values wait for the simulation screen (`IRunReport`) |
| `screens/debugStats.ts`, `debugStats.ts` | `Screens/DebugStatsScreen.razor`, `DebugStats.cs` | done; a run's rows wait for the simulation screen (`IRunReport`) |
| `deviceInfo.ts`, `eventLog.ts`, `speedTest.ts`, `speedTest.worker.ts`, `speedTestKernels.ts`, `speedTestModel.ts` | C# (the kernels measure .NET, not JavaScript) | done (the page's answers come through `wwwroot/js/device.js`) |
| `bootDiagnostics.ts` | start-up of the shells | done in `wwwroot/js/boot.js`; shells load it |
| `contrast.ts`, `styleguide.ts`, `styleguide.html` | none (development tools of the TypeScript) | none |

### U3, simulation, session, pace, desktop link

| `src/ui` | Target | State |
|---|---|---|
| `screens/sim/simScreen.ts` | `Screens/Sim/SimScreen.razor`, `.razor.js`, its tabs and sheets | done on the demo engine; the air, layers and wind panels and the legends are U5's components, joined by `SimPanels.cs` |
| `session.ts`, `snapshotStore.ts` | `Session.cs`, `SnapshotStore.cs` | done |
| `runController.ts`, `runEvents.ts` | `RunController.cs`, `RunEvents.cs` | `runController` comes with the desktop link (lane U6); `runEvents` done |
| `paceModel.ts`, `paceSheetModel.ts`, `paceTypes.ts`, `recordingWords.ts`, `insightGroups.ts` | same names in PascalCase | done |
| `showMe.ts`, `fuelPresets.ts`, `fuelDisplay.ts` | same names in PascalCase | done |
| `legends.ts` | `Legends.cs` | done (U5), parity with the TypeScript checked from a golden |
| `screens/sim/context.ts`, `dataSummary.ts`, `editPanels.ts`, `insightCard.ts`, `layoutModel.ts`, `mapCredits.ts`, `mapMenu.ts`, `markerWords.ts`, `paceSheet.ts`, `placeInfo.ts`, `scrubber.ts`, `sheet.ts`, `speedControl.ts`, `speedModel.ts`, `timePopover.ts`, `timelineModel.ts`, `topBar.ts`, `transportKit.ts`, `whyPanel.ts` | `Screens/Sim/` (`SimTopBar` for the top bar) | done |
| `screens/sim/glyphWords.ts`, `layersModel.ts`, `layersPanel.ts`, `layersPrefs.ts`, `mapLegend.ts`, `viewPanels.ts`, `windDetailChip.ts`, `windDetailPips.ts`, `windDetailSheet.ts`, `windDetailState.ts`, `windDetailWords.ts`, `windGlyphControls.ts`, `windMapSwitch.ts`, `windMapWords.ts`, `windPanel.ts`, `windPanelModel.ts` | `Screens/Sim/` (components) and plain classes | done (U5) in the simulation screen; of `viewPanels.ts`, What if is `WhatIfPanel.razor` |
| `screens/sim/slicePanel.ts`, `sliceTool.ts`, `sliceToolActions.ts`, `sliceToolLoad.ts`, `sliceToolModel.ts`, `sliceTypes.ts`, `slicePanelFixtures.ts` | components and models; the drawing stays in the bundle | done (U5) in the simulation screen; `slicePanelFixtures` not ported (fixtures of the TypeScript DOM tests) |
| `screens/sim/sliceDraw.ts`, `slicePanelModel.ts`, `weatherChart.ts` | map bundle | JS (exported; no screen calls them yet) |
| `desktop.ts`, `desktopAddress.ts`, `desktopDetail.ts`, `desktopDetailChoice.ts`, `desktopDetailRun.ts`, `desktopHost.ts`, `desktopKeep.ts`, `desktopRestart.ts`, `desktopSlot.ts`, `desktopTypes.ts`, `desktopWords.ts`, `screens/desktopBar.ts`, `screens/desktopDetailRow.ts`, `screens/engineRow.ts` | `Desktop*.cs` (the wiring of `desktop.ts` in `Desktop.cs`, the Setup seam in `DesktopSetup.cs`), `RunController.cs`, `Screens/EngineRow.razor`, `Screens/DesktopDetailRow.razor`, `Screens/DesktopBar.razor`, `Screens/DesktopContinueButton.razor`, `Screens/DesktopSimLink.razor`; test page `/dev/desktop` | done, on the Setup and simulation screens. Side by side with the TypeScript app (phone and desktop size, light and dark, stand-in host): same elements, words, boxes and colours. Not carried: the warm-up and the site keeper's worker script (nothing is served to a program). The specs against the real C# host on 127.0.0.1 (`desktop-real`, `desktop-cross-origin`, `host-browser`) are carried, without the attack, `--lan` and browser-page cases their headers list; each case passed, not all in one run |

### V, new ways to see the air, comparison of two runs, playback (no TypeScript behind them)

| Part | Files | State |
|---|---|---|
| Moving air: particles in the calculated wind | `Screens/Sim/AirParticlesPanel.razor`; map bundle `bridge/air/` (`airField.ts`, `particles.ts`, `particleLayer.ts`) | done, 3-D map only |
| Section averaged along the fire front | `Screens/Sim/FrontSectionPanel.razor`, `Analysis/FrontSection.cs`, `Analysis/AirSampler.cs`; map bundle `bridge/air/sectionDraw.ts` | done |
| Comparison of two runs | `Screens/Sim/CompareRunsPanel.razor`, `Analysis/RunComparison.cs`; map bundle `bridge/air/differenceField.ts` | done, map part 3-D only |
| Playback of a stored run | `Screens/Sim/RunPlaybackBar.razor`, `Analysis/PlaybackPlan.cs`, `Analysis/StoredRun.cs`; map bundle `bridge/air/runPlayer.ts` | done; between two pictures the 2-D map jumps |
| Words of all four | `Analysis/AirWords.cs`, `Analysis/AirColours.cs` | done |

What is calculated and what is only drawing is written at the top of each file, and in the panels in words for the user.
In the simulation screen all four are in the panel "Air and runs" (menu; `Screens/Sim/AirRunsPanel.razor`, the run on screen as a
stored run in `StoreRuns.cs`). The replay opens on demand, only while paused. A run kept to compare is a copy of 24 pictures at
most and a quarter of the history budget.
Test pages: `/dev/air?run=NAME` and `/dev/compare?a=NAME&b=NAME` in Fs.Web; `--runs=FOLDER` gives them recorded runs.

### Cliffs from photos (desktop application only, no TypeScript behind it)

| Part | Files | State |
|---|---|---|
| Photo, places, question before sending, result, save, remove, the photo's detail on the walls | `../Fs.Cliffs.App/`; `Contracts/Cliffs.cs`; map bundle `bridge/cliff/`; button `cliffs-fab` of `SimScreen` | in the Windows program (`AddDesktopCliffs`); tested on the page `/dev/cliffs` |
