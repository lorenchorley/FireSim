# What the map needs to draw a cliff surface

The map (`src/render`, JavaScript) is frozen. This note says how a page of the application draws a `*.fscliff` file beside it, as one more object in
the scene, without a change to `src/`. File format: `DESIGN.md`, section 3.

Built in `Fs.Map/bridge/cliff/` (geometry, shader changes, layer), `Fs.Map/CliffView.cs` and the screen `Fs.Cliffs.App`. Two points differ from the
plan below: the surface is drawn by the ground's own fragment shader (so fire, heat maps, light and night lie on the walls as on the ground), and
C# sends a seventh array, the 10 m height under each rim point. The layer is not loaded at picture quality Low, nor on the 2-D map.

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
