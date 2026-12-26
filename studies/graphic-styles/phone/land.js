// Phone looks of the land and the views: P11 firelight, P15 four states of the ground, P16 trees, P17 wind, P19 heat camera, P20 lines.
// P11, P15, P16 and P17 are one full-screen shader made of four pieces: alone it holds one piece, together the ones that are on,
// so four looks cost little more than one. At most 8 reads for each pixel. "Simple" leaves out what stands in "#if ... > 1".
const LAND_IDS = ['P15', 'P16', 'P17', 'P11'];
const LAND_FS = `in vec2 uv; out vec4 o;
uniform sampler2D uColour, uDay, uDepth, uKind, uArrival, uNoise; uniform float uNow, uTime, uNight, uFar; uniform vec2 uWind; uniform vec3 uEye, uX, uY, uZ;
float ss(float a, float b, float x) { return smoothstep(a, b, x); }
void main() {
  vec2 at = uv;
#if P17 > 1
  // The trees sway: the picture itself moves a little, more the higher above the ground. The sky has no detail, so it shows only on the trees.
  at.x += (1.0 - uFar) * ss(0.36, 0.60, uv.y) * (0.0060 * sin(uTime * 1.25 + uv.x * 9.0) + 0.0022 * sin(uTime * 2.7 + uv.x * 31.0 + uv.y * 17.0));
#endif
  vec4 k = texture(uKind, at); float kind = floor(k.r * 4.25 + 0.5); if (kind < 0.5) { 
#if P17 > 1
    if (uFar < 0.5 && uv.y < 0.72) { o = vec4(texture(uColour, at).rgb, 1); return; }
#endif
    discard; }
  vec3 c = texture(uColour, at).rgb; float age = texture(uArrival, at).r + uNow, w = min(texelFetch(uDepth, ivec2(at * vec2(360, 640)), 0).r, 9000.0);
  vec2 q = 2.0 * at - 1.0; vec3 p = uEye + w * (uZ + q.x * uX + q.y * uY); float tree = step(2.5, kind), leaf = step(3.5, kind), rock = kind == 2.0 ? 1.0 : 0.0, l = dot(c, vec3(0.3, 0.59, 0.11));
  vec4 n = texture(uNoise, p.xz * mix(0.11, 0.0021, uFar)), m = texture(uNoise, p.xz * mix(0.55, 0.0105, uFar) + vec2(0.3, p.y * 0.05 * (1.0 - uFar))); vec3 add = vec3(0);
#if P17
  { // light waves that run with the wind over grass, weaker over the crowns, and none where it has burnt
    vec2 d = normalize(uWind); float s = mix(1.0, 0.0125, uFar), a = dot(p.xz, d) * s, b = dot(p.xz, vec2(-d.y, d.x)) * s;
    float ripple = texture(uNoise, vec2(a * 0.21 - uTime * 0.23, b * 0.055 + 0.1 * n.a)).a, wave = texture(uNoise, vec2(a * 0.060 - uTime * 0.085, b * 0.020 + 0.12 * n.g)).g; c *= 1.0 + (1.0 - rock) * (1.0 - ss(-0.5, 0.5, age)) * mix(1.0, 0.45, leaf) * (1.0 - tree * (1.0 - uFar)) * (0.33 * ss(0.34, 0.68, wave) + (1.0 - uFar) * 0.28 * ss(0.36, 0.66, ripple) - 0.15 - 0.12 * (1.0 - uFar)) * (1.0 - ss(mix(16.0, 2600.0, uFar), mix(42.0, 4200.0, uFar), w));
  }
#endif
  float old = ss(0.0, mix(2.5, 1.2, uFar), age + 1.6 * (m.g - 0.5)), dim = mix(1.0, 0.22, uNight);
#if P15
  { // burning, glowing, burnt
    float ground = 1.0 - tree * (1.0 - uFar); 
#if P16
    ground *= 1.0 - 0.9 * leaf;
#endif
    float ash = ss(0.52, 0.74, 0.35 * n.a + 0.65 * m.a) * ss(4.0, 14.0, age) * 0.75; vec3 black = mix(vec3(0.115, 0.105, 0.10) + 0.10 * (m.g - 0.4), vec3(0.42, 0.41, 0.40), ash) * dim * (0.55 + 0.9 * dot(texture(uDay, at).rgb, vec3(0.33)));
    c = mix(c, black, old * ground * (1.0 - 0.55 * rock));
    float hot = exp(-max(age, 0.0) / mix(5.0, 3.0, uFar)) * ss(-0.3, 0.5, age) * (1.0 - 0.8 * rock);
#if P15 > 1
    hot *= 0.25 + 1.6 * ss(0.50, 0.75, m.a + 0.10 * sin(uTime * 1.3 + 20.0 * n.g)) + 0.8 * ss(0.30, 0.05, m.b);
#endif
    add += ground * (vec3(1.0, 0.36, 0.05) * hot * 0.85 + vec3(1.0, 0.72, 0.28) * ss(-0.5, 0.2, age) * (1.0 - ss(0.8, 1.6, age)) * 0.75);
  }
#endif
#if P16
  { // brown where the fire was low, black where it was strong; the trunk turns black from the foot up
    float id = k.b, turn = ss(1.0, mix(7.0, 3.0, uFar), age - 2.0 * id), light = dot(texture(uDay, at).rgb, vec3(0.33)), hard = ss(0.38, 0.62, k.a * 0.9 + mix(0.25 * (id - 0.5), 0.9 * (n.g - 0.45) + 0.3 * (id - 0.5), uFar));
    vec3 brown = vec3(0.56, 0.37, 0.21) * (0.30 + 1.25 * light) * dim, char0 = vec3(0.17, 0.155, 0.15) * (0.35 + 1.1 * light) * dim, bark = vec3(0.13, 0.115, 0.11) * (0.5 + light) * dim;
    c = mix(c, mix(brown, char0, hard * ss(3.0, 9.0, age + 4.0 * uFar)), leaf * turn); c = mix(c, bark, (tree - leaf) * (1.0 - uFar) * ss(0.0, 0.25, age * 0.10 - k.g));
#if P16 > 1
    add += vec3(1.0, 0.40, 0.07) * leaf * ss(0.55, 0.8, m.a) * ss(0.0, 1.0, age - 2.0 * id) * exp(-max(age - 2.0 * id, 0.0) * 0.45) * 0.8;      // last sparks in the crown
#endif
  }
#endif
#if P11
  { // warm light on both sides of the front, more on what stands up, much more at night
    float reach = mix(age < 0.0 ? 7.0 : 4.5, age < 0.0 ? 1.9 : 1.3, uFar), lit = exp(-abs(age) / reach) * (0.45 + 0.75 * k.a) * (1.0 + 0.35 * tree * (1.0 - uFar));
#if P11 > 1
    lit *= 0.80 + 0.40 * texture(uNoise, vec2(uTime * 0.11 + p.x * 0.004, p.z * mix(0.02, 0.0009, uFar))).g;
#endif
    vec3 own = mix(texture(uDay, at).rgb, c, uNight < 0.5 ? 1.0 : ss(0.0, 1.0, age)); add += (0.10 + own) * vec3(1.0, 0.44, 0.13) * lit * mix(0.85, 1.05, uNight);
  }
#endif
  o = vec4(1.0 - (1.0 - min(c, 1.0)) * (1.0 - min(add, 1.0)), 1.0);
}`;

