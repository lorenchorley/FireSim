# Backlog

**Start here.** This page says what is released, what is next, and what is left. Update it when something here is done.

| Page | Holds |
|---|---|
| This page | What is left |
| [`0.10.0/CONTRACT-0.10.0.md`](0.10.0/CONTRACT-0.10.0.md) | The release being prepared |
| [`0.11.0/CONTRACT-0.11.0.md`](0.11.0/CONTRACT-0.11.0.md) | The release after it: how reconnecting and sharing work |
| [`PHONE-CHECKLIST.md`](PHONE-CHECKLIST.md) | What the owner checks on a phone |
| [`DECISIONS.md`](DECISIONS.md) | Every decision, one line each |
| [`../RELEASES.md`](../RELEASES.md) | What was released |
| [`air-slice-wind-detail-honest-speed.md`](air-slice-wind-detail-honest-speed.md) | The archive: how versions 0.3.0 to 0.9.0 were planned and built. Do not plan from it |

## Where things stand (2026-12-23)

- **Released:** 0.9.0 (versionCode 13). Its test record is in section 24.x of the archive.
- **Nothing has ever been checked on a phone.**
- **Next:** 0.10.0, then 0.11.0.

## 0.10.0: is the simulation right?

Details and order: the contract.

1. Fix three things first: the *Head fire* figure, the cliff wording at *Finest*, the tools that fail on Windows.
2. Merge the validity work that was stopped (`wip-lanes/lane-V.mbox`), in the parts and order that the contract gives.
3. Compare the model with 121 real grass fires. **Needs the owner's yes** for a 584 MB download from CSIRO.
4. Measure how much cliffs change the results.
5. Write the sheet of safety wording for an NSW RFS instructor.
6. Run everything again, write the *How sure are we?* card, release.

**Needs the owner's yes once:** the long runs, in a container with limited processors and memory.

## 0.11.0: a desktop link that survives

1. Before anything that changes the link: **phone check 12**, and the **memory attacks on the desktop host**, run again on the fixed code (heavy, so the owner's yes is needed).
2. The connection contract is written (`CONTRACT-0.11.0.md`), and so is the plan of the host clean-up (`0.11.0/HOST-CLEANUP.md`). The tests missing for the clean-up come first.
3. Reconnect after a lost link, then shared viewing.
4. Offer *Continue on this device* when the link is lost while the model is being built.

## Before beginners use the app

An NSW RFS instructor must review the safety wording. **The owner finds the instructor.** Agents contact nobody. Until then the app says that the wording was not reviewed.

## Small items, in no release yet

| Item | Where |
|---|---|
| A frame that is too big sometimes closes the link with code 1006 and not 1009, about 2 times in 10 | `desktop/server.ts`; test `desktop/main.test.ts` |
| Some speed limits fail now and then, on 0.8.0 as well. Decide what they are for: a slow machine, or a real loss of speed | archive 24.x |
| Three browser tests are wrong on a slow machine: `icon-tap:138` clicks before the camera has moved; `gallery-070:386` and `gallery:686` wait for a recording that cannot start in time. The causes are known | `e2e/`; archive 24.x |
| The statistics say "being timed" until Play is pressed | `src/sim/host.ts` |
| `check:bundle` prints `NaN` on Windows | `scripts/check-bundle.mjs` |
| `desktop-real` tests 4 and 5, and the one-use link test, assume Linux | `e2e/` |
| Flow lines crowd together near the horizon | phone check 7 |
| The Air slice footer is hidden while probing in landscape | phone check 10 |
| The Layers panel is one element below its own limit | `e2e/layers.spec.ts` |
| A research note still describes the old flat view | `docs/research/00-synthesis.md` |
| README says the app lets you "make a call about where the fire will go"; there is only the text *Predict first* | `README.md` |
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
| Rock in the fire model (H-sim) | the 0.10.0 measurement shows that cliffs matter |
| Continue a run after the page is reloaded | reconnect works |
| Finer detail only where needed ([notes](parked/finer-detail-study.md)) | closed: a provisional "no" |
| A .NET version of the solver | stopped (D34, D41) |

## Questions for the owner that have a working default

| Question | Default |
|---|---|
| On a slow link, may the desktop skip pictures? The history would hold fewer | No |
| Remove the two built-in spare engines, to make the app about 156 kB smaller? | Keep them |
| If cliffs take long to build on the phone, make them faster or accept it? | Accept until phone check 3 |
