# Decisions

One line for each decision. The reasons and the alternatives are in section 3 of `air-slice-wind-detail-honest-speed.md`. **Owner** = the owner said it. **Default** = an agent chose it, and the owner can change it.

| # | Decision | Who | State |
|---|---|---|---|
| D1 | Three releases: 0.3.0, 0.4.0, 0.5.0 | Default | Done |
| D2 | *Auto* chooses *Detailed* unless a 6 h run would take more than 10 minutes | Default | In use; phone check 2 |
| D3 | The "slow" signal is a button beside the timeline | Default | In use |
| D4 | "Engine right now" moved to the statistics screen | Default | In use |
| D5 | The phone is named from what the browser says, no plugin | Default | In use |
| D6 | Air slices are placed with the crosshair and presets | Default | In use |
| D7 | The Air slice recorder came later (0.4.1) | Default | Done |
| D8 | Wind arrows are draped on the ground | Default | In use |
| D9 | Wind arrows are off at first; the streaks are on | Default | In use |
| D10 | Load heavy screens only when needed; do not raise the script budget | Default | Budget replaced by D37 |
| D11 | A wind map of what the fire feels | Default | Built in 0.7.0 |
| D12 | The names *Detailed (3-D air)* and *Fast (surface wind)* | Default | In use |
| D13 | Night lighting: *Realistic* first, *Brighter* and *Daylight* on request | Default | In use; phone check 4 |
| D14 | Night lighting ships in 0.3.0 | Default | Done |
| D15 | A chosen *Picture quality* always wins, from the next model on | Default | In use |
| D16 | The picture may lower its resolution when it is too slow | Default | In use |
| D17 | Cliff drawing ships first; rock in the fire model (H-sim) only after its own checks | Owner | Drawing done. H-sim not built: see D42 |
| D18 | Cliffs are always drawn sharpened; the simulation uses the data as received | Owner | In use |
| D19 | How the sharpening is done | Default | In use; phone check 3 |
| D20 to D22 | What a rock wall would be in the fire model, partly rocky cells, its card text | Default | Not built (H-sim) |
| D23 | Results may change near rock when H-sim ships | Owner | Not needed yet |
| D24 to D28 | Which icons can be tapped, how near, and what a tap asks | Default | In use; phone check 5 |
| D29 | Cliffs informed by photos: a later goal | Owner | Replaced by D39, then D41: parked |
| D30 | Finer detail only where needed: a later goal | Owner | Replaced by D39, then D41: closed |
| D31 | Checks of the simulation's validity: a later goal | Owner | Replaced by D41: this is 0.10.0 |
| D32 | A desktop version: a later goal | Owner | Replaced by D33 |
| D33 | The desktop is for all roles, and it goes first | Owner | Built in 0.8.0 and 0.9.0. It has no installer yet |
| D34 | One solver, in TypeScript. No .NET port | Owner | Replaced by D49 |
| D35 | *Desktop detail*: finer cells, labelled "not validated" | Owner | Built in 0.9.0 |
| D36 | The Android app connects to a desktop, by typed address and code | Owner | Built in 0.9.0; phone check 12 |
| D37 | The script budget is 1,060 kB. Ask before raising it again | Owner | In force |
| D38 | Fix the loose ends of 0.8.0 | Owner | Built in 0.9.0 |
| D39 | Start everything on the "not started" list in 0.10.0 | Owner | Scope replaced by D41 |
| D40 | No threads, WebAssembly or WebGPU without a measurement that asks for it | Default | In force |
| D41 | 0.10.0 = validity and fixes. 0.11.0 = reconnect, then shared runs. Cloud server postponed, .NET stopped, cliff photos parked, finer-detail study closed as a provisional "no", plan files rewritten | Owner | In force |
| D42 | Added: a test against 121 real grass fires, a measurement of what cliffs change, a safety review by an NSW RFS instructor before beginners use the app, a phone check of the desktop link before 0.11.0 | Owner | In force |
| D43 | Do all the planned work now, in parallel, and ask every question at the end. Taken to include the download of the grass-fire data and the long runs in a limited container | Owner | In progress |
| D44 | Accuracy first: correct the slow start of new fires, in 0.10.0, from published measurements | Owner | Study done. The rule goes into the C# version when the conditions of the contract, section 8, are met |
| D45 | Accuracy first: the intensity key and the word list follow the stricter NSW RFS table of 2014 | Owner | In progress |
| D46 | Research what is known about fire on the escarpments. The cliff rule changes only as far as the evidence goes | Owner | Study done: steep slopes with forest stop being walls in the C# version (contract, section 8) |
| D47 | The host clean-up goes ahead without the memory attacks, because the tool that should run them refused. It changes no behaviour and tests guard it. The attacks stay an open gap, and come before the changes of behaviour in 0.11.0 when they can be run | Agent, asked by the owner to decide | In progress |
| D48 | The original brief is not in the repository. The plans are checked against what is present | Owner | In force |
| D49 | Port everything to .NET now: solver, data, screens, desktop host and program, then the phone. No more work on the web application, which is frozen as the reference. Replaces D34 and the .NET part of D41 | Owner | In progress |
| D50 | The 3-D map stays in JavaScript (Three.js), called from the Razor screens. It runs on the graphics card inside the web view, where .NET has no equivalent. This is what the .NET plan says | Agent | In force |
| D51 | The port must give the same bits as the TypeScript in Node 22, not only close results | Agent | In force |
| D52 | A separate, very accurate simulation on the desktop checks the application's simulation | Owner | In progress |
| D53 | Cliffs from photos are built into the desktop application, with fixed algorithms and the owner's own Claude account. They change the drawing, not the fire, until evidence allows more. Replaces the "parked" of D41 | Owner; the drawing-only limit: agent | In progress |
| D54 | 0.10.0 and 0.11.0 are not released as a web application. What they hold and what is still missing moves to the .NET application | Follows from D49 | In force |
| D55 | Last goal of the .NET plan: 20 graphical improvements to pick from, from cartoon to ultra realistic, for every part of the picture and above all the fire, the smoke and the embers. Corrected by the owner on 2026-12-26: first a page of moving sketches to pick from; only the picks are built into the application | Owner; the list of 20: agent, open to change | Sketches in progress |
| D56 | One exception to the freeze of the web application (D49): 0.9.1 mends the area choice, which opened Katoomba for every area with a historic day | Owner, 2026-12-25 ("Yes, release 0.9.1") | Released |
| D57 | Which of the twenty looks go into the application: keep G4, G5, G6, G9, G10, G12, G13, G15, G16, G17, G19, G20 ([list](dotnet/GRAPHICS.md)); maybe G2, G3, G8, G18; no G1, G7, G11, G14. A second selection of twenty follows, refined by these | Owner, 2026-12-26 | The twelve: being built. The second selection: being drawn |
| D58 | Second selection of looks: keep H1, H3, H6, H7, H8, H9, H11, H13, H15, H16, H17, H18, H19, H20 ([list](dotnet/GRAPHICS.md)); maybe H2, H4, H10; no H12, H14; H5 without a mark. A third selection of twenty follows | Owner, 2026-12-26 | To be built after the first twelve. H13 and H15 need the simulation first |
| D59 | Desktop: every look of the three selections, except those marked *No*, with a *Graphics* section in the settings to switch the costly ones. Phone: a selection of its own from what phones can carry, with a *Performance* section ([plan](dotnet/GRAPHICS.md)) | Owner, 2026-12-26 | In progress |
| D60 | Local plants: all twenty models go into the map ("I want to keep all the plant models you made"), each where its vegetation and place fit ([models and sources](../../studies/plants/README.md)). Which species stands where is decoration; the simulation computes with the fuel type | Owner, 2026-12-27 | Being put into the map |

The next free number is D61. Write a new decision here, with the date and the owner's words when there are any.

**Taken on 2026-12-23:** D41 ("Accept all"), D42 ("Add all four"), D43 ("I want you do all the currently planned work").

**Taken on 2026-12-24:** D44 and D45 ("I want accuracy"), D46 ("do research"), D47 ("that sounds like a 'you problem'"), D48 ("just use what is present"), D49 ("make sure to start the implementation as a dotnet implementation as is detailed in the plan, no point do any further work in angular. Just port everything straight away"), D52 ("simulate something excessively accurately on the desktop so that we can verify the app simulation"), D53 ("build into the desktop app, the terrain/cliff geometry improvement from photo"), D55 ("a selection of 20 different graphical improvements that i can pick from with varying degrees of realism").

Smaller choices made while building are in the "Decisions taken for you" parts of the old plan (17.5 to 24.5). Each one works today, and the phone checks test those that matter.
