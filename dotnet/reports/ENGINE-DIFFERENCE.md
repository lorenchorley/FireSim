# Why the .NET application and the web application burn different areas

Measured 2026-12-26 on one scenario: Katoomba demo, preset "hot north-westerly with a late south-westerly change",
one point fire at x = -2175 m, y = 915 m at the start, seed 1, standard tier.

## In short

- **The port is right.** Given the same inputs, the .NET solver and the TypeScript solver under Node give the same
  result bit for bit: every arrival time and every snapshot, at 10, 30 and 60 minutes.
- **The TypeScript solver in the browser (Chromium) gives another result on those same inputs.** Its `Math` functions
  (`exp`, `atan2`, `pow` and others) differ from Node's by one unit in the last place in some calls. The .NET solver
  reproduces Node's, not Chromium's. So the TypeScript application itself has two answers: one in the browser, one under
  Node.
- **Embers make the small difference big.** At 60 minutes Chromium and Node differ by 10 % in area with embers
  (183.87 and 166.77 ha) and by under 1 % without (122.13 and 121.14 ha).
- **For a trainer: one run is one of many.** Changing only the seed moves the area at 60 minutes from 156 to 262 ha
  with embers, and from 115 to 132 ha without. The browser's figure and the .NET figure are both inside that range.
  Neither is "the right one".

## The three engines on the same inputs

The inputs are the messages the web application gave to its simulation worker (`init`, then `ignite`).

| time | area, TypeScript in Chromium | area, TypeScript in Node | area, .NET | cells with another arrival time, Chromium against Node |
|---|---:|---:|---:|---|
| 10 min | 3.24 ha | 3.24 ha | 3.24 ha | 10 (none burnt in one only; at most 0.00006 s) |
| 30 min | 42.39 ha | 43.83 ha | 43.83 ha | 299 (22 burnt in one only; at most 161 s) |
| 60 min | 183.87 ha | 166.77 ha | 166.77 ha | 1955 (396 burnt in one only; at most 944 s) |

- Raster: 40,000 cells of 30 m.
- .NET against Node: 0 cells differ at each time, and the snapshot hashes are the same. The same with 1 and with 4
  threads.
- The replay in Chromium gives the web application's own figures (3.24, 42.39, 183.87 ha), and the replay in .NET the
  .NET application's (3.24, 43.83, 166.77 ha). So the replay is the applications' computation.
- Versions: Node 22.24.0, Chromium 153.0.8010.12, .NET 11.

Without embers:

| time | area, Chromium | area, Node | cells with another arrival time |
|---|---:|---:|---|
| 10 min | 3.24 ha | 3.24 ha | 10 (none burnt in one only; at most 0.00006 s) |
| 30 min | 33.57 ha | 33.57 ha | 171 (none burnt in one only; at most 0.06 s) |
| 60 min | 122.13 ha | 121.14 ha | 1156 (21 burnt in one only; at most 332 s) |

The difference is there without embers from the first minutes. Embers turn it into different spot fires.

How often `Math` differs between Chromium 153 and Node 22 on the arguments the solver really passes
(`1-fsmath.md`, table 4.3): `atan2` 15.7 % of the calls, `pow` 8.8 %, `cbrt` 8.3 %, `exp` 7.8 %, `acos` 4.2 %,
`log` 3.3 %, `atan` 2.5 %, `asin` 2.2 %, `sin` 2.0 %, `cos` 1.7 %, `tan` 0.5 %. Always one unit in the last place.

## Do both applications ask the same thing?

Both send `init`, `ignite`, `run`, `run`, `run`. Compared value by value (`run.mjs diff`):

- Terrain, fuel, canopy, options (seed included), the ignition's place, radius and time: the same, bit for bit.
- Weather: temperature and humidity differ in the last digit at 8 hourly values (the preset series is computed with
  `Math`, so each application has its own). The hours concerned are after the hour compared here: the .NET solver gives
  the same snapshot hashes on either set.
- The rest of the 28 differences: load timings, dates of retrieval and the ignition's identifier.
- Calls: the replay calls `advance(600)`, `advance(1800)`, `advance(3600)` and meets the applications' figures, so the
  number of steps per call changes nothing. Both applications let Auto choose the tier and got "standard". The replay
  sets "standard", so that no clock takes part.