function landLook(gl, base, ids) {
  const made = {}, get = (state) => { const k = ids.map((id) => state.on?.[id] ?? state.quality).join(''); return made[k] ??= base.program(base.FULL, LAND_IDS.map((id) => `#define ${id} ${ids.includes(id) ? k[ids.indexOf(id)] : 0}\n`).join('') + LAND_FS); };
  return {
    draw(state) {
      const g = get(state), c = base.camera(state.view); gl.useProgram(g.p); landTextures0(base, g); gl.uniform1f(g.at('uNow'), state.arrival); gl.uniform1f(g.at('uTime'), state.time); gl.uniform1f(g.at('uNight'), state.night); gl.uniform1f(g.at('uFar'), state.view === 'far' ? 1 : 0); gl.uniform2f(g.at('uWind'), state.wind[0], state.wind[1]);
      gl.uniform3fv(g.at('uEye'), c.eye); gl.uniform3fv(g.at('uX'), c.right.map((x) => x * base.width / base.height / c.f)); gl.uniform3fv(g.at('uY'), c.up.map((x) => x / c.f)); gl.uniform3fv(g.at('uZ'), c.forward); gl.drawArrays(gl.TRIANGLES, 0, 3);
    },
    free() { for (const g of Object.values(made)) gl.deleteProgram(g.p); },
  };
}
function landTextures0(base, g) { [['uColour', base.colour], ['uDay', base.day], ['uDepth', base.depth], ['uKind', base.kind], ['uArrival', base.arrival], ['uNoise', base.noise]].forEach(([n, t], i) => { if (g.at(n)) base.bind(i, t, g.at(n)); }); }

