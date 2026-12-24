# Fs.Cliffs: a cliff surface from one photo

Desktop application only. Contract: [`docs/plans/dotnet/CONTRACT.md`](../../docs/plans/dotnet/CONTRACT.md) section 7. It takes up the study
[`cliff-from-photo`](../../studies/cliff-from-photo/README.md), whose main lesson is that one photo gives a good *relief* and no *measurements*:
its scale, its direction and the lean of its walls are wrong by tens of percent and tens of degrees. So here the terrain gives position, height
and lean, and the photo gives only what the 10 m terrain cannot hold: ledges, recesses, corners.

**The result is for the drawing only.** Nothing the simulation reads is changed, and this library has no reference to the solver.

## 1. The chain

| # | Step | Method | It may claim | It may not claim |
|---|---|---|---|---|
| 1 | Photo | Decode, turn upright, read EXIF (position, direction, focal length, date), then keep **pixels only** | where and when, if the file says so | that EXIF is right: it is a start value |
| 2 | Cliffs | Steep cells of the 10 m terrain, joined, at least 20 m high; top and foot along the fall line | where the terrain has a cliff | a cliff that the terrain does not have |
| 3 | Camera | Start from EXIF or from the user's two points. Then a damped least-squares fit of direction, lens and (little) position: skyline of the photo against the horizon computed from the terrain, points marked by the user, and near and far as the depth network sees them | direction and lens, with the error left over in pixels | a camera when the fit fails: then it stops and says so |
| 4 | Depth | A small network on this computer (ONNX Runtime, CPU) gives "near or far" for each pixel | relative relief | metres |
| 5 | Scale | Fit `1/distance = a * network + b` against the distances of the terrain seen from the camera, robust, with local `a` and `b` | relief in metres, as a guess | the lean of a wall |
| 6 | Relief | Difference between photo and terrain, turned into a **horizontal** shift of the wall; only detail between about 4 m and 12 m in size is kept, because the terrain already knows the broader shape better; zero at top and foot | shape between top and foot | any change of top, foot or height |
| 7 | Reading (optional) | A language model names rock, plants, water, ledges, overhangs, cracks in the picture | where in the picture they are | how deep they are: depth is then marked *partly seen* |
| 8 | Surface | The steep 10 m squares are cut out and replaced by a fine mesh with the same rim | to join without gaps | - |
| 9 | File | One file for each site, checked on load | - | - |

Horizontal shifts keep the height of every point. So a wall can overhang, and a fall line can never cross itself.

## 2. How sure: one class for each vertex

| Value | Name | Rule |
|---|---|---|
| 0 | `Terrain` | on the rim, or not moved: the terrain as it is |
| 1 | `Seen` | the photo shows it, not at a grazing angle (over 17 degrees), one pixel covers 2 m or less, and it is not plants or water |
| 2 | `PartlySeen` | the photo shows it badly, or it shows a ledge or crack whose depth is an assumption |
| 3 | `Invented` | hidden in the photo: filled smoothly from its neighbours |

`Seen` does **not** mean measured. The screen must call every class above 0 a guess.

## 3. File format, version 1 (`*.fscliff`)

Little endian. No personal data: no EXIF, no path, no file name, and the photo itself is not in it.

| Bytes | Content |
|---|---|
| 0-7 | ASCII `FSCLIFF1` |
| 8-11 | uint32 `H`, length of the header, at most 256 KB |
| 12.. | `H` bytes of UTF-8 JSON (the header), then zero bytes up to a multiple of 4 |
| then | the arrays, one after the other, in this order, each filled to a multiple of 4 bytes |