Auto chooses the tier from the measured speed of the machine. A machine that gets the fast tier gets another result
again, and a larger difference than the ones above (`3a-tier-difference.md`).

## How big is the spread?

.NET solver, the .NET application's inputs. Area in hectares.

**Only the seed changes** (seeds 1 to 10):

| seed | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | lowest | median | highest |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| embers, 10 min | 3.24 | 3.24 | 4.86 | 3.96 | 3.69 | 3.24 | 3.24 | 3.24 | 3.24 | 3.24 | 3.24 | 3.24 | 4.86 |
| embers, 30 min | 43.83 | 51.93 | 44.28 | 40.95 | 46.17 | 44.28 | 42.39 | 44.46 | 33.57 | 43.92 | 33.57 | 44.06 | 51.93 |
| embers, 60 min | 166.77 | 227.25 | 201.15 | 156.24 | 203.40 | 229.68 | 201.60 | 262.44 | 156.51 | 189.90 | 156.24 | 201.38 | 262.44 |
| no embers, 30 min | 33.57 | 33.57 | 33.66 | 33.57 | 35.91 | 33.57 | 33.57 | 33.75 | 33.57 | 33.57 | 33.57 | 33.57 | 35.91 |
| no embers, 60 min | 121.14 | 132.39 | 115.74 | 126.72 | 127.26 | 117.72 | 114.57 | 118.44 | 115.38 | 118.89 | 114.57 | 118.67 | 132.39 |

At 60 minutes the standard deviation is about 17 % of the mean with embers and 5 % without.

**One input changes by one step of its last digit** (seed 1). Area at 60 minutes:

| input moved | embers | no embers |
|---|---:|---:|
| nothing | 166.77 | 121.14 |
| the ground, every height (32-bit values) | 163.80 | 121.32 |
| the ground, the one cell under the fire | 171.36 | 121.14 |
| wind speed, wind direction, temperature, humidity, gust (every hour), or the fire's x, y or radius: one at a time | 166.77 | 121.14 |

So a single last digit in one input moves the area by at most 3 % here, and often not at all. The browser's difference
is larger because it is not one digit once: it is a digit in many calls, at every step.

## What this means

These are facts for whoever decides what the application should show. Nothing is changed by this report.

- Nothing to correct in the .NET solver for this: it matches its reference.
- Comparing a .NET run with a browser run of the TypeScript application hectare for hectare is not meaningful with
  embers. Compare with a Node run, or compare the spread of several seeds.
- A figure shown to a trainer from one run has the seed spread above behind it.
- Not tried: the .NET solver with `FsMath.Implementation = CoreMathSharp`, which matches Chromium's `Math` in 11 of 15
  functions but not in `pow` and `sinh` (`1-fsmath.md`, table 4.2). Not measured: other browsers, other Chromium
  versions, other places and weathers, and the TypeScript desktop host itself (it runs the solver under Node).

## How to repeat

1. Get the messages of an application, one file each, `000.bin`, `001.bin`, ... in the codec's format
   (`src/sim/remote/codec.ts`). For this report: in the web page, `Worker.prototype.postMessage` was wrapped to keep
   each message; in the .NET application, a temporary line in `SimHost.Handle` wrote `Codec.EncodeMessage(msg)`.
   Neither is committed.
2. TypeScript, Node and Chromium: `node dotnet/ts-export/replay/run.mjs FRAMES OUT [embers=off]`.
3. .NET: `Fs.Solver.Tests`, test `Replay_RecordedMessages_WritesTheFigures`, with `FS_REPLAY`, `FS_REPLAY_OUT`,
   `FS_REPLAY_THREADS` and `FS_REPLAY_RUNS` (for example `s2,seed=2;off,embers=off;w,nudge=windSpeed`).
4. Compare: `node dotnet/ts-export/replay/compare.mjs REFERENCE OTHER...`, and
   `node dotnet/ts-export/replay/run.mjs diff FRAMES_A FRAMES_B` for the messages.
