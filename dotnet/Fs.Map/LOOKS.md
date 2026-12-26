# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: **G4 [flames with volume]**, **G9 [smoke with volume]**, **G12 [glowing embers]**, **H11 [embers that fly far]** and **J9 [small fires join]** can be drawn, and with G4 and G9 also **H1 [crown fire]**, **H4 [flames behind dark smoke]**, **H6 [smoke that shows the fuel]**, **H7 [smoke in the valley]** and **J7 [smoke under a lid]**. The others of the plan are in the list as not built, so *Settings* does not show them.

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

### What a look can use

| Need | Where |
|---|---|
| Leave out something of today | `replaces`: `flames`, `smoke`, `embers`, `sky`, `trees`, `ground`. The coloured layers and their keys are painted on today's ground: leave `ground` out only while none of them is shown (rule 3) |
| Flames, smoke, ground height, noise in a shader | `needs` names `flames` or `smoke`; the blocks of `fieldsGlsl.ts` read them. They are filled from the snapshot by `fields.ts`, once for all looks, also when G4 and G9 are off. Before the first drawing with noise, ask `fields.noiseReady()` in `prepare` |
| Another sun or sky light, more or less haze, how thick smoke is at the eye | `light` writes `uSunLight`, `uSkyLight`, `uLightExposure`, `uFogColour`, `uFogDensity`, `uSmokeNear`. Smoke and all looks follow, today's materials do not |
| Move what is seen (hot air) | `bend` |
| Light or shade on ground and trees | `surface` |
| Something in front of the picture | `over` |
| The camera: exposure, glare, blur, heat camera | `develop` makes its own small pictures from the joined picture, which is linear and keeps what is brighter than the screen. `finish` then brings the result to 0 to 1 |

Embers, arrows, names and icons are drawn after the camera: glare and blur do not reach them.

A look writes nothing back to the snapshot.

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

- The smaller picture has half the side of the map (at most 640,000 pixels). When the map stays below 30 pictures per second for one second, and the graphics card is the reason, the detail goes one level down: a smaller picture and fewer, longer steps. There are four levels (`stepDown.ts`). When the last one is still too slow, `LookStats().TooSlow` says so.
- The first four seconds after opening, and one second after each change, are not judged. After 15 seconds with room the finer level is tried again. Each time that it proves too slow, the wait doubles.
- From far away (500 to 1500 m from the flames) the side of the smaller picture shrinks by a tenth.
- The smoke over the front (H4) is read once for several steps of the flames. A ray ends behind flames or smoke that let less than 4 % through.
- A new snapshot is worked in over three frames: flames first, then the smoke, then its light. `dataMs` is the longest of the three.
- *Measure* draws only its own frames. The map's own frames, thirty a second, used to come in between, and each measured frame waited for them as well: figures over 33 ms measured before this were about twice too high.
- Today's map draws a running fire at 30 pictures per second at most, so the limit in the code is 28.
- Noise is read from a small 3-D picture made once, a few milliseconds at a time. It is made between the frames, so a slow map does not wait longer for it. No shader computes noise.
- No shader reads a texture with an automatic level inside a loop. On Windows that makes the preparation long.

Measured on the owner's computer (Intel Arc 140T, Windows, D3D11) at commit de9df009, picture 823 x 942, minute 30, detail 0, while other work kept 12 processors busy. Median time of a frame / 95 % of the frames (ms), then the time on the graphics card:

| View | Today | G4 | G9 | Both |
|---|---|---|---|---|
| Near | 11 / 14 | 17 / 22, card 12.7 | 15 / 18, card 7.8 | 11 / 28, card 6.7 |
| Above the front | 6 / 9 | 12 / 21, card 6.4 | 12 / 17, card 7.2 | 16 / 19, card 11.7 |
| Wide | 10 / 21 | 20 / 44, card 11.9 | 20 / 27, card 11.0 | 27 / 47, card 14.2 |

