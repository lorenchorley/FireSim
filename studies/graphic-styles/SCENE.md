# The common scene of the twenty sketches

Plan: [`GRAPHICS.md`](../../docs/plans/dotnet/GRAPHICS.md). These are sketches to choose a look. The fire in them is drawn, not simulated.

Everything is drawn by fragment shaders (WebGL 2, GLSL ES 3.00), with no library, no network and no picture files.

## Files

| File | What |
|---|---|
| `scene.glsl` | The functions below: the hillside, the trees, the fire front, the sky, today's look |
| `sketches/g01.glsl` to `g20.glsl` | One sketch each. First line: `// view: wide`, `near`, `ground`, `rock` or `sky` |
| `list.json` | For each sketch: id, name, part, realism, one sentence, cost on a computer and on a phone (light, medium, heavy), style names |
| `compose.mjs` | Puts shader text together: one sketch, or the sketches of a style in one picture |
| `page.html` | The page without its data |
| `build.mjs` | Puts all in one file, `graphic-styles.html` (Node, no packages) |
| `shots.mjs` | Pictures of every sketch at two moments, for checking by eye; with `--stills` the still pictures that `build.mjs` puts in the page; with `--page` a check of the page |

## Given to each sketch

```glsl
uniform vec2 uRes;      // pixels
uniform float uTime;    // seconds; the scene repeats after 12 s without a jump
uniform int uView;      // 0 wide, 1 near the front, 2 on the ground, 3 at the foot of the rocky step, 4 low and far, looking up
```

A sketch defines `void mainImage(out vec4 colour, in vec2 pixel)`. It uses these functions of `scene.glsl`, whose names and meaning are fixed:

```glsl
float hash1(vec2 p);  float hash1(vec3 p);           // 0 to 1
float noise(vec3 p);  float fbm(vec3 p, int octaves); // 0 to 1
void  camera(in vec2 pixel, out vec3 ro, out vec3 rd); // metres; x along the fire's way (uphill), y up, z along the front
float ground(vec2 xz);  vec3 groundNormal(vec2 xz);    // a slope of about 15 degrees with a rocky step
float traceGround(vec3 ro, vec3 rd);                   // distance, or -1
float frontX(float z);                                 // where the fire front is now; it moves uphill slowly and starts again
float burnt(vec2 xz);                                  // seconds since the front passed, below 0 if it has not
float flameHeight(float z);                            // metres, 3 to 9, flickers
vec3  windAt(vec3 p);                                  // m/s, about 6, uphill, faster with height
float smokeDensity(vec3 p);                            // 0 to 1, a column that leans with the wind
vec4  traceTrees(vec3 ro, vec3 rd, float far);         // distance (or -1), kind (0 trunk, 1 crown), id, height in the tree 0 to 1
vec3  sunDir();  vec3 skyColour(vec3 rd);              // late afternoon
vec3  shadeGround(vec3 p);  vec3 shadeTree(vec3 p, vec4 hit); // today's look, with burnt ground
vec3  baseScene(vec3 ro, vec3 rd, out float depth);    // ground, trees and sky, without fire, smoke and embers
vec3  todayFire(vec3 c, vec3 ro, vec3 rd, float depth);
vec3  todaySmoke(vec3 c, vec3 ro, vec3 rd, float depth);
vec3  todayEmbers(vec3 c, vec3 ro, vec3 rd, float depth);
vec3  today(vec2 pixel);                               // all of today's look together
vec3  toneMap(vec3 linear);                            // to the screen; the light before it is linear
```

A sketch changes its own part only and keeps today's look for the rest, so that the choice is about one thing at a time.

## Limits

- 640 x 360 pixels at 30 pictures per second on a computer with an ordinary graphics card. Loops of at most 64 steps.
- No flashing: no large area changes between dark and bright more than three times in a second.
- Flames, smoke and embers stay where the scene has them. No people, no houses on fire.

## The second page

Same scene, same rules. Its base is the look the owner kept (`GRAPHICS.md`), not today's application.

