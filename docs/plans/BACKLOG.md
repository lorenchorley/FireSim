# Backlog

**Start here.** This page says what is released, what is next, and what is left. Update it when something here is done.

| Page | Holds |
|---|---|
| This page | What is left |
| [`dotnet/CONTRACT.md`](dotnet/CONTRACT.md) | **The port to .NET, in progress** |
| [`0.10.0/CONTRACT-0.10.0.md`](0.10.0/CONTRACT-0.10.0.md) | The release being prepared |
| [`0.11.0/CONTRACT-0.11.0.md`](0.11.0/CONTRACT-0.11.0.md) | The release after it: how reconnecting and sharing work |
| [`PHONE-CHECKLIST.md`](PHONE-CHECKLIST.md) | What the owner checks on a phone |
| [`DECISIONS.md`](DECISIONS.md) | Every decision, one line each |
| [`../RELEASES.md`](../RELEASES.md) | What was released |
| [`air-slice-wind-detail-honest-speed.md`](air-slice-wind-detail-honest-speed.md) | The archive: how versions 0.3.0 to 0.9.1 were planned and built. Do not plan from it |

## Now: the port to .NET (2026-12-24)

**The plan being carried out is [`dotnet/CONTRACT.md`](dotnet/CONTRACT.md).** The web application is frozen (D49). Version 0.9.1 stays the last release until the .NET application replaces it. The sections below on 0.10.0 and 0.11.0 are the list of what the .NET application must also contain. They are no longer releases of the web application (D54).

Its last goal is [`dotnet/GRAPHICS.md`](dotnet/GRAPHICS.md): 20 graphical improvements to pick from (D55).

## Where things stood on 2026-12-23

- **Released:** 0.9.1 (versionCode 14), which is 0.9.0 with the area choice fixed (D56). Its test record is in section 24.y of the archive, that of 0.9.0 in 24.x.
- **Nothing has ever been checked on a phone.**
- **Next:** 0.10.0, then 0.11.0.

## 0.10.0: is the simulation right?

Details and order: the contract.

| Work | State on 2026-12-23 |
|---|---|
| The fixes: *Head fire* figure, cliffs at *Finest*, tools and tests that failed on Windows | On `develop` |
| The validity tests, the register of claims, the card | On `develop`. The reference results are being recorded |
| Comparison with 120 real grass fires | Done: [`RESULTS.md`](../../studies/simulation-validity/annaburroo/RESULTS.md). The formula agrees with them. A whole run is far too slow in the first minutes |
| How much cliffs change the results | Done: [`RESULTS.md`](../../studies/cliff-effect/RESULTS.md). They change them a lot: the burnt area by 1.1 to 14 times. Which rule is right is not known |
| The sheet of safety wording for an instructor | Done: [`safety-wording-review.md`](../validity/safety-wording-review.md). It waits for an instructor |
| The full run, the independent check, the release | To do |

## 0.11.0: a desktop link that survives

1. Before anything that changes the link: **phone check 12**, and the **memory attacks on the desktop host**, run again on the fixed code (heavy, so the owner's yes is needed).
2. The connection contract is written (`CONTRACT-0.11.0.md`), and so is the plan of the host clean-up (`0.11.0/HOST-CLEANUP.md`). The tests that must stand before it are written (`desktop/sessionGuards.test.ts`). The clean-up itself waits for the memory attacks.
3. Reconnect after a lost link, then shared viewing.
4. Offer *Continue on this device* when the link is lost while the model is being built.

## Before beginners use the app

An NSW RFS instructor must review the safety wording. **The owner finds the instructor.** Agents contact nobody. Until then the app says that the wording was not reviewed.

## Found by the 0.10.0 checks (being corrected: D44 to D46)

| Finding | Why it matters |
|---|---|
| Every new fire starts slowly (`build` in `src/fire/spread/params.ts`, a constant for fires that start from a point). Real grass fires lit as lines reached their mean speed in about a minute; here it takes about 20 minutes to reach 90 % | The app suggests more time than there is. A change alters every result, so it is the owner's choice |
| The state of the grass is guessed from the fuel load. On the real fires this gives speeds about 25 % too low | Same direction |
| Every slope steeper than about 45 degrees stops a fire on the ground, also where trees cover it. The rule is ours, not measured | A plateau above a cliff can look safe when it is not. An expert must say which rule is right |
| The words of the intensity key allow direct attack up to 4,000 kW/m, in the TypeScript only: the C# application follows the table of 2014 ([list](../validity/dotnet-wording.md)). The old values are from a national report of 2019 that joins several agencies. The NSW RFS table of 2014 is stricter: too intense for direct attack from 500 | The app is for NSW volunteers. Numbers 22 and 23 of the instructor's sheet |

## Small items, in no release yet

| Item | Where |
|---|---|
| *Keep this line* says "Recording starts when the simulation next runs", but the clock may already be running. After play at 600x the model is computed far ahead, and recording starts only when the clock catches up: 78 s at 120x, 19 min at 10x in the measured case, or never when the run is already computed to its end. Say when it will start, or fill it from the stored history | `src/ui/recordingWords.ts`; found by reading the code and one log |
| `e2e/app.spec.ts` hit its own limit of 15 min once in the container, and passed in about 8.5 min twice. Cause unknown | `e2e/` |
| Some speed limits fail now and then, on 0.8.0 as well. Decide what they are for: a slow machine, or a real loss of speed | archive 24.x |
| Flow lines crowd together near the horizon | phone check 7 |
| The Air slice footer is hidden while probing in landscape | phone check 10 |
| The Layers panel is one element below its own limit | `e2e/layers.spec.ts` |
| Not tried: IPv6 on a real socket, a real rebinding attack, Firefox, Safari | archive 24.4 |

## Later

- **An installer for the desktop.** Today it needs Node, the source code and a command line, so it does not yet serve "all roles" (D33). After 0.11.0.
- Cards for crews and for leaders, and a library of scenarios for instructors: in the first research, never planned.
- The research "P2 backlog": heat across a valley, smoke that shades the sun, drying at night in the high country, southerly busters (`docs/research/00-synthesis.md`, section 16, item 25).

## Parked, and what would start it again

| Idea | Starts again when |
|---|---|
| Public cloud server ([notes](parked/cloud-server.md)) | someone wants to run one |
| Cliffs drawn from a map file ([notes](parked/cliffs-from-a-map-file.md)) | there is a cliff photo with a known place, a date and permission to publish |
| Rock in the fire model (H-sim) | somebody who knows fire on these escarpments can say what is right. The measurement of 0.10.0 shows that cliffs matter, and also that the planned rule would remove most of what they do. The next steps are at the end of [`RESULTS.md`](../../studies/cliff-effect/RESULTS.md) |
| Continue a run after the page is reloaded | reconnect works |
| Finer detail only where needed ([notes](parked/finer-detail-study.md)) | closed: a provisional "no" |
| A .NET version of the solver | stopped (D34, D41) |

## Questions for the owner that have a working default

| Question | Default |
|---|---|
| On a slow link, may the desktop skip pictures? The history would hold fewer | No |
| Remove the two built-in spare engines, to make the app about 156 kB smaller? | Keep them |
| If cliffs take long to build on the phone, make them faster or accept it? | Accept until phone check 3 |