Ready 360 ms after the first opening. In use: 29 to 30 pictures per second at detail 1.

Second measurement at commit c2a4527c with H1, H4 and H6, minute 8, 1024 x 576. Time on the graphics card in all / of it the walk along the rays (ms):

| View | G4 | G9 | Both | Both, detail 2 |
|---|---|---|---|---|
| Near | 19.2 / 7.8 | 16.5 / 3.9 | 32.3 / 21.5 | 17.8 / 7.0 |
| Above the front | not noted | not noted | 24.2 / 16.7 | 12.5 / 5.3 |
| Wide | not noted | not noted | 9.7 / 1.6 | 8.9 / 0.9 |

**After it** the walk was changed to cost less near the front, and may cost more in the wide view. That is not measured yet.

## What is simulated and what is decoration

**G4, flames with volume**

| From the simulation | Decoration |
|---|---|
| Where flames stand: only in cells that the fire has reached, as long as today's flames | The shape and the movement of the tongues |
| Flame height, spread rate, time of arrival, intensity (it makes the flame a little hotter) | Colour from an assumed temperature: 900 K at the tips to 1500 K at the foot |
| **H1, crown fire:** where there are trees and the simulated flame is as high as they are, or half as high in the crown phase of the model. The height is the simulated one and is not raised | How closed the wall is there, how deep, and how uneven its tips |
| Lean: today's rule, from the wind | How deep the high part of the front is: about as deep as it is tall. Behind it flames are low and in patches |
| | Far away, flames are drawn larger than they are, by today's rule, so that the front stays visible |
| | Round the eye 3 to 16 m stay almost clear of flame, more for higher flames: a person in the fire then sees folds and gaps. In a real fire the view would be one bright surface |

**G9, smoke with volume**

| From the simulation | Decoration |
|---|---|
| Where smoke is and how much, from the air of the standard and high detail | Billows inside a cell of the air (100 m or more). They only take smoke away, never add any |
| Its height over the ground, and the shade on the ground from the real sun | The drift of the billows with the mean wind |
| **H6, smoke that shows the fuel:** black over the hottest flames, grey from grass, white from damp fuel. The simulated intensity, fuel type and fuel moisture of the places that burn now say which; the way back along the simulated wind says whose smoke it is | The simulation moves one kind of smoke only: its colour is worked out here. How black, grey and white it is, and that it pales as it cools |
| **H4, flames behind dark smoke:** dark smoke holds back blue and green more than red, so fire behind it is deep red. Only where the model has smoke | Near the flames the smoke of a cell is gathered into billows with gaps, three times as thick. They stand on the flames and lean with them. Their movement, and the red light in them |
| **H7, smoke in the valley, and J7, smoke under a lid:** smoke lies in flat sheets where the simulated air around it stands still: slower than 2 to 5 m/s, rising or sinking slower than 0.3 to 1.2 m/s, and not warm from the fire. H7 is the part near the ground, J7 the part from about 200 m up. A column of warm rising air stays a column. Where the smoke is and how high comes from the model alone | The sheets themselves, their even upper side and how slowly they move |
| | Smoke nearer than 700 m to the eye is drawn thinner, down to a small part of it at the eye. Drawn as it is, a person inside it would not see the fire |

How thick the smoke looks comes from the model's own smoke, with a physical estimate written in `volume/smokeField.ts` (`LOSS_PER_UNIT`). The fast detail has no smoke in its air. There the same estimated column as today is drawn, and `LookStats().Volume` says `estimated`.

H1 needs G4, H6, H7 and J7 need G9, and H4 needs both: alone they draw nothing. They are parts of the same walk, so each alone costs nothing in a measurement.

Not drawn on purpose: trees ahead of the front that catch fire like torches, as in the sketch of H1. The simulation does not say that they burn.

**G12, glowing embers**

