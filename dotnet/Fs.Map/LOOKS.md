# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: **G4 [flames with volume]** and **G9 [smoke with volume]** can be drawn. The others of the plan are in the list as not built, so *Settings* does not show them.

## The seam

`src/render` is frozen and has no place to plug a look in. It has one call that every frame goes through: `renderer.render(scene, camera)`. `bridge/looks/lookHost.ts` stands around that call. Nothing in `src/` was changed, and no build alias was needed.

- **No look on:** the call goes through untouched. The map is today's, pixel for pixel. The host is not even made until the first look is switched on.
- **A look on:** the frame has four steps.
  1. The same scene is drawn into a picture with its depth. What a look stands in for (today's flames, for example) is left out.
  2. A look that needs its own smaller picture draws it (`march`).
  3. One pass puts everything on the screen, from the pieces of the looks (`compose`): `bend`, `surface`, `over`, `finish`.
  4. Embers, arrows, names and icons are drawn over it.
- **A look that is not ready yet:** today's look stays until the browser has prepared the new one. The first picture never waits.

The private parts of the view that this needs are listed in one place, `bridge/air/sceneInside.ts`, which stops at once with a clear message when one is missing. The smallest hook that `src/render` could offer instead is a list of functions called in `SceneView.frame` in place of the one `renderer.render` call.

Data comes from the snapshot that the view shows, at the time that the view shows. A look gets it in `data(inside, snap)` and writes nothing back.

## The switches

| Where | What |
|---|---|
| `MapLooks.cs`, `bridge/looks/looks.ts` | The list of all looks of the plan. A test compares the two (id, name, built, style) |
| `SceneView.SetLooks(ids)` | Switches these on and all others off, at any time |
| `MapOptions.Looks` | What the map starts with. The simulation screen gives it what *Settings* says (`PictureStart` in `Fs.App/PictureControl.cs`) |
| `SceneView.SetPicture(MapPicture)`, `MapOptions.Picture` | How it is drawn: detail at the start, whether it is lowered by itself, calm picture, pictures per second, sharpness (`bridge/looks/picture.ts`) |
| `PictureControl.ShowView(id, on)` | For a look that is another way to see the map (heat camera, helicopter): opened on the map, not in *Settings* |
| `SceneView.LookStats()` | What is drawn now, pictures per second, time on the graphics card, level of detail |
| `SceneView.MeasureLooks(...)` | The cost of each look alone and of all together, or of the sets that are given |

*Settings* shows a look as soon as `Built` is true. Nothing has to be added there. What a row of `MapLooks.cs` says:

| Column | Meaning |
|---|---|
| `Group` | The heading in *Settings*: fire, smoke, embers, land, sky, camera |
| `Control` | `Switch`: a costly look with its own switch. `Small`: one of the *Small extras*. `Style`: one way to draw the flames or the smoke. `View`: opened on the map. `Phone`: a light look of a phone |
| `From` | The lightest quality that has it: `Light`, `Balanced`, `Everything`, or `OnlyByHand` |
| `Style` | `flames` or `smoke`. Of two looks with the same style only the first of the list is drawn |

Which quality gives what, the start value and the limits of light, medium and heavy are in `Fs.App/GraphicsModel.cs`. On a computer that is not measured, the map starts with *Balanced*.

### How the settings of today and the new ones fit together

- **On a computer** *Settings* has *Graphics*. The older *Picture quality* is in it as *Detail of the land*, with the same saved value.
- **On a phone** *Settings* has *Performance*. There *Land and trees* takes the place of *Picture quality* (full is high, simple is medium or low, off is low without trees). A value saved before still holds until the person chooses a quality or the land.
- *Performance of the simulation* (Saver, Balanced, Detail) stays under *Simulation* on both: it is the detail of the engine. On a phone where nothing was chosen yet, Saver also means *Save battery*.
- The older list `firesim.looks` is still read, as *My own*, until something is chosen in *Graphics*. It is not written any more.
- Which section shows depends on the kind of device, not on the size of the window. `?device=computer` or `?device=phone` chooses it for a test.

### The light looks of a phone

`PhoneLooks.All` in `Fs.App/PhonePicture.cs` is empty today. To add one: a row there (id, part, the level it belongs to, built), and a row with `LookControl.Phone` in `MapLooks.cs` and `looks.ts`. The level is then offered in *Settings* and the map gets the id. Today *Full* is offered for the land only, and *Light and sky* does not show.

## Speed

- The smaller picture has half the side of the map (at most 640,000 pixels). When the map stays below 30 pictures per second for one second, the detail goes one level down: a smaller picture and fewer steps. There are four levels (`stepDown.ts`), and for one second after a change nothing is judged. When the last one is still too slow, `LookStats().TooSlow` says so.
- Today's map draws a running fire at 30 pictures per second at most, so the limit in the code is 28.
- Noise is read from a small 3-D picture made once, a few milliseconds at a time. It is made between the frames, so a slow map does not wait longer for it. No shader computes noise.
- No shader reads a texture with an automatic level inside a loop. On Windows that makes the preparation long.

**Not measured on a real graphics card yet.** What is known comes from a browser that draws in software (recorded run *katoomba3-standard*, 640 x 360, detail 0, smaller picture 320 x 180). It says nothing about pictures per second on a real computer, only about the parts:

| View | Today's scene (ms) | Flames and smoke (ms) | Joining (ms) | Ready after (ms) |
|---|---|---|---|---|
| Near, minute 24, with trees | 638 | 395 | 60 | 568 |
| In the flames, minute 8, no trees | 413 | 366 | 46 | 644 |
| Wide, minute 8 | 1166 | 104 | 29 | 757 |
| Middle, minute 24 | 451 | 289 | 21 | 467 |

A new snapshot costs 40 to 70 ms on the processor, once. The time that Windows needs to prepare the shaders is not measured.

## What is simulated and what is decoration

**G4, flames with volume**

| From the simulation | Decoration |
|---|---|
| Where flames stand: only in cells that the fire has reached, as long as today's flames | The shape and the movement of the tongues |
| Flame height, spread rate, time of arrival, intensity (it makes the flame a little hotter) | Colour from an assumed temperature: 900 K at the tips to 1500 K at the foot |
| Lean: today's rule, from the wind | How deep the high part of the front is: about as deep as it is tall. Behind it flames are low and in patches |
| | Far away, flames are drawn larger than they are, by today's rule, so that the front stays visible |

**G9, smoke with volume**

| From the simulation | Decoration |
|---|---|
| Where smoke is and how much, from the air of the standard and high detail | Billows inside a cell of the air (100 m or more). They only take smoke away, never add any |
| Its height over the ground, and the shade on the ground from the real sun | The drift of the billows with the mean wind |
| | Dark where the air is hot, pale where it has cooled |
| | Smoke nearer than 700 m to the eye is drawn thinner, down to a small part of it at the eye. Drawn as it is, a person inside it would not see the fire |

How thick the smoke looks comes from the model's own smoke, with a physical estimate written in `volume/smokeField.ts` (`LOSS_PER_UNIT`). The fast detail has no smoke in its air. There the same estimated column as today is drawn, and `LookStats().Volume` says `estimated`.

## How to add a look

1. Write `bridge/looks/<id>/<name>Look.ts`: a class with the interface `Look` of `lookTypes.ts`.
2. Give it a `compose` piece, a `march`, or objects of its own in the scene. An object with `renderOrder` 9 or more lies over the smoke. Start every name in your shader text with the look's id.
3. Add it to `looks` in the constructor of `lookHost.ts`, and set `built` to true in its rows of `looks.ts` and `MapLooks.cs`. These three lines are the only shared ones.
4. Tests: the snapshot has the same bytes before and after (rule 1, `fingerprint` in `testRun.ts`), and nothing is shown that the simulation does not have (rule 2).
5. Write its two columns above, look at pictures, and measure.

## Looking and measuring

```
node build-looks-page.mjs RUN_FOLDER OUT.html [TIMES]      one file with a recorded run, opens in any browser
node looks-page/shoot.mjs OUT.html FOLDER NAME=HASH ...    pictures in the container
```

The page has a switch for each look, three views, the recorded times, and *Measure*. It writes the figures on the page.

## Who can do what side by side

Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

| Lane | Looks | Folder | Uses | Take care |
|---|---|---|---|---|
| A | G5 [light from the fire], G16 [burnt ground] | `ground/` | `surface` | Reads the arrival and intensity of `volume/flameField.ts`. The burnt state must stay readable |
| B | G6 [hot air], G20 [film camera] | `camera/` | `bend`, `finish` | Exposure must not change the colours of the layers and their keys (rule 3). No fast change of brightness (rule 4) |
| C | G19 [real sky and storm cloud], G10 [inside the smoke] | `sky/` | replaces `sky`, `over` | Smoke light comes from today's sun and sky values. G10 reads `SMOKE_READ` and decides how much of the thinning near the eye stays |
| D | G12 [glowing embers], G13 [ember storm] | `embers/` | replaces `embers`, own objects | Embers lie over the smoke today, thick smoke does not hide them |
| E | G15 [trees that burn], G17 [real ground and rock] | `land/` | own objects and materials | The hardest: trees and ground are drawn by materials of `src/render`, and `replaces` has no word for them yet. Add `trees` and `ground` to `TodayPart` first. Pictures from elsewhere need a recorded licence |

A and B can start at once. C should agree with this lane on `marchGlsl.ts`, which stays with G4 and G9.