| File | What |
|---|---|
| `kept.glsl` | The kept look, cheap enough to be the background of every sketch; functions below |
| `sketches/h01.glsl` to `h20.glsl` | One sketch each, same form as the first twenty |
| `list-2.json` | As `list.json`; one more field, `simulated`: "yes", "partly" or "no", with a few words: does the simulation have this today? |
| `noise.mjs` | Makes `uNoise`, always the same; the page has a copy of it |
| `compose-2.mjs`, `build-2.mjs` | Give each sketch only the functions it uses; build the page and print the size of each sketch |
| `graphic-styles-2.html` | The page: `node shots.mjs 2 --stills`, then `node build.mjs 2` |

```glsl
uniform highp sampler3D uNoise;            // 64 x 64 x 64, repeats, made by the page: r one octave, g four octaves, b cells, a a second r
float n1(vec3 p);  float n4(vec3 p);       // 0 to 1, one read of uNoise each; use these, never fbm() in a loop
vec3  keptBase(vec3 ro, vec3 rd, out float depth);          // ground, burnt ground, rock, trees, sky
vec4  keptFire(vec3 ro, vec3 rd, float depth, int steps);   // colour already multiplied by its cover, and cover
vec4  keptSmoke(vec3 ro, vec3 rd, float depth, int steps);  // idem
vec3  keptEmbers(vec3 c, vec3 ro, vec3 rd, float depth);
vec3  keptLight(vec3 p, vec3 n);                            // light of the fire on a surface
vec3  keptCamera(vec3 c, vec2 pixel);                       // glare and exposure, cheap
vec3  kept(vec2 pixel);                                     // all of it, linear
```

**The time to prepare counts.** Windows needed 5 to 20 s for each sketch of the first page. So: noise only from `uNoise`; one march for fire and smoke together where possible; no function with a loop called inside a loop; no loop with more than 48 steps; at most 12 KB of text for one sketch with what it uses. (The kept look alone needs about 15.7 KB, so no sketch with the whole look can meet that number; `build.mjs 2` prints each size.)

## The third page

Base: everything kept so far. Files `sketches/j01.glsl` to `j20.glsl`, `list-3.json`, `graphic-styles-3.html` (`node build.mjs 3`), `land.glsl`.

`land.glsl` is a second scene, a whole landscape of about 6 x 6 km in the way of the Blue Mountains: a plateau with sandstone cliffs, a wide valley, a narrow gully that climbs to the plateau, ridges behind ridges. The forest is a height and a colour on the ground, never single trees, so it is much cheaper to prepare than `kept.glsl`. A sketch uses one of the two scenes, not both: first line `// scene: kept` or `// scene: land`.

```glsl
void  landCamera(in vec2 pixel, out vec3 ro, out vec3 rd);   // uView 5 far (from a lookout), 6 above (oblique, slow flight), 7 gully
float landHeight(vec2 xz);  vec3 landNormal(vec2 xz);  float landTrace(vec3 ro, vec3 rd);
float landForest(vec2 xz);                                    // 0 rock or grass, 1 dense forest; damp in gullies
float landArrival(vec2 xz);                                   // seconds since the front passed, below 0 before; the scene repeats after 12 s
vec4  landFire(vec3 ro, vec3 rd, float depth);                // flames as seen from far: a lit line with height and flicker
vec4  landSmoke(vec3 ro, vec3 rd, float depth, vec3 wind, float spread, int steps); // one plume, bent by the wind
vec3  landShade(vec3 p, vec3 n, vec3 sun, vec3 sunColour);    // forest, rock layers, burnt ground, far haze
vec3  landSky(vec3 rd, vec3 sun);
vec3  land(vec2 pixel);                                       // all of it, linear
```

| File | What |
|---|---|
| `land.mjs` | Makes the two textures of the land, always the same: `uLand` (height, slopes, forest) and `uBurn` (when the fire comes, how hard, damp, cliff). The page has a copy of it |
| `compose-3.mjs`, `build-3.mjs` | As for the second page. A function of a sketch replaces the one with the same name in the scene files |

Also in `land.glsl`: `landDamp`, `landSpeed`, `landShadow`, `landHaze`, `landLit`, `landBase` (ground and sky in one call), `landPlume`, `landPuff`. Switches: `gFireTime` (45 the valley, 97 the gully, 200 all burnt), `gFlame`, `gPlume`, `gGlow`, `gNight`.