| From the simulation | Decoration |
|---|---|
| One drawn ember for each simulated ember in the air: its place and its temperature | Its size on the screen: at least about 2 points wide, so that it stays visible from far away |
| The way it moves: the simulated wind where it is, less today's fall through the air | Each one flies 2 to 4 seconds through its simulated place, then starts again, as in today's picture. The snapshot does not say which ember is which |
| Colour: its temperature, yellow white while it flames, orange to dark red while it glows | A little cooling during the drawn flight, small turns, the tail, and its shape: a flake near the eye, a point from afar. Few are large and bright, many small, because the snapshot does not say of which kind each ember is |
| Thick simulated smoke hides it, when G9 is on | The speed: 12 times the simulated one far away, down to 1.5 times near the eye. Today's is 16 times everywhere |

**H11, embers that fly far**

| From the simulation | Decoration |
|---|---|
| Only embers that lit a fire: where each came from, where it landed, how high and how long it flew | The flight is shown again and again during the first 10 minutes of the new fire |
| The landing place, and when the fire began there | The way between the two ends: straight on the map, a smooth curve in height, over any ridge |
| | The place glows as 2.5 m, larger from far away |

A snapshot names the embers that lit a fire only afterwards. Which ember in the air will light the next one is not known, and the picture does not pretend to know: every ember of G12 can.

**J9, small fires join**

| From the simulation | Decoration |
|---|---|
| Middle, size and burning state of each small fire: the burnt cells that hang together with the place where it began | Its warm light on the ground and the trees around it, stronger at night, with a slow breath |
| The moment when it joins an older fire, or has more than 80 cells: then its own light ends | Two small fires do not lean towards each other. The flames belong to G4 |

**Cost of the embers.** G12, H11 and J9 are cheap by their making: three drawings of small rectangles, no picture of their own, and work on the processor only when a snapshot arrives. They belong together under *Small extras*. Not measured on a graphics card yet; the limit for all embers together is 3 ms at 1280 x 720 on the owner's computer. Their time is not in `SceneMs`, `MarchMs` or `ComposeMs` (they are drawn after the camera): only the time of the whole frame, `MeasureLooks()`, has it.

**Real or decoration, for a trainee.** Every ember that G12 and H11 draw is a simulated one and can start a fire, or has done so. The fine embers of G13, J8 and J10, when they are built, are smaller and never land.

## How to add a look

1. Write `bridge/looks/<id>/<name>Look.ts`: a class with the interface `Look` of `lookTypes.ts`.
2. Give it a `compose` piece, a `march` (its own smaller picture), or objects of its own in the scene. An object with `renderOrder` 9 or more lies over the smoke. Start every name in your shader text with the look's id.
3. Add it with `this.add(...)` in the constructor of `lookHost.ts`, and set `built` to true in its rows of `looks.ts` and `MapLooks.cs`. These three lines are the only shared ones.
4. Tests: the snapshot has the same bytes before and after (rule 1, `fingerprint` in `testRun.ts`), and nothing is shown that the simulation does not have (rule 2).
5. Write its two columns above, look at pictures, and measure.

## Looking and measuring

```
node build-looks-page.mjs RUN_FOLDER OUT.html [TIMES]      one file with a recorded run, opens in any browser
node looks-page/shoot.mjs OUT.html FOLDER NAME=HASH ...    pictures in the container
```

The page has a switch for each look, three views, the recorded times, the number of pixels, the detail, night, and *Measure*. It writes the figures on the page. `OUT.html#size=1280x720&measure=1` measures at once, with that many pixels.

`node looks-page/ember-views.mjs OUT.html` adds two views to a finished page: *Where an ember lit a fire* and *In the embers*.

## Who can do what side by side

The lanes and their looks are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), *Lanes of the desktop looks*. Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

`lookHost.ts`, `lookTypes.ts`, `composePass.ts`, `fields.ts` and `fieldsGlsl.ts` belong to the lane of fire and smoke. If a place is missing there, ask for it instead of adding a second one.
