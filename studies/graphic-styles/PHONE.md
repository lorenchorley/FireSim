# The phone page: what a phone can carry

`phone-looks.html`, one file, opens from disk on a computer and on a phone. It shows twenty proposals (`list-phone.json`), the *Performance* settings as they would be, and it measures the phone that opens it. Decision D59, plan and budget in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), "What a phone can carry".

## The rule that makes it different from the pages before

The map already draws the land. So the land here is a **finished picture**, made once: colour, distance, kind of ground, time of arrival of the fire (textures of 360 x 640, portrait; made at build time from `land.glsl` and `kept.glsl` and embedded, or drawn once at start). A proposal is only what is drawn **over** it, and its cost is measured without the land.

- **Budget:** each proposal at most 0.5 ms on the owner's computer (Intel Arc 140T) at 360 x 640; the *Balanced* set together at most 2 ms; *Best picture* at most 5.5 ms.
- **How:** textured cards and points (instanced), one or two full-screen passes at most, no march through a volume, at most 8 texture reads in a full-screen pass, no loops over noise. Small prepared pictures (a sheet of flames 4 x 8, a sheet of smoke puffs 4 x 4, at most 512 x 512 each) are drawn by our own shaders at build time, never taken from elsewhere.
- Cards overlap: count how often a pixel is painted, and keep the mean below 3.

## The parts

| File | Content | Who |
|---|---|---|
| `phone/base.mjs`, `phone/engine.js` | The land pictures, the drawing order, the interface below, timing | page agent |
| `phone/fire.js` | P1, P2, P3, P4, P9, P10 and the sheet of flames | fire agent |
| `phone/smoke.js` | P5, P6, P7, P8, P12, P13, P14, P18 and the sheet of puffs | smoke agent |
| `phone/land.js` | P11, P15, P16, P17, P19, P20 | page agent |
| `phone-looks.html` | The page | page agent |

```js
// Every look: an object in the list that its file exports.
{ id: 'P1', make(gl, base) { ... return { draw(state), free() } } }
// state: { time, width, height, view: 'far' | 'near', wind: [x, y], arrival: seconds, quality: 0 off, 1 simple, 2 full, scale }
// base:  { colour, depth, kind, arrival, noise, camera(view), project(view, x, y, z), front(view) -> Float32Array of points on the fire's edge with height, flames(view) }
```

## The page

1. **A phone in the middle** with the moving picture and all of *Balanced* on; two views (near, far) and day or night.
2. **The settings beside it**, working: *Quality* (Automatic, Save battery, Balanced, Best picture, My own), *Pictures per second* (15, 30, 60), *Sharpness* (50, 75, 100 %), *Fire*, *Smoke*, *Embers*, *Land and trees*, *Light and sky* (off, simple, full), *When the phone gets warm*, *When you do not touch the map*. Under it three bars: how much of a picture's time is used on a strong phone, a mid-range phone and an old phone, marked as an estimate.
3. **The twenty proposals**: moving, *Off* to compare, the measured cost, what it does on each kind of phone, whether the simulation has it, Keep / Maybe / No. Same key and same *Copy my choices* as the pages before (own storage key).
4. **Test this phone**: 20 to 40 seconds, each look and the three sets, with the timer of the graphics card where the browser offers it, otherwise many pictures in a row and a wait until they are done. The result is a short text to copy: chip as the browser names it, size of the screen, ms for each look. Nothing is sent. The page is usable on a phone held upright, with large buttons.
