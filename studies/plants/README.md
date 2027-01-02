# Twenty local trees and shrubs to choose from

`plants.html` shows 20 plant models. Open the file in a browser: it needs no network and no server. Turn each plant, look at its bark and leaves, see it burnt and one year later, and mark it Keep, Maybe or No. The page keeps the marks in the browser; **Copy my choices** gives them as text.

The models are drawn by code. No photo, download or licence is used.

## Files

| File | What it is |
| --- | --- |
| `species.json` | The facts: names, areas, height, leaves, bark, fire, sources. The page takes its text from here. |
| `plants.html` | The built page, one file. |
| `page.html`, `page.ts` | The page and its buttons. |
| `viewer.ts` | The WebGL 2 view: one context, drawn only when something changes. |
| `things.ts`, `places.ts` | The ground, the person of 1.8 m, the height scale, the row and the three small forests. |
| `looks.ts` | Colours of each plant from `species.json`, and the texts on the cards. |
| `build.mjs`, `shots.mjs` | Build the page; take pictures and check the page. |
| `plants-sheet.jpg`, `plants-sheet-one-year-later.jpg` | All 20 with their names, green and one year after a fire. |

The models are in `dotnet/Fs.Map/bridge/looks/land/species/`. They have the shape of the map's own plant meshes (`PlantMesh`), so the map can take the chosen ones.

| File | What it is |
| --- | --- |
| `speciesModels.ts` | One recipe for each plant, its triangle limits, and `speciesMesh(id, { shape, detail, state })`. One year after a fire the box is wider, because seedlings stand round the plant: draw the mesh with the width that `wideOf` gives. |
| `plantMakers.ts` | The makers: tree or bush, spire, fern, grass tree. |
| `plantBuilder.ts` | Wood, leaf cards and the final mesh. |
| `leafSheet.ts`, `barkSheet.ts` | The computed leaf and bark pictures. |
| `speciesGlsl.ts` | The shaders. The parts `BARK` and `LEAF` are meant for the map. |

## Build and check

```
node studies/plants/build.mjs
node studies/plants/shots.mjs plants OUT_FOLDER T1,T4 whole,bark,leaves,burnt,later
node studies/plants/shots.mjs page OUT_FOLDER light,dark,phone,row,ridge,gully,slope,check
```

`NODE_ROOT` (build) and `PLAYWRIGHT_ROOT` (pictures) name the folder that holds `node_modules`, if it is not the repository. The tests of the models run with the other tests of `dotnet/Fs.Map`.

Build again after a change of `species.json` or of a model: `plants.html` is a built file.

## Limits

- The close model has at most a quarter more triangles than the plant of the same group in the map today; the simple model has no more than today.
- Values marked "estimated" on the page have no source. Each card says so.
- The look after one year is partly worked out from how the plant returns, not from a photo or a source; the page says where.
