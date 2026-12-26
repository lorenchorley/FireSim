// view: ground
// H3 Flames that fit the plants: ankle-high flames in grass, thick ones in shrubs, thin ones that climb the bark.
const vec3 TREE = vec3(-0.6, 11.0, -4.0);             // place x, height, place z
vec2 shrub(float id) { return vec2(-3.2 + 5.2 * hash1(vec2(id, 4.0)), (id + 0.5 + 0.4 * (hash1(vec2(id, 6.0)) - 0.5)) * 2.9); }
float burning(vec2 p, float last) { float t = burnt(p); return smoothstep(-5.0, -1.0, t) * (1.0 - smoothstep(last, last + 6.0, t)); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d), n = vec3(0, 1, 0);
  // Shrubs.
  for (int i = -7; i < 3; i++) {
    float id = float(i), size = 0.75 + 0.45 * hash1(vec2(id, 9.0)); vec2 s = shrub(id);
    vec3 b = vec3(s.x, ground(s) + 0.55 * size, s.y), k = vec3(1.0, 1.25, 1.0) / size, q = (ro - b) * k, r = rd * k;
    float A = dot(r, r), B = dot(q, r), e = dot(q, q) - B * B / A; if (e > 1.2) continue;
    float t = (-B - sqrt((1.2 - e) * A)) / A; vec3 p = ro + rd * t; float leaf = 0.8 * n1(p * 4.0) + 0.7 * n1(p * 11.0), t2 = burnt(s);
    if (t < 0.5 || t > d + 0.3 || e > 1.45 - 0.85 * leaf - 0.35 * smoothstep(4.0, 12.0, t2)) continue;
    n = normalize(q + r * t + 0.9 * (vec3(n2(p * 6.0), leaf * 0.6) - 0.5)); d = t;
    vec3 col = mix(vec3(0.17, 0.20, 0.08), vec3(0.03, 0.022, 0.018), smoothstep(-3.0, 3.0, t2 + 2.0 * (0.5 - p.y + b.y))) * (0.35 + 0.8 * leaf);
    c = col * (sunLight() * clamp(dot(n, sunDir()) * 0.7 + 0.3, 0.0, 1.0) + skyLight() * (0.6 + 0.4 * n.y) + 3.0 * keptLight(p, n));
  }
  // One tree in the way of the fire.
  float H = TREE.y, foot = ground(TREE.xz), best = d, wood; vec3 o = ro - vec3(TREE.x, foot - 0.1, TREE.z), top = vec3(0.5, H * 0.52, 0.2);
  keptBranch(o, rd, vec3(0), top, 0.25, best, n); keptBranch(o, rd, top, vec3(1.9, H * 0.8, 1.2), 0.13, best, n); keptBranch(o, rd, top, vec3(-0.9, H * 0.84, -1.3), 0.12, best, n);
  wood = best;
  keptClump(o, rd, vec4(1.9, H * 0.80, 1.2, 1.9), 1.0, best, n); keptClump(o, rd, vec4(-0.9, H * 0.86, -1.3, 1.9), 1.0, best, n); keptClump(o, rd, vec4(0.6, H * 0.95, 0.2, 1.7), 1.0, best, n);
  float up = 7.0 * smoothstep(-4.0, 5.0, burnt(TREE.xz)) + 0.3;   // how far the fire has climbed
  if (best < d) {
    vec3 p = ro + rd * best; n = normalize(n); float h = p.y - foot, g = n1(p * vec3(7.0, 1.6, 7.0));
    vec3 col = best < wood ? vec3(0.16, 0.19, 0.08) * (0.6 + 0.9 * n1(p * 6.0)) : mix(vec3(0.025), mix(vec3(0.27, 0.20, 0.15), vec3(0.52, 0.43, 0.34), g), smoothstep(-1.4, 0.4, h - up + g));
    c = col * (sunLight() * clamp(dot(n, sunDir()) * 0.8 + 0.2, 0.0, 1.0) + skyLight() * (0.6 + 0.4 * n.y) + 3.0 * keptLight(p, n)); d = best;
  }
  // The three kinds of flame, in one march.
  float t = 4.0 + 0.2 * hash1(pixel), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 48; i++) {
    if (t > min(d, 70.0) || T < 0.03) break;
    vec3 p = ro + rd * t; float h = max(p.y - ground(p.xz), 0.0), x = p.x - frontX(p.z);
    // grass: thin and low
    float hg = 0.9 + 1.1 * n1(vec3(p.z * 0.9, uTime * 1.6, 3.0)), s = (x - 0.45 * h) * 3.2, size = 2.0, tall = hg * frontMask(p.z), away = max(abs(x - 0.45 * h) - 0.6, h - 2.4);
    // shrubs: thick and round
    vec2 b = shrub(floor(p.z / 2.9)); float on = burning(b, 7.0), r = length(p.xz - b - vec2(0.22 * h, 0.0)), as = max(r - 1.25, h - 6.3);
    if (on > 0.02) { away = min(away, as); if (as < 0.0 && (h > hg || r < 1.0)) { s = r * 1.55; size = 1.25; tall = 5.0 * on; } }
    // bark: thin tongues close to the trunk
    vec2 v = p.xz - TREE.xz - vec2(0.09, 0.035) * h; float q = length(v), ab = max(q - 0.62, h - up - 1.6);
    if (up > 0.5) { away = min(away, ab); if (ab < 0.0 && h > 0.8) { s = max(q - 0.25, 0.0) * 4.6; size = 1.9; tall = up + 1.4; } }
    float dt = 0.10 + 0.008 * t;
    if (away > 0.0) dt = max(away * 0.75, 0.16);
    else { float heat, g = keptGas(s, h * size, p.z * size, max(tall * size, 0.05), heat), a = 1.0 - exp(-g * 3.2 * size * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    t += dt;
  }
  c = c * T + L;
  vec4 f = keptSmoke(ro, rd, d, 24); f *= 0.3; c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(keptEmbers(c, ro, rd, d)), 1.0);
}
