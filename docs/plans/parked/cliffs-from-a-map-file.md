# Cliffs drawn from a map file (parked)

**Parked on 2026-12-23 (decision D41)** until there is a cliff photo with a known place, a date and permission to publish. The unfinished work is `../wip-lanes/lane-B.mbox`. Written on 2026-11-08 as lane B of 0.10.0 and kept as it was.

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **B** cliffs data path (15b) | a per-site cliff override file that changes the drawing only | `src/scenario/*` (a loader), `src/render/*` (the cliff look's style and overrides), `public/demo/*/cliffs.geojson` (synthetic fixtures live under tests, not in `public/demo`), the Data sets card sentence, tests | the fire model and anything the simulation reads (rule 10) |

### 4.5 Lane B: the cliffs data path (15b)

Read plan 15b, 9d (H-look, rule 10) and `studies/cliff-from-photo/`. Build the **mechanism** and nothing that needs data nobody has: an optional per-site `cliffs.geojson` (lines or polygons, each with an optional bare-rock share, a rock style id, a profile hint and credit/`capturedOn`) read next to `vegetation.geojson`, validated by a pure loader with unit tests (malformed files are refused with a plain message, never a crash), applied **to the drawing only** (the H-look shader's rock share and style and the sharpening of the profile), with the Data sets Terrain card saying "hand-mapped for N cliffs" and the credit, and `public/demo/provenance.json` taking the file's source and licence. **Nothing the simulation reads may change (rule 10; H-sim stays blocked)**: a test shows snapshot hashes and slopes identical with and without an override. No file is added to `public/demo` (there is no data: say so; fixtures live under the tests). Also write the short guide for the person who will map a cliff (`docs/cliffs-data.md`: the format, what a photo can and cannot give, 15b's honesty rules). The photo-to-depth tooling (a 1.3 to 1.6 GB model run on a desktop) is **not** built: say why (models are not reachable here, the output is not measured geometry).
