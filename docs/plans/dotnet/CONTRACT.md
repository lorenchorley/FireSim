# FireSim on .NET: the contract of the port

Written 2026-12-24. This is the plan that is being carried out. It rests on [`../dotnet-option-b-plan.md`](../dotnet-option-b-plan.md) (option B: C# solver, Razor screens, the 3-D map drawn by Three.js) and on its measurements in [`../../../dotnet/reports/`](../../../dotnet/reports/). Where the two differ, this page applies.

**What the owner asked for on 2026-12-24.** Port everything to .NET now, and do no more work on the web application. Make the desktop application more realistic and more detailed. Make a simulation on the desktop that is accurate enough to check the application's own simulation. Build the cliffs made from photos into the desktop application, with fixed algorithms and a language model through the owner's own Claude account. Work in parallel, with subagents. Added the same day: at the end, 20 graphical improvements to pick from (section 11).

## 1. What "everything" means

| Part today (TypeScript) | In .NET | Where |
|---|---|---|
| Solver: `src/sim`, `src/fire`, `src/embers`, `src/atmosphere`, `src/fuel`, `src/terrain`, `src/core` | C# | `dotnet/Fs.Solver` |
| Data and scenario building: `src/data`, `src/scenario` | C# | `dotnet/Fs.Scenario` |
| Explanations: `src/explain` | C# | `dotnet/Fs.Explain` |
| Screens: `src/ui` | Razor components, with their models in C# | `dotnet/Fs.App` |
| Desktop host: `desktop/` | ASP.NET Core | `dotnet/Fs.Host` |
| Desktop application: a page in a browser | A Windows program with its own window | `dotnet/Fs.Desktop` |
| Android shell: Capacitor | .NET MAUI, the same Razor screens | `dotnet/Fs.Shell` |
| 3-D map: `src/render` (WebGL, Three.js, shaders) | **Stays as it is** during the port (section 11 adds to it afterwards), built once as a fixed script that the Razor screens call | `dotnet/Fs.Map` |

The map stays in JavaScript because it runs on the graphics card through WebGL, inside the web view. .NET has no equivalent there. This is what option B says too.

**The TypeScript is frozen** at commit `473ddd0` of `develop`. It is the reference the port is measured against. Nobody changes `src/`, `desktop/` or `e2e/`. It is deleted when the .NET application has replaced it, not before.

## 2. The rule that proves the port

The C# maths library gives the same bits as Node 22 in 23.4 million calls ([`1-fsmath.md`](../../../dotnet/reports/1-fsmath.md)). So the target is not "close": **the same start gives the same bits as the TypeScript in Node 22.** A difference is a bug, to be found and explained. The looser bars of the old plan (10.3) are only the fallback, and using them needs a written reason.

- Each solver area is proven alone with the recorded samples of [`3-probes.md`](../../../dotnet/reports/3-probes.md), then in whole runs.
- Results are the same on 1, 2, 4 and 8 threads.
- Known faults of the TypeScript are ported as they are. They are listed in `dotnet/reports/PORT-NOTES.md`, and corrected after the comparison has passed.
- The coding rules of 10.4 of the old plan apply, and the analyzers check them.
- **The screens** keep the element ids, classes, labels and roles of today's pages, and use the same style sheets. So the existing Playwright tests can judge them.

## 3. How the lanes stay out of each other's way

1. **First the skeleton.** One lane writes the shared types and the public signatures of all 17 solver areas. Bodies throw `NotImplementedException`. After that every area can be written at the same time.
2. **Naming.** A TypeScript file `src/a/bCd.ts` becomes `Fs.X/A/BCd.cs`. Functions become static methods with the same name in PascalCase, the same order of parameters, and the same output buffers. A class keeps its name. So a lane can call code that is not written yet.
3. **A lane owns its files.** Only the orchestrator edits the solution file, `Directory.Build.props` and shared types after the skeleton. A lane that needs a change there asks for it in its report.
4. **Comments** say what the code does and which TypeScript file it comes from, once at the top of the file. They do not repeat the port's history.

## 4. The lanes

| Lane | Work | Needs |
|---|---|---|
| **K** | Skeleton, shared types, codec (both ways), random generator, weather, drought, units (area A1) | - |
| **P1** | Terrain, sun, terrain features, fuel map (A2, A3) | K |
| **P2** | Moisture of dead fuel (A4) | K |
| **P3** | Fire behaviour models, level set, distance transform, fuel cache (A5, A6) | K |
| **P4** | The fire spread model (A7, A8) | K |
| **P5** | Embers (A9 to A11) | K |
| **P6** | Air: grid, profile, plume, mass-consistent wind, elliptic solver, fast tier (A12 to A14) | K |
| **P7** | Air: standard and high tier (A16, A17) | K |
| **P8** | The simulation itself: steps, records, checkpoints, rewind, statistics, the engine host (A15 and the parts the old slice left out) | K |
| **D1** | Data: terrain tiles, canopy, weather services, cache, demo sites | K |
| **D2** | Scenario building, estimates, data-set records | K |
| **X** | Explanations | K |
| **U1** | Foundation of the screens: styles, primitives, widgets, the map bridge, a web host for tests | - |
| **U2** | Setup, settings, data sets, model card, help, statistics screens | U1 |
| **U3** | The simulation screen: panels, tools, timeline, air slice, session logic | U1 |
| **H** | The desktop host in ASP.NET Core, with every guard of the Node host, and a conformance test run against both | - |
| **R** | The reference simulation (section 5) | starts alone, then P3, P4 |
| **V** | New ways to see the air and to compare two runs (section 6) | U1 |
| **C** | Cliffs from photos (section 7) | - |
| **W** | The Windows program: its window, the engine inside it, packaging | U1, P8 |
| **A** | The Android application in MAUI | W |
| **G** | Last goal: a page of 20 graphical styles to pick from, then the picks in the application (section 11) | page: -; picks: W, V |

## 5. The reference simulation

**The question it answers:** how much of what the application shows comes from its shortcuts (big cells, big steps, simple air) and not from its formulas? It cannot say whether the formulas are true for a real fire. Only measured fires can, such as the 120 grass fires already used.

- **Its own code** for the numerics: `dotnet/Fs.Reference`. It shares the published fire formulas, the fuel tables and the input data with the application. It does not share the time stepping, the front tracking or the air solver. Shared code cannot check itself.
- **Fire front:** cells down to 2.5 m near the front, coarser elsewhere. High-order front tracking. Steps chosen from the measured error, not from a fixed limit.
- **Air:** three-dimensional, double precision, second-order in space and time, with finer boxes nested around the fire, buoyancy, turbulence and terrain. A start at coarse detail is carried over to the fine grid.
- **Embers:** many repeats with different random seeds, so the result is a range and not one draw.
- **It gives its own error.** Every run is made on at least three levels of detail. The change from level to level gives the numerical error, printed beside the result.
- **Checks against exact answers** come first and run in the tests: air at rest over a mountain stays at rest; mass is conserved; a warm bubble rises as published; a circular fire in steady conditions grows as the formula says; a fire on an even slope matches the exact ellipse.
- **It says what the terrain cannot give.** The bundled terrain has one height each 10 m. Cells of 2.5 m refine the calculation, not the ground.
- **The verdict** is a report: the application at each of its detail levels against the reference, with the burnt area, the arrival time and the wind near the fire, and with pass marks written before the runs.
- The user starts it from the desktop application. The screen says beforehand how long it will take and how much memory it needs. It can be stopped and continued.

**Desktop detail levels.** They are set from the measured results of this comparison, and named by what they are good for. Cells finer than 10 m are offered only where the comparison shows that they change something.

## 6. What the video gives us

Source: Simon Clark, ["Imagining a world without America"](https://www.youtube.com/watch?v=_GT4cXYOum8), and the published notes of its model, [CLAuDE](https://github.com/Planet-Factory/claude) (MIT licence). The transcript and the notes were read. The pictures were not seen.

| What they do | What FireSim takes from it |
|---|---|
| Thousands of particles carried by the simulated wind, shown for one height band at a time or for all | A particle view of the air around the fire, with a choice of height band: at the ground, in the smoke column, above the ridges |
| The picture steps through saved states of a run and is separate from the calculation | A long, accurate run is calculated first and played afterwards, smoothly, at any speed |
| An average section shows the slow overturning of the air, which the wind field alone hides | A section averaged along the fire front: rising air over the fire, air drawn in at the ground, air sinking in the lee |
| "All models are wrong": they compare two runs that differ in one thing, and show the difference | A comparison of two runs: difference of arrival time, burnt area and wind on the map. It serves for "what if", and for application against reference |
| Tests against exact answers before any realistic run | Section 5 |
| Small cells only where the ground is steep, with a smooth change of size | Nested boxes of the reference simulation |
| The error of the pressure force over steep ground is removed with a reference atmosphere at rest | The same, in the reference simulation. It matters on our cliffs |
| A short start at coarse detail, then the fine grid | The same |
| Work shared between cores in fixed groups, so the result does not depend on the number of cores | Already our rule |

## 7. Cliffs from photos

Only in the desktop application. It takes up the study [`cliff-from-photo`](../../../studies/cliff-from-photo/README.md).

1. The user picks a photo and shows on the map where it was taken and what it looks at.
2. **Fixed algorithms.** A depth model that runs on the computer turns the photo into relief. The program finds the camera by matching the skyline and points that the user marks with the known terrain. It scales and turns the relief to fit the 10 m terrain. The top and the foot of each cliff come from the terrain, never from the photo.
3. **Language model.** Through the `claude` program and account already on the computer, the photo is read for what a depth model cannot tell: rock or plants, layers, ledges, overhangs, cracks, and what is not cliff at all. The answer must fit a fixed form, and is refused otherwise. Without it, the fixed algorithms still give a result.
4. The result is a cliff surface with rock faces, ledges and overhangs, kept in a file beside the site, with the source of the photo and how sure each part is.

Rules: the program asks before a photo leaves the computer, each time a new photo is used, and says where it goes. Shape read from a photo is marked as a guess on the screen. **It changes the drawing only, not the fire**, until evidence shows that a value is good enough for the fire.

## 8. Accuracy changes, after the port has passed

In this order, each behind a parameter so that the comparison with the TypeScript can still be run: the slow start of fires (D44), the word list and the key after the NSW RFS table of 2014 (D45), the rule for fire on cliffs as far as the evidence goes (D46), the *Head fire* figure that stays after the fire has stopped.

**The slow start of fires: the study is done, the rule is not accepted yet.** Specification: [`SPEC-FOR-CSHARP.md`](../../../studies/simulation-validity/fire-start/SPEC-FOR-CSHARP.md). Against the CSIRO grass fires, the 120 fires lit as lines go from a typical error of 67 % to 24 % and meet the marks set beforehand. The 24 fires lit at a point go from 44 % to 41 % and still miss them. Two of the study's own rejection rules were triggered, so the C# version becomes the default only when all of this is shown:

1. The six tests that failed without a proven cause pass with longer time windows, or their cause is found. If one still fails, the rule is not used.
2. The cells on the flanks that burn up to 6 % too early are explained.
3. P-rotation passes and the checkpoint stays within its size limit.
4. The C# runs of the same fires give the figures of the study.
5. In damp or light forest in calm air, a point fire starts more slowly than today (31 % to 41 % of full speed after 10 minutes, before 68 %). For training this is the unsafe side. The application must not present it as certain.

**Fire on cliffs: the study is done, one small change is accepted for C#.** Specification: [`SPEC-FOR-CSHARP.md`](../../../studies/cliff-effect/SPEC-FOR-CSHARP.md), evidence: [`EVIDENCE.md`](../../../studies/cliff-effect/EVIDENCE.md). A wall cell opens when trees are known to cover 70 % or more of it, its slope is at most 60 degrees and less than 30 % of it is steeper than 60. Broken cliffs and bare rock stay walls. Conditions:

1. The counts of section 6 of the specification are reproduced (433, 1,112 and 359 cells opened at Katoomba, Kanangra and Grose).
2. The claim says what is not known: that fire climbs these slopes, and how fast. Outlines of past fires suggest that it is slower there.
3. The limits (0.7, 60 degrees, 0.3) are varied once, to know how much the result depends on them.
4. The wording changes of the study go in: legend of landforms, coarse terrain warning, and a line in the help that says that a cliff stops the simulated fire but not always a real one.

**Warnings: one difference from the TypeScript, in the C# application now.** When a card and its more severe repeat arrive in one picture, the TypeScript shows only the milder one. C# shows both, because a training application must not lose the more severe of two warnings. The simulation is the same: only the list of cards differs. Details: [`PORT-NOTES.md`](../../../dotnet/reports/PORT-NOTES.md).

## 9. The gate

A merge into `develop` that changes `dotnet/` needs, in the container: a build with no error, all tests of the projects it touches passed, and for solver code the comparison with the recorded samples. The old gate stays for the frozen TypeScript, which nobody changes.

## 10. What was measured before and still counts

The old plan stopped because C# was only 4 to 9 % faster than the best TypeScript. The port does not promise speed on one core. What it gives is one language, real threads on the desktop, and a program instead of a page. The speed is measured again when the whole solver runs.

## 11. The last goal: 20 graphical improvements

First a page of 20 moving sketches, from cartoon to as real as possible, where the owner picks. Only the picks are built into the application, when it runs a whole fire on the map. They cover every part of the picture, above all the fire, the smoke and the embers. The list, the rules and the lanes are in [`GRAPHICS.md`](GRAPHICS.md).
