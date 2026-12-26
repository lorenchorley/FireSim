# The last goal: 20 graphical improvements to pick from

Added on 2026-12-24 (decision D55). It is the last stage of the [port to .NET](CONTRACT.md). The selection can be made at any time. Building starts when the .NET desktop application runs a whole fire on the 3-D map.

**What the owner asked for:** "develop a selection of 20 different graphical improvements that i can pick from with varying degrees of realism, from cartoony, to ultra realistic. It should include all aspects of the simulation, especially the fire, the smoke and the flying embers."

**Corrected by the owner on 2026-12-26:** the twenty are "just a selection of possible styles to pick from". The first plan built all twenty into the application before the choice. That was wrong.

**What is delivered.** Two steps:

1. **The selection.** One page that opens by itself, without a network. It shows the twenty as small moving pictures of the same bushfire scene, from cartoon to as real as possible, with today's look beside them. The owner marks *Keep*, *Maybe* or *No*. They are sketches: the fire in them is drawn, not simulated, and the page says so.
2. **The application gets only what the owner picks.** The rules and the build below apply to these.

## The list

Realism goes from 1 (cartoon) to 5 (as real as we can make it). The list is a proposal. A line may be replaced before work on it starts, as long as there are 20.

| # | Part | Improvement | Realism | What it looks like |
|---|---|---|---|---|
| G1 | Fire | Cartoon flames | 1 | Flat, bright shapes with a dark outline that stretch and bounce |
| G2 | Fire | Painted flames | 2 | Flames with visible brush strokes, a few warm colours |
| G3 | Fire | Layered flames | 3 | Several sheets of flame in depth, with the simulated height and lean |
| G4 | Fire | Flames with volume | 5 | Fire that fills space, with colours from its temperature, torn off at the tips |
| G5 | Fire | Light from the fire | 4 | The fire lights the ground, the trees and the smoke, above all at night |
| G6 | Fire | Hot air | 4 | The view trembles above the front |
| G7 | Smoke | Cartoon smoke | 1 | Round clouds in two or three flat tones |
| G8 | Smoke | Soft smoke column | 3 | Many soft puffs with a bright and a dark side, in place of today's puffs |
| G9 | Smoke | Smoke with volume | 5 | The simulated smoke drawn in full depth: sunlight inside it, a shadow on the ground, colour from white to black |
| G10 | Smoke | Inside the smoke | 4 | Haze, an orange sun and a shorter view when the camera is in the smoke |
| G11 | Embers | Cartoon sparks | 1 | Large sparks with a tail, easy to follow |
| G12 | Embers | Glowing embers | 3 | Each kind of ember has its size, its glow and its trail, and darkens as it cools |
| G13 | Embers | Ember storm | 5 | Close up: burning strips of bark, leaves and twigs that turn in the wind, hit the ground, and glow where a new fire starts |
| G14 | Trees and ground | Toy landscape | 1 | Simple trees and hills with few sides and flat colours |
| G15 | Trees and ground | Trees that burn | 4 | A tree catches fire from below, burns in its crown, then stays black |
| G16 | Trees and ground | Burnt ground | 4 | Black and white ash, glowing logs, thin smoke after the front has passed |
| G17 | Trees and ground | Real ground and rock | 5 | Close detail of soil, grass and rock, with the cliffs made from photos |
| G18 | Air | Wind you can see | 2 | Drawn ribbons of wind, trees that lean, dust and leaves near the ground |
| G19 | Sky | Real sky and storm cloud | 5 | Sun, dusk and night with true light through the air, and the cloud that a very large fire makes |
| G20 | Camera | Film camera | 5 | Exposure that adapts to bright flames, glare, blur of distance and of motion |

Fire, smoke and embers have 13 of the 20. Every part goes from simple to real, except the air, the sky and the camera, which have one each.

## The owner's choice from the first twenty

Made on 2026-12-26, on the selection page (decision D57).

| Choice | Improvements |
|---|---|
| Keep (12) | G4, G5, G6, G9, G10, G12, G13, G15, G16, G17, G19, G20 |
| Maybe (4) | G2, G3, G8, G18 |
| No (4) | G1, G7, G11, G14 |

The direction is clear: as real as possible, and nothing from the cartoon side. The twelve are being built. The four *Maybe* wait for the second choice, which offers a more real version of three of them (H5, H10, H18).

## The second twenty

The owner asked for "another 20 choices of various aspects like this, refined by my current choices". Every sketch starts from the look the owner kept, so *Before* on this page means the first twelve, not today's application. Same rules, same page, same way to choose.