// P19: what a heat camera shows. It needs no picture, no smoke and no flames, so it replaces all other looks.
const HEAT_FS = `in vec2 uv; out vec4 o; uniform sampler2D uKind, uArrival, uNoise; uniform float uNow, uTime, uFar;
float ss(float a, float b, float x) { return smoothstep(a, b, x); }
float flame(vec2 at, float high) { float a = texture(uArrival, at).r + uNow; return ss(-0.4, 0.2, a) * (1.0 - ss(1.0, 2.4, a)) * high; }
vec3 iron(float h) { return clamp(vec3(1.55 * h - 0.06 + 0.25 * sin(h * 3.1), 1.75 * h * h - 0.42 * h, h < 0.5 ? 0.62 * sin(h * 6.283) + 0.05 : 4.6 * (h - 0.80)), 0.0, 1.0); }
void main() {
  vec4 k = texture(uKind, uv), n = texture(uNoise, uv * vec2(1.0, 1.78) * 3.0); float kind = floor(k.r * 4.25 + 0.5), age = texture(uArrival, uv).r + uNow, h = kind < 0.5 ? 0.02 + 0.05 * (1.0 - uv.y) : 0.17 + 0.05 * (n.g - 0.5) + (kind == 2.0 ? 0.08 : kind > 2.5 ? -0.05 : 0.0) + 0.04 * (k.b - 0.5);
  if (kind > 0.5 && age > 0.0) h = max(h, 0.20 + 0.58 * exp(-age / mix(9.0, 5.0, uFar)) * (0.72 + 0.55 * n.a) + 0.10 * exp(-age / 40.0));
#if FULL > 1
  // A flame stands where the ground is on one side of the front and the ground a flame's height lower is on the other side.
  float t = texture(uNoise, vec2(uv.x * mix(1.7, 7.0, uFar), uv.y * mix(0.8, 3.0, uFar) - uTime * 0.30)).g, u = texture(uNoise, vec2(uv.x * mix(3.9, 15.0, uFar), uv.y * mix(1.6, 6.0, uFar) - uTime * 0.55 + 0.5)).a, size = mix(0.15, 0.022, uFar) * ss(0.30, 0.68, 0.6 * t + 0.4 * u);
  vec2 low = uv + vec2(-0.05, -1.0) * size, half0 = uv + vec2(-0.03, -0.5) * size; float here = step(0.0, age), a1 = texture(uArrival, low).r + uNow, a2 = texture(uArrival, half0).r + uNow;
  if (kind < 0.5) here = 0.0; float f = max(0.80 * abs(here - step(0.0, a1)), 0.96 * abs(here - step(0.0, a2))); if (kind < 0.5 && texture(uKind, low).r > 0.6 || a1 > 60.0 || a1 < -300.0 || kind > 2.5 && age > -3.0 && uFar < 0.5) f = 0.0; /* a tree that burns is hot all over: no holes in its crown */ h = max(h, f * (0.74 + 0.40 * u + 0.12 * t));
#endif
  h = max(h, flame(uv, kind > 2.5 && uFar < 0.5 ? 0.80 + 0.22 * (n.a - 0.4) : 1.0)); o = vec4(iron(clamp(h, 0.0, 1.0)), 1.0);
}`;
// P20: lines at equal steps of time. The orange of the front is the one the application uses.
const LINES_FS = `in vec2 uv; out vec4 o; uniform sampler2D uKind, uArrival; uniform float uNow, uFar;
void main() {
  float k = texture(uKind, uv).r * 4.25; if (k < 0.5 || (uFar < 0.5 && k > 2.5)) discard; float a = texture(uArrival, uv).r, age = a + uNow, w = max(length(vec2(dFdx(a), dFdy(a))), 0.001); if (w > 6.0) discard;
  float front = abs(age) / w, step0 = 5.0, past = abs(fract(age / step0 + 0.5) - 0.5) * step0 / w, on = age > 0.5 * step0 && age < 42.0 ? 1.0 - smoothstep(0.4, 1.3, past) : 0.0; on *= 1.0 - smoothstep(0.6, 1.4, w);
#if FULL < 2
  on = 0.0;
#endif
  float dark = 1.0 - smoothstep(2.0, 3.4, front), light = 1.0 - smoothstep(1.2, 2.2, front); vec3 c = vec3(0.90, 0.88, 0.84); float cover = on * mix(0.85, 0.35, age / 42.0); c *= cover;
  cover = max(cover, 0.6 * dark); c = mix(c * (1.0 - dark), vec3(1.0, 0.45, 0.10), light); cover = max(cover, light); o = vec4(c, cover);
}`;
function viewLook(gl, base, fs) {
  const made = {}; return { draw(state) { const g = made[state.quality] ??= base.program(base.FULL, `#define FULL ${state.quality}\n${fs}`); gl.useProgram(g.p); landTextures0(base, g); gl.uniform1f(g.at('uNow'), state.arrival); gl.uniform1f(g.at('uTime'), state.time); gl.uniform1f(g.at('uFar'), state.view === 'far' ? 1 : 0); gl.drawArrays(gl.TRIANGLES, 0, 3); }, free() { for (const g of Object.values(made)) gl.deleteProgram(g.p); } };
}
export const TOGETHER = { ids: LAND_IDS, make: landLook };
export const LAND = [...LAND_IDS.map((id) => ({ id, make: (gl, base) => landLook(gl, base, [id]) })), { id: 'P19', make: (gl, base) => viewLook(gl, base, HEAT_FS) }, { id: 'P20', make: (gl, base) => viewLook(gl, base, LINES_FS) }];
