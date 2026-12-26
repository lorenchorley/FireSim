// The land of the third page: about 6 x 6 km, a plateau with sandstone cliffs, a wide valley, a narrow gully. Used after scene.glsl
// and kept.glsl. Heights, slopes, forest and the fire's times are in two textures (land.mjs), so there is little to prepare.
// Metres; x to the right, y up, -z the far side of the valley. All colours are linear light. See SCENE.md, "The third page".
uniform highp sampler2D uLand;  // height / 1000, slope to x, slope to z, forest
uniform highp sampler2D uBurn;  // time the fire comes, how fast it runs there, damp, cliff
float gFireTime = 45.0;         // which part of the fire's day the 12 s show: 45 the valley, 97 the gully, 0 nothing burnt yet, 200 all over
float gFlame = 1.0;             // height of the flames
vec3  gEye = vec3(0);           // set by landCamera
vec3  gPlume = vec3(2900.0, 230.0, 3020.0); // foot of the plume
const vec3 LAND_SUN = vec3(-0.7605, 0.4056, 0.5070), LAND_LIGHT = vec3(3.3, 2.75, 2.1), LAND_WIND = vec3(5.0, 0.0, -2.0);

void landCamera(in vec2 pixel, out vec3 ro, out vec3 rd) { // uView 5 far, 6 above, 7 gully
  float a = uTime * PI / 6.0; vec3 at; ro = vec3(3950.0, 690.0, 4420.0); at = vec3(3010.0, 330.0, 2700.0);
  if (uView == 6) { ro = vec3(3680.0, 1080.0, 4080.0); at = vec3(2900.0, 200.0, 3080.0); }
  if (uView == 7) { ro = vec3(3450.0, 640.0, 2620.0); at = vec3(3270.0, 440.0, 1600.0); }
  ro += (uView == 6 ? 45.0 : 8.0) * vec3(sin(a), 0.25 * cos(a), 0.4 * cos(a)); gEye = ro;
  vec3 w = normalize(at - ro), u = normalize(cross(w, vec3(0, 1, 0))), v = cross(u, w); vec2 q = (2.0 * pixel - uRes) / uRes.y; rd = normalize(q.x * u + q.y * v + 1.6 * w);
}
vec4 landRead(vec2 xz) { return textureLod(uLand, xz / 6400.0, max(0.0, log2(length(xz - gEye.xz) / 2200.0))); }
float landHeight(vec2 xz) { return landRead(xz).r * 1000.0; }                                  // the ground, without the trees
vec3 landNormal(vec2 xz) { vec4 l = landRead(xz); return normalize(vec3(-l.g, 1.0, -l.b)); }
float landForest(vec2 xz) { return landRead(xz).a; }
float landDamp(vec2 xz) { return textureLod(uBurn, xz / 6400.0, 0.0).b; }                       // 1 in creeks and gullies
float landSpeed(vec2 xz) { return textureLod(uBurn, xz / 6400.0, 0.0).g; }                      // 0 slow and low, 1 fast and high
float landArrival(vec2 xz) {                                                                    // seconds since the front passed, below 0 before
  if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -400.0;
  float t = loopT(), go = t < 10.5 ? t : 10.5 * (1.0 - smoothstep(10.5, 12.0, t)); vec3 q = vec3(xz * 0.022, 1.0);
  return gFireTime + go - textureLod(uBurn, xz / 6400.0, 0.0).r + 2.4 * (n1(q) - 0.5) + 1.2 * (n1(q * 3.1) - 0.5);
}
float landTop(vec2 xz) { vec4 l = landRead(xz); return l.r * 1000.0 + l.a * (8.0 + 20.0 * n1(vec3(xz * 0.085, 7.0))); } // with the trees
float landTrace(vec3 ro, vec3 rd) { // distance to ground or trees, or -1
  float t = 5.0, last = 0.0, h = 1.0, was = 1.0;
  for (int i = 0; i < 48; i++) {
    vec3 p = ro + rd * t; h = p.y - landTop(p.xz); if (h < 0.0 || t > (rd.y > -0.012 ? 9000.0 : 16000.0) || (rd.y > 0.0 && p.y > 800.0)) break;
    last = t; was = h; t += max(0.62 * h, 0.011 * t);
  }
  if (h > 0.02 * t) return rd.y < 0.0 ? t : -1.0;
  return h < 0.0 ? mix(last, t, was / (was - h)) : t;
}
float landShadow(vec3 p, vec3 sun) { // 1 in the sun, 0 in the shadow of a cliff or a ridge
  float t = 30.0, s = 1.0; for (int i = 0; i < 12; i++) { vec3 q = p + sun * t; s = min(s, (q.y - landHeight(q.xz)) / (0.05 * t) + 0.3); t *= 1.42; } return clamp(s, 0.0, 1.0);
}
vec3 landSky(vec3 rd, vec3 sun) {
  float y = max(rd.y, 0.0), s = max(dot(rd, sun), 0.0), low = 1.0 - smoothstep(0.02, 0.35, sun.y), k = 1.0 - exp(-4.5 * y);
  vec3 c = mix(mix(vec3(0.60, 0.68, 0.78), vec3(1.0, 0.52, 0.24), low), mix(vec3(0.09, 0.22, 0.50), vec3(0.13, 0.17, 0.33), low), k);
  c += mix(vec3(0.5, 0.42, 0.3), vec3(1.0, 0.42, 0.13), low) * (0.4 * pow(s, 5.0) + 0.6 * pow(s, 40.0)) + vec3(12.0, 9.0, 5.0) * smoothstep(0.9994, 0.9998, s);
  return mix(c, vec3(0.008, 0.012, 0.028) + 0.02 * exp(-6.0 * y) + 0.6 * step(0.9978, hash1(floor(rd * 170.0))) * smoothstep(0.05, 0.3, y), gNight);
}
vec3 landHaze(vec3 c, float d, vec3 rd, vec3 sun) { vec3 h = landSky(normalize(vec3(rd.x, 0.02, rd.z)), sun); return mix(c, h * mix(vec3(0.62, 0.80, 1.0), vec3(1.0), clamp(d / 14000.0, 0.0, 1.0)), 1.0 - exp(-d / 10500.0)); }
vec3 landFlameColour(float k) { return vec3(2.6, 0.95, 0.20) * pow(vec3(k), vec3(1.0, 1.9, 3.2)); } // 0 dark red, 1 yellow
vec3 landLit(vec3 col, vec3 p, vec3 n, vec3 sun, vec3 sunColour) { return col * (sunColour * max(dot(n, sun), 0.0) * landShadow(p + 4.0 * n, sun) + mix(vec3(0.26, 0.34, 0.50), vec3(0.008, 0.012, 0.024), gNight) * (0.5 + 0.5 * n.y)); }
vec3 landShade(vec3 p, vec3 n, vec3 sun, vec3 sunColour) { // trees, grass, rock in layers, what has burnt, haze
  vec4 l = landRead(p.xz); vec3 to = p - gEye; float d = length(to), near = 1.0 / (1.0 + pow(d / 2600.0, 2.0)), wet = landDamp(p.xz), a = landArrival(p.xz), hard = landSpeed(p.xz);
  float big = n4(vec3(p.xz * 0.011, 5.0)), small = n1(vec3(p.xz * 0.21, p.y * 0.2)), close = 1.0 / (1.0 + pow(d / 420.0, 4.0)), size = mix(0.105, 0.30, step(d, 420.0) * smoothstep(0.0, 0.2, close));
  vec3 q = vec3(p.xz * size + 0.75 * (vec2(small, n1(vec3(p.xz * 0.17, 9.0))) - 0.5), 2.0); float leaves = n1(vec3(p.xz * 0.75, 4.0)), one = cells(q); // a crown, its lit side, and its leaves
  vec2 side = vec2(cells(q + vec3(0.22, 0, 0)), cells(q + vec3(0, 0.22, 0))) - one; float crown = mix(0.45, clamp(0.80 * one + 0.45 * (leaves - 0.35), 0.0, 1.0), near), rock = smoothstep(0.75, 1.3, length(l.gb));
  vec3 tree = mix(mix(vec3(0.075, 0.095, 0.045), vec3(0.135, 0.135, 0.065), big), vec3(0.030, 0.070, 0.026), 0.8 * wet), grass = mix(vec3(0.34, 0.28, 0.13), vec3(0.20, 0.21, 0.09), big);
  float cover = smoothstep(0.15, 0.5, l.a + 0.35 * (small - 0.5)); vec3 col = mix(grass * (0.75 + 0.5 * small), tree * (0.30 + 1.5 * crown) * (0.7 + 0.6 * small), cover);
  float lay = p.y * 0.075 + 1.2 * n1(vec3(p.xz * 0.006, 3.0)), bed = hash1(vec2(floor(lay), 7.0)), streak = n4(vec3(p.xz * 0.05, p.y * 0.012));
  vec3 stone = mix(mix(vec3(0.58, 0.33, 0.16), vec3(0.62, 0.50, 0.36), bed), vec3(0.24, 0.21, 0.19), smoothstep(0.50, 0.68, streak)) * (0.6 + 0.7 * small) * (1.0 - 0.45 * smoothstep(0.80, 0.97, fract(lay)));
  float black = smoothstep(0.0, 1.5, a) * (1.0 - 0.75 * rock), kill = smoothstep(0.10, 0.45, hard + 0.4 * (big - 0.5));
  vec3 burnt = mix(mix(vec3(0.16, 0.085, 0.035), tree, 0.25) * (0.3 + 1.3 * crown), mix(vec3(0.020, 0.018, 0.017), vec3(0.15, 0.145, 0.14), smoothstep(0.55, 0.75, big) * small), kill); // brown crowns, or black with pale ash
  col = mix(mix(col, burnt, black), stone, rock); n = normalize(n + (1.0 - rock) * cover * near * vec3(-side.x, 0.15 * one, -side.y) * 3.2);
  vec3 c = landLit(col, p, n, sun, sunColour), glow = vec3(1.0, 0.30, 0.05) * (0.3 + hard);
  c += gGlow * (0.10 + col) * glow * mix(0.9, 2.2, gNight) * (a < 0.0 ? exp(a * 0.9) : exp(-a * 0.7));                                            // light of the front
  c += gGlow * vec3(2.2, 0.42, 0.04) * smoothstep(0.62, 0.85, small) * smoothstep(0.4, 1.5, a) * exp(-max(a, 0.0) * 0.22) * (1.0 - rock) * 0.6;      // still glowing
  return landHaze(c, d, to / d, sun);
}
// Flames seen from far. Colour multiplied by its cover, and the cover. depth: distance to the ground, or a large number.
vec4 landFire(vec3 ro, vec3 rd, float depth) {
  float far = min(depth, 9000.0), dt = 11.0, t = max(far - 15.5 * dt + dt * (keptJitter() - 0.5), 1.0), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 16; i++) {
    vec3 p = ro + rd * t; vec4 g = landRead(p.xz); float h = p.y - g.r * 1000.0, a = landArrival(p.xz - LAND_WIND.xz * 0.05 * h);
    if (a > -0.2 && a < 1.6 && h < 90.0) {
      vec4 b = textureLod(uBurn, p.xz / 6400.0, 0.0); float s = b.g * (1.0 - 0.8 * b.a), H = (10.0 + 46.0 * min(s, 0.8) + 14.0 * g.a) * (1.0 - 0.6 * smoothstep(0.50, 0.57, g.r)) * gFlame * (0.35 + 1.3 * n1(vec3(p.xz * 0.045, uTime * 1.3))), u = max(h, 0.0) / H, n = 0.55 * n4(vec3(p.xz * 0.055, h * 0.045 - uTime * 1.5)) + 0.45 * n4(vec3(p.xz * 0.19, h * 0.11 - uTime * 2.6)), end = 1.7 - 1.0 * s;
      float k = clamp((1.0 - u + 3.4 * (n - 0.5)) * smoothstep(-0.2, 0.15, a) * (1.0 - smoothstep(0.3 * end, end, a)) * 1.6 * (1.0 - smoothstep(0.80, 0.97, b.g)) * (1.0 - 0.92 * smoothstep(0.1, 0.5, b.a)) * (1.0 - smoothstep(0.7, 1.4, length(g.gb))), 0.0, 1.0), c = 1.0 - exp(-k * 1.5);
      L += T * c * landFlameColour(clamp(k * (1.05 - 0.60 * u) + 1.3 * (n - 0.5), 0.05, 1.0)); T *= 1.0 - c;
    }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
float landPlume(vec3 p, vec3 wind, float spread) { // one bent column without billows, 0 to 1
  vec3 q = p - gPlume; float h = max(q.y, 0.0), U = length(wind.xz) + 0.01, off = U * h * (0.10 + 0.00012 * h), R = spread * (130.0 + 0.20 * (h + 0.6 * off)), bend = U * (0.10 + 0.00024 * h); vec2 w = wind.xz / U;
  vec2 d = vec2((dot(q.xz, w) - off) / sqrt(1.0 + bend * bend), 0.75 * dot(q.xz, vec2(-w.y, w.x))) / R; return exp(-dot(d, d)) * smoothstep(-40.0, 90.0, q.y) * (1.0 - smoothstep(1200.0, 1900.0, h));
}
float landPuff(vec3 p, float shape, vec3 wind) { vec3 q = p - wind * uTime * 6.0 - vec3(0, 42.0 * uTime, 0); return smoothstep(0.0, 0.42, shape * 1.05 - (1.0 - clamp((0.72 * n4(q * 0.0042) + 0.28 * n4(q * 0.0150 + 3.0) - 0.30) / 0.40, 0.0, 1.0)) * 0.88); }
// wind: metres per second (5 leans, 15 lies flat). spread: 1 normal width. Set gPlume to move its foot.
vec4 landSmoke(vec3 ro, vec3 rd, float depth, vec3 wind, float spread, int steps) {
  vec3 a = gPlume - vec3(700.0 * spread, 60.0, 700.0 * spread), b = gPlume + vec3(700.0 * spread, 1700.0, 700.0 * spread), run = vec3(wind.x, 0.0, wind.z) * 420.0; a += min(run, 0.0); b += max(run, 0.0);
  vec3 lo = (a - ro) / rd, hi = (b - ro) / rd, mn = min(lo, hi), mx = max(lo, hi), L = vec3(0), sun = LAND_SUN;
  float t = max(max(mn.x, mn.y), max(mn.z, 1.0)), t1 = min(min(mx.x, mx.y), min(mx.z, depth)), dt = (t1 - t) / float(steps), T = 1.0; t += dt * keptJitter(); if (dt <= 0.0) return vec4(0);
  for (int i = 0; i < 48; i++) {
    if (i >= steps || T < 0.02) break;
    vec3 p = ro + rd * t; float shape = landPlume(p, wind, spread);
    if (shape > 0.03) {
      float d = landPuff(p, shape, wind);
      if (d > 0.01) {
        vec3 q = p + sun * 75.0, r = p + sun * 260.0; float h = p.y - gPlume.y, shade = 2.6 * landPuff(q, landPlume(q, wind, spread), wind) + 5.0 * landPlume(r, wind, spread), soot = exp(-max(h, 0.0) / 420.0), k = 1.0 - exp(-d * dt * 0.012);
        vec3 l = mix(LAND_LIGHT, vec3(0.03, 0.04, 0.07), gNight) * (0.80 * exp(-0.60 * shade) + 0.10 * exp(-0.12 * shade)) + mix(vec3(0.26, 0.34, 0.50), vec3(0.008, 0.012, 0.024), gNight) * (0.35 + 0.5 * smoothstep(0.0, 900.0, h));
        l += vec3(2.6, 0.62, 0.09) * exp(-max(h, 0.0) / mix(75.0, 190.0, gNight)); L += T * k * mix(vec3(0.90, 0.89, 0.87), vec3(0.28, 0.24, 0.21), soot) * l; T *= 1.0 - k;
      }
    }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
vec3 landBase(vec3 ro, vec3 rd, vec3 sun, vec3 sunColour, out float depth) { // ground or sky; depth 100000 for the sky
  float t = landTrace(ro, rd); depth = t > 0.0 ? t : 1e5; if (t < 0.0) return landSky(rd, sun); vec3 p = ro + rd * t, c = landShade(p, landNormal(p.xz), sun, sunColour);
  return t < 2600.0 ? c : mix(c, landSky(rd, sun), smoothstep(2600.0, 4600.0, t) * smoothstep(-0.010, 0.004, rd.y)); // no broken dashes along the horizon
}
vec3 land(vec2 pixel) {
  if (uView == 7) { if (gFireTime == 45.0) gFireTime = 97.0; gPlume = vec3(3280.0, 480.0, 1500.0); }
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 c = landBase(ro, rd, LAND_SUN, mix(LAND_LIGHT, vec3(0.04, 0.055, 0.10), gNight), d);
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb; f = landSmoke(ro, rd, d, LAND_WIND, 1.0, 40); return c * (1.0 - f.a) + f.rgb;
}