| # | Part | Improvement | Realism | What it looks like |
|---|---|---|---|---|
| H1 | Fire | Crown fire | 5 | The fire climbs into the crowns and runs through them: a wall of flame about twice as high as the trees |
| H2 | Fire | Fire whirl | 5 | A turning column of flame and ash that stands up on the burnt edge and dies away |
| H3 | Fire | Flames that fit the plants | 4 | Low quick flames in grass, thicker ones in shrubs, thin ones that climb the bark: you see what burns |
| H4 | Fire | Flames behind dark smoke | 5 | The smoke hides the front; deep red and orange show through its gaps |
| H5 | Fire | Real flames, light version | 4 | Between G3 and G4: the look of flames with volume at a much lower cost, for phones and wide views |
| H6 | Smoke | Smoke that shows the fuel | 5 | White from damp leaves, grey from grass, brown to black over the hottest part, side by side in one column |
| H7 | Smoke | Smoke in the valley | 5 | In the evening the smoke sinks, fills the valley like a lake and flows round the ridges |
| H8 | Smoke | Sunbeams through smoke | 5 | Beams of light and shadows of trees that stand in the smoke |
| H9 | Smoke | Day turned to night | 5 | Under the column it gets dark in the middle of the day, with a red edge of light on the horizon |
| H10 | Smoke | Real smoke, light version | 4 | Between G8 and G9: billows with a lit and a dark side at a much lower cost, for phones and wide views |
| H11 | Embers | Embers that fly far | 4 | The wind carries embers over the rock step; small fires start ahead of the front and grow towards it |
| H12 | Embers | Embers at night | 5 | Long glowing curves that show every turn of the wind, as in a photograph with a long exposure |
| H13 | Embers | Falling ash | 4 | Grey flakes sink, turn and settle, until grass and rock are pale |
| H14 | Trees and ground | Burning bark | 5 | Close to a trunk: strips of bark curl, catch fire, tear off and fly away |
| H15 | Trees and ground | Leaves that dry before the fire | 4 | The heat turns the leaves and the grass from green to brown, with a little steam, before the flames arrive |
| H16 | Trees and ground | Fire at the cliff | 5 | Flames at the foot of a sandstone cliff: light on the rock, a black trail of soot, sparks that rise along the wall |
| H17 | Trees and ground | The morning after | 5 | Low sun, black trunks, white shapes of ash where logs lay, last threads of smoke, unburnt islands of green |
| H18 | Air, sky and camera | Wind in grass and trees | 4 | G18 without drawn ribbons: gusts run over the grass as waves, crowns bend, leaves and dust fly |
| H19 | Air, sky and camera | Storm made by the fire | 5 | The cloud above the fire grows, darkens and glows softly from inside, with rain that dries before it lands |
| H20 | Air, sky and camera | Heat camera | 3 | The view of a fire crew's heat camera: white hot front, warm ground behind it, embers and hidden hot spots through the smoke |

H1, H2, H7, H11 and H19 show things that a fire does. Rule 2 holds: the application may show them only when the simulation has them. Each card says whether the simulation has them today.

## Ready-made styles

Choosing one by one takes time, so five styles combine them. The owner can start from a style and change single lines.

| Style | Made of |
|---|---|
| Cartoon | G1, G7, G11, G14, G18 |
| Illustrated | G2, G7, G12, G14, G18 |
| Clear training view | G3, G8, G12, G16, G18 |
| Realistic | G3, G5, G6, G8, G10, G12, G15, G16, G19 |
| Ultra realistic | G4, G5, G6, G9, G10, G13, G15, G16, G17, G19, G20 |

## The selection page

- Folder `studies/graphic-styles`. One HTML file, made from one small file for each sketch.
- Every sketch shows the same hillside, trees, wind and fire front. It uses the view that suits it: wide, near the front, or on the ground in the embers.
- A press shows today's look in the same view, to compare. The five styles are shown too.
- Beside each one: what it looks like, its realism, and a first idea of what it costs on a computer and on a phone (light, medium, heavy). That is an estimate until it is built.
- The choices can be copied as text.

## Rules

1. **The picture never changes the fire.** An improvement reads the simulation and writes nothing back. A test compares the results with every improvement on and off.
2. **It never shows a fire that the simulation does not have.** Flame height, lean, smoke, embers and burnt ground come from the simulated values. What is only decoration is written down for each improvement, and the application says so.
3. **The coloured layers and their keys keep their meaning** in every style. The colours of intensity are for training, and no style repaints them.
4. **No fast flashing**, because it can cause seizures. A calm version is used when the computer asks for less motion.
5. **Speed is measured, not guessed.** Target on the owner's desktop: 30 pictures per second or more at normal window size with one style on. An improvement that misses it is reported to the owner with its real figure.
6. New drawing code goes in `dotnet/Fs.Map`. Pictures, sounds and models from elsewhere need a licence that allows them in a public repository, recorded beside the file.

## How the chosen ones are built

1. The switch for each chosen improvement, and the measuring of speed.
2. The chosen improvements, side by side where they do not touch the same drawing code.
3. One check of the combinations that the owner uses, with pictures looked at one by one.
4. What is kept becomes the choice in *Settings*.

**Done when** the owner has picked, and every pick works in the application, with its measured speed, and with rule 1 proven by its test.
