# What a photo adds to the map's walls

**What is built (2026-12-26) is not the plan below.** The plan drew the `*.fscliff` surface in place of the steep ground. At the same camera that
surface looked worse than the map's own wall: smooth bands instead of the fine layers and cracks, a saw-tooth rim, patches at the foot. So the
map keeps its own wall, and only the reading of the photo is drawn on it.

| Part | What it does |
|---|---|
| `Fs.Cliffs.App/WallPaint.cs` | From the reading's ledges, overhangs, cracks, plants and water: a picture of marks (dark, light, plants, water) in the pixels of the photo, and the distance of the 10 m ground in each pixel |
| `Fs.Map/bridge/cliff/` | The ground's own fragment shader projects each point of a steep face into the camera that was found, and takes the marks from there. Rim, foot, trees and rock layers are not touched |
| `bridge/cliff/cliffRelief.ts` (2027-01-02) | The steep triangles that ledges, overhangs, cracks or plants fall on are cut to about 2.5 m and moved out (ledge 2.5 m, roof of an overhang 3 m) or in (1.5 m under a roof, 2.5 m in a crack), at most 4 m, with no move on an edge shared with uncut ground. The turned faces are lit. No cast shadows of their own: the dark under a ledge is paint |
| `bridge/cliff/cliffShrubs.ts` | Shrubs (the land's `understorey`, `heath` and `dryShrub` models, by name) only inside the photo's plant patches, mostly on ledges and in cracks. Drawn by the land's plant shader from the same fire fields: a shrub burns and blackens when the simulated fire reaches its cell, else it stays green; no sway |

**Measured**: the ground, its walls, their height and lean (10 m height data). **Read from the photo**: where ledges, overhangs, cracks
and plants are (by the language model). **Guessed**: how far they stick out or go in, and each shrub. The fire uses none of it.

- No reading, or a reading that names nothing to draw: the map is not changed at all, and the screen says so.
- A point takes marks only if the face is steep, turns towards the camera and lies near the 10 m ground that the camera sees in that pixel
  (70 m + 4 % of the distance: the drawn wall is sharpened, so it is not exactly the 10 m ground).
- Where the camera does not see a wall, the wall stays as it was. So the gain is only on the walls that are in the photo.
- A mark on the map names the photo's source and date; a switch turns the marks off; a view colours what the camera sees.
- Not loaded at picture quality Low, nor on the 2-D map.
- The `*.fscliff` file is still written and kept (credit, camera, confidence shares). The map does not draw its surface.

The rest of this note is the plan for drawing the surface. It is kept for a later attempt: the surface would need the sharpened wall as its base.

## Give the map the data

1. C# reads the file with `CliffFile.Read(bytes, terrain)` against the 10 m terrain that the scenario really has. If it refuses, there is no layer.
   Do not check in JavaScript instead: the loader is the only place that validates.
2. C# hands over six arrays: squares, positions (x east, y north, z height, local metres), confidence, kind, rim weight, triangles; and the photo's source and date.

## Put it in the scene

| Need | How, from outside `src/` |
|---|---|
| Find the ground | `scene.getObjectByName('terrain')` (named in `terrainLayer.ts`). `SceneView.scene` is private in TypeScript only |
| Same axes | world = (x, z * uVex, -y) (`coords.ts`). Share the uniform object `uVex` of the terrain's material, do not copy its value |
| Same light | share `uSunDir`, `uSunColour`, `uSunI`, `uSkyAmb`, `uGroundAmb`, `uAmbI`, `uNight`, `uExposure`, `uFogColour`, `uFogDensity` in the same way |
| The hole | a mask texture, one texel for each 10 m square, 1 where the square is replaced. The ground's fragment shader needs one more test, "discard where the mask is 1", put into `material.fragmentShader` from outside before its first use (or with `needsUpdate`). An index list without the replaced triangles is not enough: see below |
| Clicks, places, flames, trees | leave them on the terrain. The surface takes no part in picking |
| A new scenario or a new terrain mesh | `SceneView` builds a new terrain layer: find the mesh again and put the mask back |

## The rim

The surface fits the **10 m terrain** exactly (check M7). The map does not draw that terrain: it draws a sharpened copy (`cliffSharpen`), thinned out to a
mesh of 22 to 40 m (`decimateTerrain`). So at the rim the drawn ground can be some metres above or below the surface. Two steps close this:

1. Move each point up or down by `rimWeight / 255 * (drawn height - 10 m height)` at its place. The weight is 255 on the rim and 0 one square further in.
   The drawn height comes from the terrain mesh's own triangles.
2. Hang a skirt of 5 m under the rim (edges that belong to one triangle only), in the colour of the ground. It hides what is left.

This moves the drawing at the rim, not the file and not the fire's terrain.

## What the user must see

- A mark on the surface or in the legend: "Shape guessed from a photo", with the photo's source and date. Always, not in a tooltip only.
- A view that colours by confidence: seen, partly seen, invented.
- A switch to turn the layer off. Off: the mask is empty and the ground is as before.

Size: up to 1.5 million triangles, 50 MB. Use 32-bit indices. On weak graphics cards do not load the layer.
