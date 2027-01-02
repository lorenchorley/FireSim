# The chosen looks on the 3-D map

The twelve looks that the owner chose are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). This page says how they are built into the map, how to add one, and what in each of them is only decoration.

State: what can be drawn has `built: true` in [`looks.ts`](bridge/looks/looks.ts), and the same in `MapLooks.cs`. The others are in the list as not built, so *Settings* does not show them. The heat camera, the heat lens, the training lines and the helicopter (H20, J19, J20, J18) are opened in the *View* menu of the map, on a computer.

## The seam

`src/render` is frozen and has no place to plug a look in. It has one call that every frame goes through: `renderer.render(scene, camera)`. `bridge/looks/lookHost.ts` stands around that call. Nothing in `src/` was changed, and no build alias was needed.

- **No look on:** the call goes through untouched. The map is today's, pixel for pixel. The host is not even made until the first look is switched on.
- **A look on:** the frame has four steps.
  1. The same scene is drawn into a picture with its depth. What a look stands in for (today's flames, for example) is left out.
  2. A look that needs its own smaller picture draws it (`march`).
  3. One pass puts everything on the screen, from the pieces of the looks (`compose`): `bend`, `surface`, `over`, `finish`.
  4. Embers, arrows, names and icons are drawn over it.
- **Only plain looks on** (`plain` in `lookTypes.ts`: they change or add objects of the scene and never read the picture): the scene goes straight to the screen. Steps 1 and 3 are not paid for.
- **A look that can never be prepared** (`broken`): today's look stays, and the host asks for no more frames for it.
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
| `Control` | `Switch`: a costly look with its own switch. `Small`: one of the *Small extras*. `Style`: one way to draw the flames or the smoke. `Part`: a part of other looks, with its switch under the first of them. `View`: opened on the map. `Phone`: a light look of a phone |
| `From` | The lightest quality that has it: `Light`, `Balanced`, `Everything`, or `OnlyByHand` |
| `Style` | `flames` or `smoke`. Of two looks with the same style only the first of the list is drawn |
| `Needs` | For a `Part`: the looks without which it draws nothing. While one of them is off, the part is off and its switch is closed. When it comes on again, the part comes back as the person had it. No quality holds a part without them |

Which quality gives what, the start value and the limits of light, medium and heavy are in `Fs.App/GraphicsModel.cs`. On a computer that is not measured, the map starts with *Balanced*. It also does after a measurement with less than 5 km of burning edge on the map (`GraphicsModel.FIRE_FROM_KM`; the edge of the fire, but no more than its burning cells side by side): the costly looks draw little with a small fire, so a fast result says nothing about a large one. *Settings* says what was missing.

### How the settings of today and the new ones fit together

- **On a computer** *Settings* has *Graphics*. The older *Picture quality* is in it as *Detail of the land*, with the same saved value.
- **On a phone** *Settings* has *Performance*. There *Land and trees* takes the place of *Picture quality* (full is high, simple is medium or low, off is low without trees). A value saved before still holds until the person chooses a quality or the land.
- *Performance of the simulation* (Saver, Balanced, Detail) stays under *Simulation* on both: it is the detail of the engine. On a phone where nothing was chosen yet, Saver also means *Save battery*.
- The older list `firesim.looks` is still read, as *My own*, until something is chosen in *Graphics*. It is not written any more.
- Which section shows depends on the kind of device, not on the size of the window. `?device=computer` or `?device=phone` chooses it for a test.

### Pictures per second and sharpness on a phone

- *Fewer pictures when you do not touch the map*: 15 per second when nobody has touched the map **and** the time of the fire has not moved on for ten seconds. A person watches a playing fire without touching it, so a playing fire keeps the chosen number. *Save battery* asks for 15 all the time.
- *Sharpness* is Low, Middle or All dots: 50, 75 or 100 % of the side of the sharpest picture that the phone and the detail of the land allow. Settings shows the size in dots under each. The sketches of the phone page used 180 and 270 dots across; the 3-D map needs more, because it shows thin lines, arrows and icons.

### The light looks of a phone

`PhoneLooks.All` in `Fs.App/PhonePicture.cs` is empty today. To add one: a row there (id, part, the level it belongs to, built), and a row with `LookControl.Phone` in `MapLooks.cs` and `looks.ts`. The level is then offered in *Settings* and the map gets the id. Today *Full* is offered for the land only, and *Light and sky* does not show.

## Speed

- The smaller picture has half the side of the map (at most 640,000 pixels). When the map stays below 30 pictures per second for one second, and the graphics card is the reason, the detail goes one level down: a smaller picture and fewer, longer steps. There are four levels (`stepDown.ts`). When the last one is still too slow, `LookStats().TooSlow` says so, and a notice on the map offers the plain picture with one tap (*Use plain*). This also happens in the first seconds after the map has opened.
- The first four seconds after opening, and one second after each change, are not judged. After 15 seconds with room the finer level is tried again. Each time that it proves too slow, the wait doubles.
- The smoke has a picture of its own with half the side of that one: a quarter of the rays. It holds the light of the smoke, and how much smoke lies before each of eight distances along the ray. So flames, trees and rock can stand inside the smoke. Four rays side by side start at four parts of a step, and the reading takes the mean of just these four: the smoke has no grain.
- J5 takes up to 28 more steps for each ray of the smoke. It is drawn at the finest level only.
- A small picture says for each fire cell how high the highest flame within two cells is. A step that finds no flame reads it, and leaps only as far as these flames allow. Without it a ray leaps over a high flame beside empty ground, and dark dots show in the front.
- The lean of the flames (J2, J4) is stored beside the free distances, which the walk reads anyway.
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

Third measurement at commit f8a02567, after the walk was changed to cost less, minute 8, 1280 x 720, detail 0. Median time of a frame (ms), and the walk along the rays where it was noted. *Measure* itself changed between the two, so only the times on the card can be compared: near, the walk went from 21.5 to 6.9 ms.

| View | Today | G4 and H1 | G9, H6, H7 and J7 | All seven | All seven, detail 2 |
|---|---|---|---|---|---|
| Near | 15.3 | 15.1 | 13.6 | 19.3, walk 6.9 | 14.2 |
| Above the front | not noted | not noted | not noted | 22.4, walk 10.9 | 19.8 |
| Wide | not noted | not noted | not noted | 15.3 | 15.5 |

Fourth measurement at commit 400d5b3c, on a quiet computer, all looks together, minute 24, 1280 x 720, detail 0 (ms). It is the last one before the smoke got a picture of its own:

| View | Plain map | Whole frame | On the card | Scene | Walk | Joining |
|---|---|---|---|---|---|---|
| Near | 7 to 7.5 | 21.4 | 18.2 | 6.2 | 9.3 | 2.7 |
| Above the front | 9 to 11 | 41.6 | 37.7 | 11.4 | 21.8 | 4.5 |

The limit above the front is 12 ms for the walk and 2 ms for the joining at detail 0, and 6 ms for the walk at detail 2.

Fifth measurement, old and new in turns on a nearly quiet computer: commit 8bf18d95 against cdde76c4, where the smoke has a picture of its own. All looks, minute 24, 1280 x 720, two readings each (ms):

| View | Whole frame, old | new | Walk, old | new | Joining, old | new |
|---|---|---|---|---|---|---|
| Near, detail 0 | 25.3 / 21.7 | 15.5 / 15.8 | 7.7 / 8.1 | 4.8 / 4.8 | 2.5 / 2.4 | 2.1 / 2.1 |
| Above the front, detail 0 | 23.6 / 23.1 | 22.5 / 16.3 | 8.5 / 8.5 | 5.5 / 4.7 | 2.2 / 2.2 | 2.3 / 2.0 |
| Above the front, detail 2 | 18.6 / 20.9 | 13.3 / 15.0 | 3.2 / 3.2 | 1.8 / 2.2 | 2.4 / 2.4 | 2.2 / 2.3 |

Sixth measurement, commit de8b6b46 against 8d98ae2f (H8 no longer brightens the smoke, G10 is weaker from above, far flames stand as an even band). Minute 24, 1280 x 720, in turns, each figure the mean of three readings, near with *Everything* of six. Readings differ by up to a half from turn to turn:

| View | *Everything*, old (ms) | new | *Balanced*, old | new |
|---|---|---|---|---|
| Near | 16.1 | 16.3 | 16.6 | 14.4 |
| Above the front | 19.6 | 16.2 | 15.5 | 13.4 |
| The whole map of 3 km | 15.1 | 13.1 | 13.7 | 12.2 |

Pixels of the same pictures that the flames change clearly (colour distance over 10; K1 is on and not counted):

| View | *Everything*, old | new | The same without H8, old | new | *Balanced*, old | new |
|---|---|---|---|---|---|---|
| Near | 299,353 | 333,161 | 303,254 | 337,338 | 260,299 | 307,461 |
| Above the front | 18,934 | 41,016 | 11,571 | 37,016 | 7,893 | 24,031 |
| From 2.1 km | 2,375 | 2,825 | 2,324 | 2,783 | 1,668 | 2,117 |
| The whole map of 3 km | 5,909 | 7,373 | 5,881 | 7,299 | 5,090 | 6,353 |
| One-hour run, 106 m up | 8,436 | 8,618 | 8,455 | 8,542 | 3,938 | 4,941 |
| One-hour run, from 2.1 km | 286 | 541 | - | - | 319 | 525 |
| One-hour run, the whole map of 6 km | 37 | 139 | 38 | 142 | 29 | 111 |

## When hardly any flame is seen

A real run of one hour (Katoomba 6 km, cells of 30 m, weather of 33 degrees and wind of 35 km/h), looked at from 106 m over the ground:

- The flames are low: 56 cells burn, half of them with flames under 1.6 m and a front about 1.2 m deep that moves 2 cm a second.
- Trees hide them. Without trees the flames cover 8,893 pixels of 400,000 and hang together. With today's trees it is 3,923, with the trees of the looks 2,232 (measured at commit c31f18c3). This is right: such a fire burns under a closed roof of leaves.
- The smoke takes about half of the contrast of the flames that are left.
- No column rises in this run. The simulated smoke lies in the lowest 230 m, with 9 % of the light lost in 100 m near the ground (the middle value; 72 % at the thickest place).

So flames alone cannot show this front from above. K1 draws it as a line.

## What is simulated and what is decoration

**G4, flames with volume**

| From the simulation | Decoration |
|---|---|
| Where flames stand: only in cells that the fire has reached, as long as today's flames | The shape and the movement of the tongues |
| Flame height, spread rate, time of arrival, intensity (it makes the flame a little hotter) | Colour from an assumed temperature: 900 K at the tips to 1500 K at the foot |
| **H1, crown fire:** where there are trees and the simulated flame is as high as they are, or half as high in the crown phase of the model. The height is the simulated one and is not raised | How closed the wall is there, how deep, and how uneven its tips |
| Lean: today's rule, from the wind | How deep the high part of the front is: about as deep as it is tall. Behind it flames are low and in patches |
| | Far away, flames are drawn larger than they are, by today's rule, so that the front stays visible. The more a flame is enlarged, the more even its band is: deeper, and the gaps between tongues are filled. No tongue gets higher by it. It still stands only in cells that burn |
| | Over the last half cell towards a side that the fire does not cross now, tongues are lower and torn. The simulation knows no place smaller than a cell: without this the flames would end in a straight wall on its border |
| **J1, head, flanks and rear:** which parts burn low and which high, and how fast each part moves: height, spread rate and time of arrival of each cell | With J1, low flames are enlarged less from far away than high ones, and the high part of a slow front is less deep. The parts then differ as much as the simulation says |
| **J4, two fronts meet:** each flame leans with the simulated wind near the ground at its own place. In the standard and high detail the fire itself draws in air, so flames on two sides of a gap can lean towards each other. The fast detail has the same wind nearly everywhere: there it shows little | Nothing is added where they join: higher flames there come from the simulation or not at all |
| **J2, fire in a gully:** where the model holds the flame to the slope (its layer `attach`), the flame leans up the slope. The shape of the ground alone does nothing | How far it leans when it is held fully: 1.1 m along the slope for each metre of height (`HELD` in `volume/flameLean.ts`) |
| | Round the eye 3 to 16 m stay almost clear of flame, more for higher flames: a person in the fire then sees folds and gaps. In a real fire the view would be one bright surface |

**H5, G3 and G2, the other ways to draw the flames** (`volume/flameStyles.ts`)

Each is one choice in *Style of the flames*. All four styles go through the same function (`flame()` in `volume/marchGlsl.ts`). It reads the simulation, and a style only fills the room that it gives: where flames stand, their height, their lean, how long the front burns and the rule for flames seen from far away are the same as in the table of G4.

| Style | Its decoration |
|---|---|
| H5, real flames, light version | The tongues of G4 with one size of folds in place of two. Half the steps, in a picture with three quarters of the side: a little coarser |
| G3, layered flames | Three to four thin sheets of flame in the depth of the front, each with tongues of its own. A sheet stands where the fire came at about the same moment, so the sheets go on with the front. They bend a little, and some fire is left between them |
| G2, painted flames | Brush strokes that rise, each with one of four warm colours and the marks of the bristles. Warmer colours stand lower. The colours are not a temperature |

H1, J1, J2, J4 and H4 are parts of G4 only: with another style their switches are closed, and crowns, gullies and meeting fronts get no drawing of their own. The simulated height and the mean wind still show.

**K1, the fire edge through smoke** (`edge/`)

**K1 is a drawn aid, not a flame.** The look has no brightness, height or heat of a real fire. It is there because a trainee must always see where the fire is.

| From the simulation | Drawn |
|---|---|
| Where the line is: where the time of arrival is the shown time. The times are those of today's ground, which draws its own line from them | Colour, width (2.7 points) and glow. They are the same at every distance, so a small fire is found from far away |
| Bright: the reached cell burns, or its front is still on the way to the next cell at its simulated rate of spread | Dark: neither of the two |
| Towards a cell that cannot burn the line stops at the border | Half a cell is the best that the grid allows there |
| A narrow bay or a place inside the line: cells that have not burnt | Round corners between the cells. They move the line by at most 0.28 of a cell |
| | Behind smoke, flames and trees, and in every exposure, 62 % of its strength is left. Only ground hides it, with a soft step over 7 m |
| | A dashed ring round a fire that is smaller than 120 points in the picture: from far away the markers cover the whole line. The ring says where the fire is, not how large |

While a coloured layer with a key is shown, glow and ring are off: only the pixels of the line itself differ (rule 3).

**Cost.** Windows program on the owner's computer (Intel Arc 140T), 1280 x 800, fire of one hour in Katoomba, detail 0, measured beside G16 alone: 0.5 ms on the graphics card near the front, 0.3 ms in the wide view (its own picture and the joining). The limit is 0.5 ms. With all looks on, the frames differ by more than that from one measurement to the next.

`node bridge/looks/edge/check.mjs PAGE.html OUT_FOLDER` checks both in real pictures: the line behind an air full of smoke, and a coloured layer with and without it.

**G9, smoke with volume**

| From the simulation | Decoration |
|---|---|
| Where smoke is and how much, from the air of the standard and high detail | Billows inside a cell of the air (100 m or more). They only take smoke away, never add any |
| Its height over the ground, and the shade on the ground from the real sun | The drift of the billows with the mean wind |
| **H6, smoke that shows the fuel:** black over the hottest flames, grey from grass, white from damp fuel. The simulated intensity, fuel type and fuel moisture of the places that burn now say which; the way back along the simulated wind says whose smoke it is | The simulation moves one kind of smoke only: its colour is worked out here. How black, grey and white it is, and that it pales as it cools |
| **H4, flames behind dark smoke:** dark smoke holds back blue and green more than red, so fire behind it is deep red. Only where the model has smoke | Near the flames the smoke of a cell is gathered into billows with gaps, three times as thick. They stand on the flames and lean with them. Their movement, and the red light in them |
| **H7, smoke in the valley, and J7, smoke under a lid:** smoke lies in flat sheets where the simulated air around it stands still: slower than 2 to 5 m/s, rising or sinking slower than 0.3 to 1.2 m/s, and not warm from the fire. H7 is the part near the ground, J7 the part from about 200 m up. A column of warm rising air stays a column. Where the smoke is and how high comes from the model alone | The sheets themselves, their even upper side and how slowly they move. **The limits of speed and warmth were chosen by eye and have no source.** On the recorded calm evening H7 shows clearly and J7 adds little: the smoke stays below about 300 m there. A lid high above the ground was not seen yet |
| **J5, the long plume:** the smoke at the edge of the model, its height and its amount, and the direction of the mean wind | Beyond the edge of the model that smoke is drawn on along the wind, for up to 9 km in wind of 12 m/s or more, nothing below 6 m/s, and thinner on the way. **The simulation knows nothing there** |
| | Smoke nearer than 700 m to the eye is drawn thinner, down to a small part of it at the eye. Drawn as it is, a person inside it would not see the fire |

**H10 and G8, the other ways to draw the smoke** (`volume/smokeStyles.ts`)

Each is one choice in *Style of the smoke*. Where smoke is, how much, its height, the sunlight in it and the shade on the ground are those of G9. A style only says where the billows take smoke away.

| Style | Its decoration |
|---|---|
| H10, real smoke, light version | The billows of G9 without the smallest ones. For the shade between billows only the large ones are read again. About six tenths of the steps, in a smaller picture |
| G8, soft smoke column | Soft round puffs of about 260 m and 115 m with a slightly rough edge. Each has a bright side to the sun and a dark side away from it. They move with the mean wind and do not roll |

H6, H7, J5 and J7 are parts of G9 only, and H4 needs G4 and G9. Without H6 the smoke is dark where the simulated air is hot and pale where it has cooled, and does not show the fuel. H8 is a switch under G9 too.

The quality *Light* draws H5 and H10; *Balanced* and *Everything* draw G4 and G9. G3, G2 and G8 are chosen by hand. A new style is prepared when it is first chosen: until then the style before stays in the picture. The time of a picture with each of them is not measured yet.

How thick the smoke looks comes from the model's own smoke, with a physical estimate written in `volume/smokeField.ts` (`LOSS_PER_UNIT`). The fast detail has no smoke in its air. There the same estimated column as today is drawn, and `LookStats().Volume` says `estimated`.

H1, J1, J2 and J4 need G4, H6, H7, J5 and J7 need G9, and H4 needs both: alone they draw nothing. They are parts of the same walk, so each alone costs nothing in a measurement. *Measure on this computer* therefore measures a part together with the looks that it needs, and takes their time away (`LookMeasurement.Plan`). H8 needs G9 or G10; in *Settings* it is a part of G9.

Not drawn on purpose: trees ahead of the front that catch fire like torches, as in the sketch of H1. The simulation does not say that they burn.

**G12, glowing embers**

| From the simulation | Decoration |
|---|---|
| One drawn ember for each simulated ember in the air: its place and its temperature | Its size on the screen: 1 to 2.5 points wide from far away, so that it stays visible |
| The way it moves: the simulated wind where it is, less today's fall through the air | Each one flies 2 to 4 seconds through its simulated place, then starts again, as in today's picture. The snapshot does not say which ember is which |
| Colour: its temperature, yellow white while it flames, orange to dark red while it glows | A little cooling during the drawn flight, and its shape: a flake near the eye, a point from afar. Most are fine, one in twenty is a large flake, because the snapshot does not say of which kind each ember is |
| | How it flies: some straight, some in wide turns, up to about 15 degrees beside the wind; quick ones have a long tail, some tumble and have nearly none |
| Thick simulated smoke hides it, and dark smoke makes it redder, when G9, H10 or G8 is on | The speed: 12 times the simulated one far away, down to 1.5 times near the eye. Today's is 16 times everywhere |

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

**G13, ember storm**

| From the simulation | Decoration |
|---|---|
| Where: the flames of the front, more of them where the fire is hot and new | Each fine ember itself. The simulation does not know them |
| How many: rises with the number of simulated embers in the air within about 150 m. No simulated ember, no storm | At most 5000, most of them near the eye, none farther than 750 m |
| The way: the simulated wind, and a rise that grows with the simulated flame height | How fast hot gas rises (1.7 times the root of the flame height, in m/s), the turns, the shapes: leaves, twigs, strips of bark |

**J8, embers along the ground**

| From the simulation | Decoration |
|---|---|
| Where: the layer of ember landings | Each rolling ember, its hops, and the streams beside each other |
| Only in strong wind: the simulated wind at 10 m, from 25 km/h (few) to 50 km/h (all) | They run at 0.6 of that wind. At most 3000, most of them within 60 m of the eye, none farther than 550 m. They do not gather behind logs: the simulation has no logs |

**J10, embers over the edge**

| From the simulation | Decoration |
|---|---|
| Where: the ground drops at least 14 m over 18 m, downwind of a flame and at most 70 m from it | Each fine ember. At most 1200, none farther than 2200 m |
| The wind that carries them out. They go up again only where the simulated air rises at the wall | About a third of them go up, 2.5 times as fast as the simulated air rises; the others sink a little faster than the air carries them |

**H13, falling ash** (`embers/ashLook.ts`)

| From the simulation | Decoration |
|---|---|
| Where ash lies and how much: the field `ash` (g/m²), from the fuel that burnt, the plume and the simulated wind (`Fs.Solver/Derived/README.md`) | How pale that makes the ground: one gram hides 0.0158 m², from the sizes and the density of the flakes. Small patches inside a cell. On burnt ground it shows 0.35 times as much, so that black ground stays black |
| When flakes fall at the eye: only where the ash at that place grew between the last two pictures, and more of them where it grew faster | Each flake. At most 9000 in a box of 40 m around the eye, 1 to 4 cm wide: far larger than the calculated ones (0.1 to 2 mm), which no one would see. They sink at 1 m/s with the simulated wind. None with the eye more than 250 m above the ground, and none with *Calm picture* |
| No ash where the calculation has none | None on rock walls (from 40 to 60 degrees), on water and on the cut side of the map |

The amount is an estimate: the share of the fuel that becomes ash comes from one study, the sizes of the flakes are chosen. It is not made stronger for the eye. On pale sand it hardly shows, on dark ground and on plants it does. In the recorded run of Katoomba (3 km, 30 minutes) only 45 unburnt cells have more than 10 g/m². Flakes are grey, have no glow and start no fire. The line of the fire (K1) and all that glows show through the ash.

**Cost of the embers.** All are drawings of small rectangles without a picture of their own, and work on the processor only when a snapshot arrives (the fine ones also when the eye has moved 25 m). G12, H11 and J9 each took 0.7 to 2.5 ms over today's map on the owner's computer, the copy of the picture included (659 x 754 points at 1.25), so they are *Small extras*. G13, J8 and J10 have a switch each; their limit is 2 ms together, not measured yet on a graphics card. Coarser detail draws fewer of them. The time of all embers is not in `SceneMs`, `MarchMs` or `ComposeMs` (they are drawn after the camera): only the time of the whole frame, `MeasureLooks()`, has it.

**Real or decoration, for a trainee.** Every ember that G12 and H11 draw is a simulated one and can start a fire, or has done so: it has a glow around it. The fine embers of G13, J8 and J10 are half as large near the eye on average (the largest of them overlap with the smallest simulated ones), have no glow around them at any distance, and fade before they land (J8: they roll and fade). None of them starts a fire.

**G16, burnt ground**

| From the simulation | Decoration |
|---|---|
| Where the ground is burnt, and since when: only where the fire has arrived | The pattern of char, pale ash, cracks and embers; fallen logs and branches, painted on the ground |
| Which cells still burn (`burnState`): they glow most | Glow after that: it dies down over about 25 minutes (the rule of today's ground). Close by, only cracks between lumps of charcoal, small points and the ends of logs glow, in the colours of a hot body; by day they are hardly to be seen beside sunlit ground |
| How much pale ash: the fuel that is gone, from intensity and spread rate (Byram) | The size and place of the patches. On steep faces and bare rock there is only soot: no ash, no logs, little glow |
| Thin smoke only over burnt cells that lost fuel, leaning with the simulated wind | Which places have a thread of smoke, its height and its curls; it dies down over about 90 minutes |

Four states can be told apart: *not burnt* (the photo), *burning* (bright beds behind the front), *glowing* (black with red spots), *burnt* (black and grey).

**J12, what the fire left**

| From the simulation | Decoration |
|---|---|
| Black, without crowns, where the simulated flame was as tall as the trees | Which single crown is brown, green or gone, inside a cell |
| Brown crowns where the heat reached them: scorch height from the simulated intensity | The lower edge of a crown at half the height of the tree |
| Green crowns where the heat stayed below them, and everywhere the fire never came | The tones of brown |
| Height and cover of the trees, from the fuel map | |

Scorch height is 0.148 x intensity^(2/3) (m, kW/m). The 2/3 power and the measured range (2 to 17 m for 16 to 300 kcal/s-m) are in the summary of Van Wagner, *Height of crown scorch in forest fires*, 1973; the factor fits both ends of that range (a test checks it). It is for still air of about 25 degrees: the snapshot does not keep the weather at the moment of arrival. The spread model's phase is not used for this. It says "crown fire" for almost all burnt forest, also at 140 kW/m.

With J12 on, today's trees get the same state (bare, brown, half brown) in place of the phase, so near and far agree. The lane "land" should read it from `ground/burnField.ts` too.

With a coloured layer or the plain ground on, the burnt ground is today's and no thread of smoke is drawn: the colours of the layers must read as in their keys (rule 3). The trees keep the crown state of J12.

**G5, light from the fire**

| From the simulation | Decoration |
|---|---|
| Where the light comes from: only cells with flames now, put together into at most 80 straight pieces of the front | The colour, and how bright a flame is for the eye by night and by day (today's gain) |
| How much: the area of the flames, simulated flame height times length of front. Behind the front a small rest | A slow, weak breath of the light, less than one change in a second. It stands still when the computer asks for less motion |
| Shape of the land: slopes that face the fire are bright, the others dark, and a ridge keeps the light away | Rough ground takes a little light that only grazes it; leaves let some through from behind. Weak light far from the flames is raised, as an eye used to the dark sees it |
| How it grows less: the light of a straight piece of front, added up exactly (near a long front with 1 over the distance, far from a short one with 1 over its square) | **Chosen by eye:** the strength of all of it (2.1), how much weak light is raised (power 0.85), and 22 % that comes back from the lit smoke above, also behind a ridge. They are set so that a rock wall beside the front is at least as warm as with today's glow |
| | Trees throw no shadow on the ground. The light changes to that of a new snapshot in about a second |

It takes the place of today's glow around the fire, which has no direction. Everything that reads today's `uGlow` follows it, but not the crowns that thin out near flames: they keep today's picture (`uFlNear`), or whole forests would lose their leaves in the light. In `uGlow` red has the same meaning, and green, blue and alpha say where the light comes from (east, north, up). The smoke near the flames is lit by G9 itself. With G5 on, the small fires of J9 are lamps here and have no light of their own.

**How it is drawn.** `src/render` has one shader for the ground, with the coloured layers in it. `ground/groundGlsl.ts` puts the burnt ground into the text of that shader, before the layers, and the mesh gets this material while a look is on. A test and the first use check that the places in the text are still there. When one is missing, the map keeps today's ground and the browser's console says why. A look that also changes the ground (G17) must put its text into the same material: only one can be on the mesh.

**H17, the morning after** (adds to G16; the black trunks are part of G15)

| From the simulation | Decoration |
|---|---|
| Where, and how long ago: from 2 hours after the fire on, complete after 4 to 5 hours | Which logs have burnt away and lie there as white shapes of ash |
| How much fuel is gone: only there can a last thread of smoke stand | How many threads are left after hours, and where |
| The wind: veils of haze only while it is weak (from 4.5 m/s on there are none) | The veils themselves. The simulated smoke is drawn by G9, not here |

The low sun of the picture is the one of G19 at that hour. Green islands are cells that the fire did not reach.

**J13, rain on the burnt ground**

| From the simulation | Decoration |
|---|---|
| Whether it rains now and how hard (`stats.weather.precipitation`): without it there is no steam | How long the ground can still steam (it cools in about 40 minutes), the shape and number of the plumes and banks of steam |
| How wet the ground is: the mean moisture of the dead fuel that has not burnt, which only rain lifts over 32 %. It dries as the model says | That burnt ground is as wet as this fuel: the model leaves burnt cells at their old value. How much darker wet ground is (pale ash most) and how much it mirrors; the patches with more and less water |

**What the simulation does not have, and J13 therefore does not show:** the rain wets the fuel, so the fire spreads more slowly and can stop (10 mm in an hour did stop it in the run for the pictures), but a cell that burns goes on until its time is over. Embers and flames are drawn as without rain. There is no water that runs down the slope, and no falling rain is drawn.

**Cost of H17 and J13.** No picture of their own; they use the ribbons and the ground shader of G16.

With a coloured layer or the plain ground on, today's glow comes back: no light of G5 falls on the colours of a layer (rule 3).

**Cost of G5.** The light is worked out once for a snapshot, into a picture of 320 x 320, in 8 parts over 8 frames; after that the ground and the trees read one value. It keeps the switch of its own that the list gives it.

**Cost of G16 and J12.** Both are cheap, for *Small extras*: no picture of their own, a few reads of noise in the pixels that show burnt ground, and thin ribbons. Measured on the owner's computer (4-hour run, 1024 x 576, time of a frame over today's, noise of 1 to 2 ms in it): G16 0.5 to 2 ms, J12 0.4 to 1.7 ms at detail 0. The limit for all looks of the ground together (G16, J12, G5, H17, J13) is 4 ms.

**G19, real sky, sun and haze** (`sky/`)

| From the simulation | Decoration |
|---|---|
| Where the sun stands: date, time and place of the run. Its colour and the colours of the sky, from the way of the light through the air (`sky/airLight.ts`) | How far the eye opens for a dark sky (`sky/daylight.ts`). By day the ground is about as bright as today. The glare around the sun is softer than real, so that it does not hide the map |
| How much of the sky the clouds cover, and how much sunlight they take (today's rule) | The shapes of the clouds and their drift. There is one layer; the weather does not say which kind |
| How milky the air is: from the humidity. The numbers behind this rule are an assumption, not a measurement | Stars. They do not stand where the real ones stand, and there is no moon |
| | Under the horizon, where the land of the model ends: an even ground colour in haze, without any detail |

**H9, day turned to night** and **J6, copper light** (`sky/smokeShade.ts`). They are one calculation: H9 takes the light away, J6 gives what is left its colour. Each works alone

| From the simulation | Decoration |
|---|---|
| How much smoke stands between each place on the ground and the sun, and over its surroundings. The same smoke as G9 | The colour: smoke holds back blue more than red (0.72, 1 and 1.42 for red, green and blue) |
| How much smoke stands between the eye and the sun: a small red sun, or none | Only 42 % of the loss counts as dark on the ground, because smoke throws most light forward |
| | The eye opens under dark smoke, at most to one and a half times the light |

With G9, H10 or G8 on, H9 takes the place of the shade that they put on the ground (`uSmokeShade`). With J6 on, sunlight inside the smoke turns red on its way down (`uSmokeRed`).

**J16, cliff country at sunset** is the low sun of G19: orange rock walls and blue ridges come from its light and haze. Its own switch draws the sky of G19 only while the sun stands between 6 degrees under and 14 degrees over the horizon, for a computer that does without G19 in the day. It is not in Settings yet: the orange walls can be seen, but the land of a run of 3 km is too short for ridges to turn blue.

**G10, inside the smoke** (`skyInside` in `sky/skyGlsl.ts`)

| From the simulation | Decoration |
|---|---|
| Only when the eye stands in simulated smoke: how thick it is along the first 700 m of each view, and how pale or dark | The banks that drift past. They move with the wind of G9 |
| The daylight that gets through the smoke to the eye, with its colour | At least 40 % of what lies behind stays visible, also where the simulated smoke would hide all: a person must be able to find the fire |
| The place of the nearest flames | How far their glow reaches in the smoke (90 m) |
| | How strong it is from above: complete up to 10 m over the ground, a quarter of that from 50 m on (`LEFT_ABOVE` in `sky/skyLook.ts`). The look is for a person on the ground; from above its pale banks hid the flames. The simulated smoke itself (G9) stays as it is |

**H8, sunbeams through smoke** (`sky/sunTop.ts`, `beamAt` in `fieldsGlsl.ts`; needs G9 or G10)

| From the simulation | Decoration |
|---|---|
| The shadow of ridges and cliffs in the smoke, from the ground and the place of the sun | The gaps between beams where the smoke lets part of the sunlight through. The air of the model has cells of 100 m and knows no gaps |
| How much sunlight comes through the smoke to each place: no gaps where all or none comes | The beams are never brighter than the smoke without the look: only the smoke between them is darker, down to 35 % of its sunlight. Brighter smoke hid the flames behind it |

Trees throw no beams: single trees are not in the simulation.

**J3, the range at night** (`sky/fireLight.ts`)

| From the simulation | Decoration |
|---|---|
| Where the fire burns and its power: they give the strength of the red light | How far the light reaches in the smoke (420 m to the side, 260 m up), and that a fire of 3000 MW lights as strongly as any |
| Cloud over the fire only when the weather has cloud (with G19) | The height of that cloud: 1.9 km over the fire. The weather does not give it |

**H19, storm made by the fire**: not built, because the simulation never gets there (measured on 26 December 2026). The simulation has its own test: the top of the plume (`plumeTopASL`) stands 500 m or more over the height where its air gives cloud (`plumeLclASL`); its warning card uses the same limit. In eight runs the plume never reached that height at all: Katoomba 3 km for 30 minutes in the weather `hot-nw-sw-change` and `catastrophic-black-summer`, and Katoomba and the Warrumbungles 6 km for 4 hours in these two and in `mild-spring-hr`, all in the fast tier. The strongest fire had 202 GW. The card "Fire thunderstorm possible" does appear in the recorded 30-minute runs, but it speaks of unstable air, not of a cloud that is there: it must not switch the look on. Before anybody builds H19, a run must pass the test, and the two heights must be added to the snapshot, which does not carry them.

**J17, the wind change** (`sky/windTurn.ts`, `sky/windChangeLook.ts`)

| From the simulation | Decoration |
|---|---|
| When: the wind of the run now, against its wind one hour before. Dust starts at a turn of 15 degrees and is complete at 45. Without a turn there is none, however strong the wind | That there is dust: the simulation has none. Its thickness (a layer of about 14 m), and its colour |
| Where: only at places whose own simulated wind has turned by more than 20 degrees | How far it drifts from the loose ground: 360 m |
| How much: the gusts, the moisture of the dead fuel, rain (none), and the ground: ash where the fire passed more than ten minutes ago, else grass and bare ground, little under trees | How loose each kind of ground is |
| Which way it runs, and how fast: the mean wind of the run | The streaks |

- **No line of dust and cloud.** The first idea of J17 was a line that crosses the map. The simulation has no such line: in `hot-nw-sw-change` the weather turns from 310 to 230 degrees within an hour (half of it two hours after the start), and it turns everywhere at once. Measured on 27 December 2026 on `katoomba6-fast-4h` (every five minutes) and `katoomba3-standard-4h` (air in three dimensions; six times). At two hours the middle of all places has turned by 53 % at 10 m, 663 m and 2,794 m alike in the first run, and by 50 %, 49 % and 50 % in the second. The spread between places is the shape of the land: it is there before the change as well, and it is widest near the ground.
- **Not low first, then high.** For the same reason the smoke does not turn near the ground first.
- **The smoke swings round, and the long side of the fire becomes its front:** both are simulated and drawn by G9 and G4. In `katoomba6-fast-4h` 59 % of the power of the new fire ran to the east at 1 h 45 min, and 67 % to the north at 2 h 10 min.
- **At most 32 % is hidden** of what lies behind the dust, 13 % at night: burnt ground must stay dark, because it can be a refuge. Coloured layers, zones and coded trees: no dust (rule 3).
- **Beside H18** the two do not draw the same dust. J17 is a thin haze on the ground of the whole map, in streaks of 130 m and more, and runs with the mean wind of the run. The dust of H18 is single puffs within 55 m of the eye, on ground that has not burnt, and runs with the wind at the eye. So in a gully the puffs can go another way than the haze: both are simulated winds. Waves in the grass lie under the haze.
- The wind before comes from what was shown, or, after a jump in time, from the weather of the scenario. A change that a trainer adds is known only when the run was shown before it.

While a coloured layer, the difference of two runs, the curtain of a section, the zones or coded trees are shown, G10 is off, and G19, H9 and J6 leave ground and trees as today draws them (rule 3). Only the sky and the smoke change.

G19 is the one look that lights today's materials. It writes its light into the shared uniforms of the view just before the scene is drawn and puts today's values back right after (`SkyLook.light` and `SkyLook.march`). The setting *Night lighting* keeps its effect.

**G15, trees that burn (with the black trunks of H17)**

| From the simulation and its maps | Decoration |
|---|---|
| Kind, height and cover of the plants, years since the last fire: today's placement, from the map of fuels | The place of each single plant, its shape, its colours |
| When a plant starts to burn: the arrival of the fire in the cell under it. A plant in a cell that has not burnt stays green, also beside the front | Inside a cell the arrival is spread along the simulated direction and rate of spread |
| How many crowns are gone, brown or green: `crowns` of `ground/burnField.ts`, from flame height, intensity and tree height, the same as J12 on the ground. Trees that stay green are brown up to the scorch height | Which single tree is which. How long a crown burns (75 s), how long the wood glows (7 minutes), which leaves go first |
| | The border between brown and black forest is ragged: each tree takes the state of its cell or of a burnt one beside it, as often as the ground mixes them |
| | Brown crowns are red brown, straw or grey brown, and some have lost up to 45 % of their leaves |
| How high the bark turns black: the simulated flame height | At least 0.6 m. Shrubs and grass that the fire reaches burn whole, as today |

A fire with flames as tall as the trees leaves a bare black tree with its branches, not a dead place. Trees in the way of the eye are left out one by one; no tree is drawn as a pattern of dots. Only the style *natural* is replaced: the other styles of today's trees show values, and stay as they are.

**H3, flames that fit the plants**

| From the simulation | Decoration |
|---|---|
| Flames stand only at plants that the fire has reached, from the moment it arrives | How long each kind burns: grass 50 s, shrubs 100 s, bark 90 s, crown 48 s for each flame |
| Flames in a crown only where that crown is taken by the rule above | Shape, colour and movement |
| Grass and shrubs: never higher than the simulated flames. Bark: as high as the bark turns black | In a crown that burns the flames reach a little over the top of the tree (1.05 of its height), also where the simulated height is lower |

G15 and H3 draw plants and nothing on the ground: burnt ground, soot and light on the ground belong to the looks of the ground.

No tree is missing at the edge of the picture while the camera turns: a test turns a camera all the way round and compares the list with 45 points around each of 1,500 plants.

**How it is drawn.** All plants are in five small pictures (`land/plantStore.ts`); a new snapshot changes only the one of the fire. The nearest 170 have a close mesh, the next 1,600 a simple one, the others are pictures of the close mesh that the graphics card makes when the look is first used (`land/plantPictures.ts`). At most 2,600 flames, the nearest first. Only plants that can be in the picture go to the graphics card (`inPicture`), again each time the camera turns.

All of it is made in pieces of about 6 ms for each frame, and today's trees stand until it is ready.

**Cost.** Measured on the owner's computer (Intel Arc 140T, 1024 x 576, minute 24, near, detail 0) at commit edd07cbd: the scene takes 14.1 ms on the graphics card with G15, 9.0 with H3 alone. The whole frame takes 19.6 ms with G15 and 11.8 with today's trees. Inside the forest and in the wide view the difference is 0 to 6 ms, with much noise. The limit for all looks of the land together is 5 ms more than today's trees and ground, at 0.78 million pixels.

**H15, leaves that dry before the fire** (`land/dryLook.ts`)

| From the simulation | Decoration |
|---|---|
| Where leaves turn brown, and how far: the field `leafBrown`, the share of the leaf water that the heat of the front has boiled off (`Fs.Solver/Derived/README.md`). It is up to 30 s old | That a leaf without water is brown, and the tone of the brown |
| Only ahead of the front, within 8 cells of it | Near the eye some twigs turn before others. Farther than 600 m the whole crown has the mean colour |

It changes the colour of what is green in the finished picture, leaves and grass alike. So it works with today's plants, G15, K2, J11 and J15 and changes none of them. Rock, bark and black ground keep their colour.

- **No steam.** The idea had steam over the drying leaves. Thin white threads ahead of the front look like the smoke of a spot fire, and a trainee would report them. The brown itself is the sign.
- **After the front.** The field keeps its last value. A crown that J12 leaves green can be brown with H15 on, because it dried before the front came. J12 reckons from the scorch height, H15 from the heat on the leaf: two calculations that do not know each other.
- Leaves and trunks between the flames and a leaf hold nothing back in the calculation: in dense forest it dries too much.

**For H13 and H15 together.** The simulation computes the two fields only for a run that *starts* with the look on (`Fs.App/LookNeeds.cs`): a run that is under way, a recording without the fields and a simulation that another computer does show nothing. *Settings* says so. They change nothing in the fire. With a coloured layer on they are left out (rule 3).

**G17, real ground and rock**

| From the simulation and its maps | Decoration |
|---|---|
| Forest floor, grass or damp ground: the kind of vegetation in the map of fuels. How yellow the grass is: its curing | Leaves, twigs, tufts, sand and moss, and how much of each a kind of vegetation has |
| Rock where the ground is steep or the rock mask says so. Its beds lie level because the height is that of the terrain | The thickness, hardness and colour of the beds, cracks, stains and lichen. They are not a map of the real cliff |
| Flat ground far away (a pixel covers more than 2.2 m) is the photo alone, as today. Nearer, the photo still says where the ground is pale or dark | Steep rock has the computed beds at every distance, in place of the photo that is stretched there |

Everything is computed: there is no photo of a real cliff in it, because none with a free licence is in the repository. The shape of the ground is not changed, only its colour and the way it takes light.

**H16, fire at the cliff**

| From the simulation | Decoration |
|---|---|
| Soot and light only on steep rock above a burnt cell at most two cells away (`land/realGround.ts`). The edge is soft and fades out over up to two more cells | How high the soot goes: 2.2 times the simulated flame height. Its streaks |
| When the light comes: the arrival of the fire. How strong and how high: the flame height | It fades within three minutes after the arrival. Its slow movement |
| | The sparks against the wall. They are not the simulated embers |

While G5 is drawn, it lights the rock from the same flames. H16 then adds only its soot and sparks, not its light.

With a coloured layer or the plain ground on, both leave the ground as today (rule 3).

**How it is drawn.** `land/realGroundGlsl.ts` adds its text to the text of `ground/groundGlsl.ts`: one material, one object (`GroundLook`), one switch for each look. Where burnt ground or rock covers today's ground completely, the noise of today's ground is left out.

**Order of drawing.** While any look is on, the depth of the ground is drawn first (`land/groundFirst.ts`, no colour), then the plants, then the ground. Colours are worked out only for what is seen. The picture is the same.

**Cost.** Measured on the owner's computer (Intel Arc 140T, 1280 x 720, minute 24, detail 0) at commit 39134814, before the order of drawing and the shorter lists were changed. Whole frame (ms):

| View | Today | G15 | G17 | G17, H16 | G16, J12 | G16, J12, G17, H16 | All with H3 |
|---|---|---|---|---|---|---|---|
| Below the cliff | 12.0 | 20.2 | 19.0 | 20.2 | 17.5 | 20.6 | 27.4 |
| Near | 10.8 | 18.0 | 15.4 | 15.6 | 16.2 | 17.2 | 21.2 |
| Inside | 11.6 | 17.3 | 15.3 | 16.8 | 17.0 | 18.4 | 20.3 |
| Wide | 10.9 | 12.9 | 14.6 | 15.0 | 13.8 | 16.0 | 16.8 |

After that change, measured by itself on the same computer (cliff view, minute 24, the six looks): the whole frame takes 24.2 ms, before 27 to 38 ms; the graphics card 18 to 21 ms, before 18 to 29. On the graphics card alone: trees 15.2 ms (before 16 to 19), burnt ground 12.8 (before 16), rock 14.6 (before 16 to 19).

**J11, four kinds of country**

| From the simulation and its maps | Decoration |
|---|---|
| Which country a place is (`land/country.ts`), from the fuel type: dry woodland, wet forest, heath, grass. Plantations, towns, rock and water keep what they have | Which plant stands for which country: tree ferns and ferns in wet forest, open shrubs in dry woodland, stiff twigs in heath, tussocks of grass |
| Where the shrubs and trees of today's placement stand, how high and how wide they are | Which single shrub has which of the two models of its country |
| The low plants near the eye (`land/undergrowth.ts`): how much of the ground they cover (near-surface hazard), how high they are (near-surface and shrub height), how yellow the grass is (curing) | Their places: a fixed net over the map. They stand within 144 m of the eye only, and end one by one |
| The low plants burn when the simulated fire arrives, as the shrubs of G15 | |

Its own fire comes from the simulation, not from this look: flame height, speed and how much of the crowns is gone differ with the fuel type. H3 and the flames with volume show that.

With J11 alone only the low plants come. The new shrubs need G15 as well, because they stand in place of those of G15.

**Another model in the place of a group.** `land/plantModels.ts` lists the models: mesh, sheet of leaves, bark colours, width by height. `STANDS` in `land/country.ts` says which model stands for a group, in every country or in one of them, and with which share. Nothing else names a model: burning, black trunks, the pictures for far away and the flames follow from its mesh.

**J15, green creeks**

| From the simulation and its maps | Decoration |
|---|---|
| Damp places: rainforest, wet forest and cells marked as a wet gully in the map of fuels, and every place where the dead leaves hold more than 10 % water in the simulation | Ferns and tree ferns there. How green they are |
| On a day when the dead leaves are dry, wet forest is only half as green as after rain | The ground is darker and greener there, also from afar |

The look does not stop or slow the fire: where a creek is damp enough, the simulation does that. It draws no water and no mist, because the simulation has neither. The map has no lines of creeks: a gully that the map of fuels does not know as wet forest stays as it is.

With a coloured layer or the plain ground on, the ground stays as today, and the low plants of J11 and J15 are not drawn: they would hide the colours (rule 3).

**Cost of J11 and J15.** Measured on the Arc 140T, all looks, with against without, six readings each, computer busy. Cliff: no difference. Grass: 0.3 to 1.6 ms more for the scene. Ferns at eye level: 0.5 to 2.2 ms more.

**K2, local trees and shrubs** (part of G15; on from Balanced; off: the models of before)

| From the simulation and its maps | Decoration |
|---|---|
| Where a plant stands, how high it is, and its group (kind of bark, wet forest, rainforest, heath ...): today's placement, from the map of fuels | Which of the 20 species it is. **The fire is computed from the fuel type and does not know the species** |
| Which species a place can have: the nearest named place, at most 40 km away (`AREAS` in `land/localPlants.ts`), and the areas that the sources name for a species (`studies/plants/species.json`) | The shares of the species in a forest |
| Height of the ground above sea level, damp ground (wet forest and wet gullies in the map of fuels) and height of the plant: a species stands only where they fit (`RULES`) | The width of a crown: the form of the species, 0.8 to 1.45 times |
| Burning, black trunks and brown crowns: as G15, from the simulated arrival | Young plants after an earlier fire are drawn as in G15. The own models "one year later" are not used yet |

Where no species fits, the model of before stands: in a place that no source names, in plantations of pine, in grass, among low plants (a share), and where a tree is higher than its species gets. Every plant has its own number, so it keeps its species when the view moves or the weather changes. `localPlants.test.ts` has the list of what may stand in each named place, and compares the copy of the facts (`land/species/speciesFacts.ts`) with `studies/plants`.

**How it is drawn.** `land/speciesStock.ts` makes the models of the shown place only, in small pieces; the models of before stand until then. A species has its close mesh from 90 pixels of height on (others 130), within the same limit of close meshes. The far pictures of all species are one mesh and one call.

**Measuring.** The page of `build-looks-page.mjs` has the button "Measure the local trees": it switches K2 on and gives the longest wait of the page while the models are made, then compares the map without and with K2 in turn, with draw calls and triangles.

**H18, wind in grass and trees, and G18, wind you can see** (G18 is a part of H18 and is off in every quality)

| From the simulation | Decoration |
|---|---|
| Which way and how far a plant bends: the simulated wind near the ground (its 10 m wind) at the place of the plant, which the fire changes too in the standard and high detail. Without simulated air: the wind of the weather, the same everywhere | How far a tree bends for a wind (at most about a fifth of its height; grass and shrubs up to half), how fast it swings |
| Gusts travel with the mean of that wind over the map | The gusts themselves: the simulation has no gusts of this size. A plant gets 0.45 to 1.55 times its usual bend, and its usual bend on average |
| Plants whose leaves the fire took catch 30 % of the wind, burnt shrubs 15 %, brown crowns down to 75 % | These shares |
| Waves run over open ground with grass, heath or open woodland in the map of fuels, and not where the fire has been | That a gust is pale and the grass between two gusts dark |
| Leaves and dust move with the wind at the eye. They come from about 4 m/s on. Leaves where the map has trees, dust on dry open ground, none of them where the fire has been | Their number, size and single paths. They are not embers and not ash |
| G18: a ribbon runs along the simulated wind, at its real speed, for 6 seconds | Where it starts, and that it runs 1.5 to 10 m above the ground. The wind is that of 10 m |

A new result of the simulation comes in over 1.5 seconds, so no plant jumps. *Calm picture*, and a system that asks for less motion, stop all of it: the plants keep the bend of the simulated wind, the ribbons stand, there are no flying leaves. With a coloured layer, the difference of two runs, the curtain of a section, the zones, coded trees or the plain ground on, waves, leaves, dust and ribbons are left out (rule 3); the plants still bend. The switch for swaying trees in the layers still stops the plants.

The own trees of G15, K2, J11 and J15 bend with H18. With G15 off, today's trees sway as today. The flames of G4 lean by their own rule (J4).

**How it is drawn.** `land/windInPlantsLook.ts` is the look. `land/plantWind.ts` holds the wind as one small picture and the one function that bends a plant. The close mesh, the simple one, the far picture and the flames of a crown all use it. For this the far picture is a card in three parts: about 28,000 triangles more for 7,000 far trees. With H18 off it is the card in one part, as before.

**Measuring.** Not done yet. Open the page of `build-looks-page.mjs` with `#size=1280x720&view=free&t=480&eye=600,-1000,3,300,3&looks=g15,g16,g17,j11,j12,j15,k2&sets=g15.g16.g17.j11.j12.j15.k2~g15.g16.g17.j11.j12.j15.k2.h18~g15.g16.g17.j11.j12.j15.k2.h18.g18` (a place near Katoomba) and press "Measure the local trees".

**Pictures by a script.** The forest is placed again when the camera has stood still for a third of a second; until then the plants of the view before stand. Draw with `view.renderNow()` until `view.vegPending` is 0 and `view.vegetation.placing` is false, and read the canvas itself. A picture taken sooner shows fewer or more trees than the same view a moment later; a step in time does not change them.

**G6, hot air** (`looks/camera/hotAirLook.ts`)

| From the simulation | Decoration |
|---|---|
| Where the air is hot: only over cells that have flames, strongest at the front | The movement of the air, and how far it moves the picture |
| How high it reaches: a little more than three times the flame height. It leans with the wind like the flames | Real hot air moves the view about as little; far away it cannot be seen, and it is not drawn larger there |

It moves places, it never changes a colour. What stands before the hot air stays still. When the computer asks for less motion, it is off: it is nothing but movement.

**G20, film camera** (`looks/camera/filmLook.ts`)

| From the simulation | Decoration |
|---|---|
| Nothing. It works on the finished picture | Exposure: brighter at night, darker when flames fill the picture. It changes by a third of a stop per second at most |
| | Glare round what is brighter than the screen, darker corners, a little grain |

- **Coloured layers (rule 3):** while a heat map, the difference of two runs, the curtain of a section, coded trees or land use is shown, the camera changes nothing (`coloursShown` in `cameraInside.ts`).
- **Coloured lines** (wind streaks, wind arrows, particles of the air) are drawn after the camera while it is on, as embers and names are. Their colours stay those of the key, but smoke does not hide them.
- **Less motion:** the exposure stays where it was when the camera was switched on.

**H20, heat camera, and J19, heat lens** (`looks/camera/heatLook.ts`)

| From the simulation | Decoration |
|---|---|
| Where the front is and when it came to each place; the flame height there | How ground cools: fast in the first minutes, then for hours. This is an assumption, the simulation has no temperature of the ground |
| Flames: where they stand, how high and how far they lean, from the same function as the flames of the picture | Their shape, which is that of the style in use, and how hot each part of a flame looks |
| Hidden hot places: only in cells that the simulation still counts as burning, also under smoke | Where in the cell the glowing spots are, and their size |
| The height of the sun | Warmer slopes towards the sun, cooler plants, small differences of the ground, the grain of the picture |

- **The scale has no degrees.** The key on the map says that it compares places.
- **Smoke is not drawn:** heat goes through it. A real camera loses a little behind thick smoke.
- **Embers** are drawn over the picture in their own colours, as names and icons are.
- **The lens** follows the mouse. Without a mouse it stands in the middle and the map moves under it.
- Under the full heat camera the walk through flames and smoke of G4 and G9 is left out (`covers` in `lookTypes.ts`).
- **The flames have the style in use,** so the same flame stands in the lens and beside it: the tongues of G4 or H5, the sheets of G3, the strokes of G2. With today's flames the heat has the shape of G4.
- **With G2 the paint is not heat.** A stroke gets one of four colours by chance. The heat camera takes the shape of the strokes only; how hot they look follows the height in the flame, hot below and cooler above.
- The flames are the text `flamesGlsl` of `volume/marchGlsl.ts`. A new value that this text reads must be given to the heat camera too; `views.test.ts` says so for each style.

**J20, real picture with training lines** (`looks/camera/linesLook.ts`)

| From the simulation | Decoration |
|---|---|
| Orange: the edge of the fire at the shown time. Pale: the same edge earlier, every 1 to 1,440 minutes, never more than about six lines. Both are lines of equal arrival time, blended between the cells as today's ground does | The width of the lines and their dark rim |

- **With K1 on,** the edge of now is the line of K1 (orange where it burns, dark where it is out, also through smoke). J20 then draws only the earlier edges.
- **"Where it may be next" is not drawn:** the simulation does not give it (rule 2).
- Lines of the past are left out in cells at the edge that have not all burnt, and where they would run into each other.

**H20, J19 and J20** are drawn after the film camera, so that exposure cannot change their colours. While a coloured layer is shown they are off (rule 3), and the key on the map says so.

**J18, from the helicopter** (`looks/camera/helicopterLook.ts`, `frontFlight.ts`)

| From the simulation | Decoration |
|---|---|
| Where it flies: cells that burn and lie beside ground that has not burnt. In each of 48 directions from the middle of the fire the strongest of them counts, and their places are evened out a little | How fast: 170 m in 12 seconds of real time, whatever the speed of the run, then a rest of 0.8 s. When the wind turns, the eye changes its side at 25 m/s at most |
| From which side it looks: from where the wind of the run comes, so the smoke goes away from the eye | How high: 250 m over the front, 300 m beside it, higher where a hill or a cliff stands between |

- **It draws nothing.** The smoke and its gaps are those of the map. So it flies over coloured layers too.
- **It stays at the fire.** Burning places that follow each other within 300 m are one front. The flight stays at the front where it is while that burns, and begins at the longest one. It does not rest in a gap longer than a leg: it crosses it at once. Measured on `katoomba3-standard-4h` at minutes 60, 120, 130 and 140 (40 rests each): no rest is more than 46 m from the burning edge; before this rule up to 251 m.
- **The rest is needed:** the map places its trees anew only after the camera has stood still for 0.35 s, and only when it has gone about 250 m since the last time. In a flight of 47 s this happened twice. The change cannot be seen in the pictures. It takes one longer frame, at the end of a rest or as the next leg starts: 36 and 134 ms of processor time in the container, which was busy with other work. Not yet measured on a real computer.
- **A hand on the map** stops the flight; it goes on 10 s later. "Fly to the fire", the top view and eye level stop it as well.
- **Wind in the plants (H18, G18)** goes on during the flight. At this height there are no flying leaves and no puffs of dust; ribbons are seen up to 700 m.
- **Less motion** (a setting of the system): one still place over the front, no flight. **Nothing burns:** the camera does not move.

**Flashing (rule 4).** Checked on 2 January 2027 with all 41 looks on (commit 51660690), 480 x 270, in 16 x 9 blocks. A swing is a change of light of 10 % or more. The limit is 3 flashes (6 swings) in a second. Most swings in a second in one block, at 24 pictures per second: 2 near the front at minute 24 by day, 1 at night, 2 with the heat camera, 1 at the wind change (minute 130). In a flight of J18 of 47 s (12 pictures per second): 2. Saturated red: no block of any picture has it. Faster flicker than half the number of pictures cannot be seen by this check.

**Cost of G6 and G20.** Measured on the owner's computer (Intel Arc 140T) at 1024 x 576, commit 1521b285: G20 adds 0.8 ms to the joining, G6 0.3 to 0.8 ms to the smaller pictures. Together 1.1 to 1.9 ms in every view and detail; the limit is 3 ms at 0.78 million pixels. Both are on from *Balanced*.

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
node bridge/looks/ground/page.mjs RUN_FOLDER OUT.html [TIMES]       the same page with two more views: on the burnt ground, from above
node bridge/looks/ground/shoot.mjs OUT.html FOLDER NAME=HASH ...   its pictures, many on one loaded page
```

The page has a switch for each look, three views, the recorded times, the number of pixels, the detail, night, and *Measure*. It writes the figures on the page. `OUT.html#size=1280x720&measure=1` measures at once, with that many pixels.

`node looks-page/ember-views.mjs OUT.html` adds five views to a finished page: *Where an ember lit a fire*, *In the embers*, *Close to the flames*, *Embers on the ground* and *Over a cliff edge*.

## Who can do what side by side

The lanes and their looks are in [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md), *Lanes of the desktop looks*. Each lane owns its folder under `bridge/looks/` and its tests. The shared lines are the three of step 3 above.

`lookHost.ts`, `lookTypes.ts`, `composePass.ts`, `fields.ts` and `fieldsGlsl.ts` belong to the lane of fire and smoke. If a place is missing there, ask for it instead of adding a second one.