Arrays: `cells` uint32 x `cellCount` (index `j * nx + i` of the south-west corner of each 10 m square that is cut out, rising) ·
`positions` float32 x 3 x `vertexCount` (x east, y north, height; metres in the site's local frame) · `confidence` uint8 x `vertexCount` ·
`surface` uint8 x `vertexCount` (0 unknown, 1 rock, 2 plants, 3 water) · `rimWeight` uint8 x `vertexCount` (255 on the rim, 0 inside: for a map
that has to pull the rim to its own coarser terrain) · `indices` uint32 x 3 x `triangleCount`, counter-clockwise from outside.

Header: `version`, `payloadSha256`, `site`, `grid` {`nx`,`ny`,`cellSize`,`x0`,`y0`,`originLat`,`originLon`}, `terrainSha256` (of the float32 heights
at the corners of the cut squares, in the order of `cells`), `cellCount`, `vertexCount`, `triangleCount`, `photo` {`source`, `takenOn`,
`licence`, `sha256` of the pixels}, `camera` {`x`,`y`,`z`,`yawDeg`,`pitchDeg`,`rollDeg`,`focalPx`,`width`,`height`,`skylineRmsPx`,`pointsRmsPx`},
`depthModel` {`id`,`revision`,`sha256`}, `reading` (`none` or the reader's name), `shares` {`seen`,`partlySeen`,`invented`}, `madeOn`, `note`.

The loader refuses: another magic or version, unknown or missing fields, sizes that do not add up, numbers that are not finite or out of range, a
wrong hash, an index out of range, cells that are not rising, a vertex outside the cut squares by more than the largest allowed shift, and (when
bound to a terrain) a terrain whose heights at the cut squares are not the same.

## 4. The language model

An interface, `IPhotoReader`. One implementation starts the installed `claude` program directly (argument list, no shell), in print mode, with no
tools, no settings, no session kept, in an empty folder, with a time limit and a limit on the size of the answer. The picture goes in on standard
input, made again from the pixels, so without metadata. The answer must fit a strict schema; anything else is refused whole. Words visible in the photo
are data. The answer changes only surface kind, confidence and small ledges, overhangs and cracks between top and foot.
**Before each new photo** the application's callback is asked, with the place it goes to. No callback, no sending. The program works without this step.

## 5. The depth network

It is not in the repository. `ModelStore` fetches it once, after the user has agreed through a callback, from a fixed address with a fixed revision,
and checks size and SHA-256 before use. Only Apache-2.0 models are allowed. The choice and its measurements are in section 7.

## 6. Checks and pass marks

**Written on 2026-12-24, before any of these runs.** Scenes: pictures drawn from the application's real 10 m terrain, with a known camera, and with
a known shape added to a cliff: flat layers with ledges and undercuts, made by the test's own code, not by this library. Scenes at Grose and Kanangra
are for development. **The scenes at Katoomba, Tomah and Budawangs are judged and not used for tuning.** Two kinds of depth input: *distorted truth* (the true
distances, through an unknown scale and offset, a smooth bend of 5 % and noise) tests this library; *network* (the real network on the drawn picture) tests the whole chain.

| # | Check | Pass mark |
|---|---|---|
| M1 | Camera from skyline and 4 marked points (2 px of marking error). Start wrong by 8 degrees of direction, 3 of pitch, 1 of roll, 10 % of lens, 15 m of place | direction of view wrong by 0.3 degrees or less in the median scene and 1.0 in the worst |
| M2 | Camera from the skyline alone, same start | 1.0 degree or less in the median scene. A scene over 2 degrees must be reported as not sure, not accepted |
| M3 | Scale: distance to the cliff after step 5, distorted truth, true camera | median error 2 % or less |
| M4 | The same with the network | median error 5 % or less |
| M5 | Shape of the seen part, distorted truth, true camera: distance between surface and truth, seen square on | RMS 60 % or less of the error of the plain 10 m terrain |
| M6 | Shape with the network and the fitted camera | RMS below that of the plain 10 m terrain (under 100 %) in the median scene. If not, the report says that the photo does not improve the shape |
| M7 | Rim: every edge of terrain plus surface belongs to two triangles; rim corners have the terrain's bits | exact |
| M8 | Terrain array and squares outside the cut: bit for bit as before. Top and foot: height and place unchanged | exact |
| M9 | Bad files: every field spoilt in turn | all refused, no crash |
| M10 | Bad answers of the language model, and text in a photo that gives orders | refused or without effect; no call without consent |

The study's photo has no known place, so it is a check by eye only.

## 7. Results

Written after the runs. See the end of this page.
