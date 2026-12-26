// The look the owner kept from the first page (G4 flames, G5 light, G9 smoke, G12 embers, G16 burnt ground, G17 rock,
// G19 sky, G20 camera) in a cheap form: the background of the second page. Used after scene.glsl, whose noise() and fbm()
// then read uNoise too. No loop inside a loop. All colours are linear light. See SCENE.md, "The second page".
uniform highp sampler3D uNoise;
float gGlow = 1.0;            // strength of the fire's light on ground and trees (keptLight)
float gAsh = 1.0;             // 1 white ash and glowing cracks on burnt ground, 0 plain black

float n1(vec3 p) { vec3 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return textureLod(uNoise, (i + f + 0.5) / 64.0, 0.0).r; }
vec2 n2(vec3 p) { vec3 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return textureLod(uNoise, (i + f + 0.5) / 64.0, 0.0).ra; } // two at once
float n4(vec3 p) { return textureLod(uNoise, p / 8.0, 0.0).g; }
float cells(vec3 p) { return textureLod(uNoise, p / 8.0, 0.0).b; } // 0 on the edges between cells

float keptJitter() { return 0.3 + 0.4 * fract(fract(52.9829 * fract(dot(gl_FragCoord.xy, vec2(0.06711, 0.00584)))) + 0.35 * hash1(gl_FragCoord.xy)); } // 0 to 1, for the start of a march

vec3 keptSky(vec3 rd) {
  vec3 sun = sunDir(); float y = max(rd.y, 0.0), s = max(dot(rd, sun), 0.0), low = 1.0 - smoothstep(0.02, 0.30, sun.y);
  vec3 day = mix(mix(vec3(0.62, 0.62, 0.60), vec3(0.95, 0.45, 0.16), low), mix(vec3(0.075, 0.19, 0.42), vec3(0.10, 0.13, 0.24), low), 1.0 - exp(-4.2 * y));
  day += mix(vec3(0.9, 0.66, 0.42), vec3(1.0, 0.40, 0.12), low) * (0.35 * pow(s, 4.0) + 0.5 * pow(s, 24.0) + 0.9 * pow(s, 160.0)) + gSunTint * vec3(14.0, 10.0, 5.5) * smoothstep(0.9994, 0.9998, s);
  if (gNight <= 0.0) return day;
  vec3 c = floor(rd * 170.0), night = mix(vec3(0.03, 0.035, 0.06), vec3(0.005, 0.008, 0.02), 1.0 - exp(-3.0 * y));
  night += 0.7 * step(0.9975, hash1(c)) * smoothstep(0.05, 0.3, y) * (1.0 - smoothstep(0.2, 0.5, length(fract(rd * 170.0) - 0.5)));
  return mix(day, night, gNight);
}
float keptTrace(vec3 ro, vec3 rd) { // distance to the ground, or -1
  float t = 0.05, last = 0.0, h = 1.0, was = 1.0;
  for (int i = 0; i < 48; i++) {
    vec3 p = ro + rd * t; h = p.y - ground(p.xz);
    if (h < 0.0015 * t || t > 240.0 || (rd.y > 0.0 && p.y > 26.0)) break;
    last = t; was = h; t += max(0.6 * h, 0.014 * t);
  }
  if (h > 0.02 * t + 0.1) return -1.0;
  return h < 0.0 ? mix(last, t, was / (was - h)) : t;
}
// Light of the fire on a point with normal n.
vec3 keptLight(vec3 p, vec3 n) {
  float z = clamp(p.z, -40.0, 9.0), H = flameHeight(z); vec3 d = vec3(frontX(z) + 0.8, 0.0, z); d.y = ground(d.xz) + 0.5 * H; d -= p;
  float r = length(d), l = (0.25 + 0.75 * max(dot(n, d / max(r, 0.1)), 0.0)) * H * 5.0 / (r * (6.0 + 0.6 * r) + 14.0);
  return vec3(1.0, 0.36, 0.08) * l * (0.8 + 0.4 * n1(vec3(z * 0.12, uTime * 1.1, 3.0))) * gGlow * mix(0.55, 1.0, gNight);
}

// ---- trees without a loop inside the loop
void keptClump(vec3 o, vec3 rd, vec4 c, float leaf, inout float best, inout vec3 n) {
  vec3 s = vec3(1.0, 1.45, 1.0) / c.w, q = (o - c.xyz) * s, d = rd * s;
  float A = dot(d, d), B = dot(q, d), e = dot(q, q) - B * B / A;
  if (e < 1.2) {
    float t = (-B - sqrt((1.2 - e) * A)) / A; vec3 p = o + rd * t;
    float r = 0.95 * n1(p * 1.7 + c.w * 9.0) + 0.65 * n1(p * 5.3);
    if (t > 0.0 && t < best && e < (1.42 - 0.95 * r) * leaf) { best = t + 0.35 * r; n = (q + d * t) * vec3(1.0, 1.3, 1.0) + 1.1 * (vec3(n2(p * 3.1), r * 0.65) - 0.5); }
  }
}
void keptBranch(vec3 o, vec3 rd, vec3 a, vec3 b, float r, inout float best, inout vec3 n) { float t = capsule(o, rd, a, b, r); if (t > 0.0 && t < best) { best = t; vec3 q = o + rd * t - a, d = normalize(b - a); n = q - d * dot(q, d); } }
// As traceTrees(), with the normal. gTreeLean, gSway and gLeaf work here too.
vec4 keptTrees(vec3 ro, vec3 rd, float far, out vec3 n) {
  n = vec3(0, 1, 0); vec4 hit = vec4(-1.0);
  vec2 c = floor(ro.xz / CELL), s = sign(rd.xz + 1e-6), inv = 1.0 / max(abs(rd.xz), vec2(1e-5));
  vec2 next = vec2(s.x > 0.0 ? (c.x + 1.0) * CELL - ro.x : ro.x - c.x * CELL, s.y > 0.0 ? (c.y + 1.0) * CELL - ro.z : ro.z - c.y * CELL) * inv; float t = 0.0;
  for (int i = 0; i < 24; i++) {
    vec2 base; float H;
    if (treeAt(c, base, H)) {
      vec2 q = ro.xz - base; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz), R = 0.36 * H;
      if (B * B - A * (dot(q, q) - R * R) > 0.0) {
        vec3 o = ro - vec3(base.x, ground(base) - 0.15, base.y); float best = far, r = H * 0.017, leaf = gLeaf * (1.0 - 0.55 * smoothstep(5.0, 16.0, burnt(base)));
        vec4 k0 = treeClump(c, H, 0), k1 = treeClump(c, H, 1), k2 = treeClump(c, H, 2), k3 = treeClump(c, H, 3), k4 = treeClump(c, H, 4); vec3 fork = vec3(k0.x * 0.3, H * 0.42, k0.z * 0.3);
        keptBranch(o, rd, vec3(0), fork, r * 1.25, best, n); keptBranch(o, rd, fork, k0.xyz, r * 0.8, best, n);
        keptBranch(o, rd, fork, k1.xyz, r * 0.5, best, n); keptBranch(o, rd, fork, k2.xyz, r * 0.5, best, n); keptBranch(o, rd, fork, k3.xyz, r * 0.5, best, n); keptBranch(o, rd, fork, k4.xyz, r * 0.5, best, n);
        float wood = best;
        keptClump(o, rd, k0, leaf, best, n); keptClump(o, rd, k1, leaf, best, n); keptClump(o, rd, k2, leaf, best, n); keptClump(o, rd, k3, leaf, best, n); keptClump(o, rd, k4, leaf, best, n);
        if (best < far) { hit = vec4(best, best < wood ? 1.0 : 0.0, treeId(c), clamp((o.y + rd.y * best) / H, 0.0, 1.0)); break; }
      }
    }
    if (next.x < next.y) { t = next.x; next.x += CELL * inv.x; c.x += s.x; } else { t = next.y; next.y += CELL * inv.y; c.y += s.y; }
    if (t > far || t > 230.0) break;
  }
  n = normalize(n + 1e-4); return hit;
}
vec3 keptShadeTree(vec3 p, vec4 hit, vec3 n) {
  vec2 cell = treeCell(hit.z), base; float H; treeAt(cell, base, H); float t = burnt(base), g = n1(p * vec3(6.0, 2.5, 6.0)), leaf = step(0.5, hit.y); vec3 col;
  if (leaf > 0.5) col = mix(mix(vec3(0.13, 0.17, 0.07), vec3(0.21, 0.22, 0.10), hash1(cell + 4.0)) * (0.6 + 0.9 * g), vec3(0.05, 0.036, 0.028), smoothstep(1.0, 9.0, t));
  else col = mix(mix(vec3(0.50, 0.42, 0.34), vec3(0.27, 0.20, 0.15), smoothstep(0.35, 0.7, g)), vec3(0.026) * (0.6 + g), smoothstep(0.0, 4.0, t) * (1.0 - 0.6 * smoothstep(0.3, 0.8, hit.w)));
  float w = 0.1 + 0.25 * leaf, sun = clamp((dot(n, sunDir()) + w) / (1.0 + w), 0.0, 1.0);
  vec3 c = col * (sunLight() * sun + skyLight() * (0.6 + 0.4 * n.y) + 3.0 * keptLight(p, n));
  return c + vec3(2.2, 0.42, 0.04) * (1.0 - leaf) * smoothstep(0.62, 0.85, g) * smoothstep(1.0, 4.0, t) * (1.0 - smoothstep(12.0, 30.0, t)) * (1.0 - hit.w) * gAsh;
}
// Ground: dry grass, layered rock on the step, and after the front black soil, pale ash and glowing cracks.
vec3 keptShadeGround(vec3 p, float d) {
  vec3 n = groundNormal(p.xz); float a = noise2(p.xz * 0.35), b = n1(p * 2.3), f = n4(p * vec3(2.6, 0.6, 1.7)), g = n1(vec3(p.x * 13.0, 3.0, p.z * 9.0)), near = 1.0 - smoothstep(14.0, 60.0, d);
  float rock = smoothstep(0.87, 0.70, n.y), t = burnt(p.xz) + 1.6 * (b - 0.5), old = smoothstep(0.0, 2.2, t);
  vec3 col = mix(vec3(0.44, 0.33, 0.15), vec3(0.25, 0.25, 0.10), smoothstep(0.35, 0.75, a * 0.7 + b * 0.3)) * (0.45 + 0.75 * f + 0.45 * near * (g - 0.35));
  float s = p.y * 2.6 + 0.8 * noise2(vec2(p.z * 0.35, 2.0)), lay = fract(s), hard = hash1(vec2(floor(s), 3.0)), cr = 1.0 - smoothstep(0.0, 0.05, abs(n1(vec3(p.z * 1.1, p.y * 0.3, 4.0)) - 0.5));
  vec3 stone = mix(vec3(0.50, 0.31, 0.19), vec3(0.38, 0.33, 0.28), hard) * (0.45 + 0.9 * n4(p * vec3(1.4, 3.0, 1.4))) * (1.0 - (0.2 + 0.35 * f) * smoothstep(0.70, 0.95, lay) * smoothstep(1.0, 0.95, lay)) * (1.0 - 0.6 * cr);
  col = mix(col, stone, rock); n = normalize(n + rock * vec3(0.0, 0.7 * (0.5 - lay), 0.5 * (b - 0.5)));
  float white = smoothstep(0.60, 0.80, 0.6 * a + 0.5 * f) * gAsh;
  col = mix(col, mix(vec3(0.020, 0.018, 0.018) + 0.05 * f, vec3(0.19, 0.185, 0.175) * (0.6 + 0.7 * g), white), old * (1.0 - 0.6 * rock));
  float hot = (1.0 - smoothstep(0.05, 0.28, cells(p * 1.9))) * smoothstep(0.45, 0.7, noise2(p.xz * 0.9 + 4.0)) * (1.0 - smoothstep(6.0, 34.0, t)) + smoothstep(0.50, 0.72, f) * (1.0 - smoothstep(2.0, 11.0, t));
  float sun = max(dot(n, sunDir()), 0.0) * treeShadow(p + vec3(0, 0.05, 0));
  return col * (sunLight() * sun + skyLight() * (0.55 + 0.45 * n.y) + 3.0 * keptLight(p, n)) + vec3(3.2, 0.60, 0.05) * hot * old * (1.0 - rock) * (0.5 + 0.5 * g) * (0.75 + 0.25 * sin(uTime * 1.1 + 6.0 * a)) * max(gAsh, 0.25);
}
// Everything that does not burn: the point is on a tree if hit.x > 0, on the ground if depth < 900, else in the sky.
vec3 keptBase(vec3 ro, vec3 rd, out float depth) {
  float t = keptTrace(ro, rd); vec3 n; depth = t > 0.0 ? t : 1000.0;
  vec4 h = keptTrees(ro, rd, t > 0.0 ? t : 230.0, n);
  if (h.x > 0.0) { depth = h.x; return haze(keptShadeTree(ro + rd * h.x, h, n), h.x, rd); }
  if (t > 0.0) return haze(keptShadeGround(ro + rd * t, t), t, rd);
  return farHills(rd, keptSky(rd));
}

// ---- fire: hot gas between the ray's steps; colour multiplied by its cover, and the cover
vec3 keptHeat(float k) { return vec3(2.1, 0.92, 0.26) * pow(vec3(k), vec3(1.5, 2.7, 4.6)); }   // 0 dull red, 1 yellow white
float keptLean(float h) { return 0.16 * h + 0.035 * h * h; }
// Gas at s metres before the middle of the flame sheet, h above the ground, place z along it, in a flame H high.
float keptGas(float s, float h, float z, float H, out float heat) {
  float u = h / H; vec3 q = vec3(s, h * 0.42 - uTime * 2.6, z);
  float slow = n1(vec3(q.x * 0.3, h * 0.06 - uTime * 1.4, q.z * 0.34)); q.xz += (n2(q * vec3(0.7, 0.8, 0.7) + 17.0) - 0.5) * (0.6 + 2.6 * min(u, 1.0));
  float fold = 1.0 - abs(1.24 * n4(q * vec3(0.85, 0.75, 0.85)) + 0.76 * n4(q.zyx * vec3(2.3, 1.7, 2.3) + 5.0) - 1.0) * 3.5, wide = mix(1.9, 0.7, clamp(u, 0.0, 1.0));
  float room = 1.0 - s * s / (wide * wide) - smoothstep(0.15, 1.15, u + 1.7 * (0.5 - slow)) * 1.7;
  float g = clamp(fold + room * 0.7 - 0.70 + 0.25 * (1.0 - smoothstep(0.0, 0.3, u)), 0.0, 1.0) * (1.0 - smoothstep(0.80, 1.30, u)); g = max(g - 0.22 * u * u, 0.0);
  heat = clamp(0.10 + 0.92 * g + 0.34 * (1.0 - u) * (1.0 - u) - 0.12 * u, 0.0, 1.15); return g;
}
vec4 keptFire(vec3 ro, vec3 rd, float depth, int steps) {
  float t = 0.5 + 0.3 * keptJitter(), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 48; i++) {
    if (i >= steps || t > min(depth, 200.0) || T < 0.03) break;
    vec3 p = ro + rd * t; float h = max(p.y - ground(p.xz), 0.0), s = p.x - frontX(p.z) - keptLean(h), H = max(flameHeight(p.z) * 1.1, 0.05), away = max(abs(s) - 2.0, 0.6 * (h - 1.3 * H)), dt = 0.27 + 0.004 * t;
    if (away > 0.0) dt = max(away * 0.75, 0.3);
    else { float heat, g = keptGas(s, h, p.z, H, heat), a = 1.0 - exp(-g * 4.0 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}

// ---- smoke: density, then light from the sun, the sky and the fire below
float keptPlume(vec3 p) { // smooth shape, no billows, 0 to 1
  float fx = frontX(p.z), h = p.y - ground(vec2(fx, p.z)), side = abs(p.z + 14.0), d = (p.x - fx - smokeLean(h)) / (2.6 + 0.26 * max(h, 0.0));
  return exp(-d * d) * (1.0 - smoothstep(15.0 + 0.1 * h, 28.0 + 0.2 * h, side)) * smoothstep(0.5, 6.0, h) * (1.0 - smoothstep(55.0, 95.0, h));
}
float keptPuff(vec3 p, float shape) { return smoothstep(0.0, 0.40, shape * 1.05 - (1.0 - clamp((n4(p * 0.115 - vec3(0.50, 0.58, 0.0) * uTime) - 0.28) / 0.44, 0.0, 1.0)) * 0.88); }
vec4 keptSmoke(vec3 ro, vec3 rd, float depth, int steps) {
  vec3 lo = (vec3(-14.0, -8.0, -56.0) - ro) / rd, hi = (vec3(100.0, 75.0, 28.0) - ro) / rd, mn = min(lo, hi), mx = max(lo, hi), sun = sunDir(), L = vec3(0);
  float t0 = max(max(mn.x, mn.y), max(mn.z, 0.5)), t1 = min(min(mx.x, mx.y), min(mx.z, min(depth, 130.0))), dt = (t1 - t0) / float(steps), t = t0 + dt * keptJitter(), T = 1.0, mu = dot(rd, sun);
  float phase = 0.55 + 0.9 * pow(max(mu, 0.0), 6.0) + 0.25 * max(-mu, 0.0);
  if (dt > 0.0) for (int i = 0; i < 48; i++) {
    if (i >= steps || T < 0.02) break;
    vec3 p = ro + rd * t; float shape = keptPlume(p);
    if (shape > 0.03) {
      float d = keptPuff(p, shape);
      if (d > 0.01) {
        float up = p.y - ground(p.xz), soot = exp(-max(up - 3.0, 0.0) / 19.0); vec3 q = p + sun * 2.6, r = p + sun * 8.0;
        float shade = keptPuff(q, shape) * 3.5 + keptPlume(r) * keptPuff(r, 0.8) * 8.0, a = 1.0 - exp(-d * dt * mix(0.30, 0.42, soot));
        vec3 l = sunLight() * 0.72 * phase * (exp(-shade * 0.55) + 0.16 * exp(-shade * 0.12)) + skyLight() * 0.24 * (0.45 + 0.75 * smoothstep(0.0, 45.0, up));
        l += vec3(3.2, 0.74, 0.10) * exp(-up / mix(4.8, 9.0, gNight) - abs(p.x - frontX(p.z)) / 8.0);
        L += T * a * mix(vec3(0.93, 0.92, 0.90), vec3(0.13, 0.11, 0.10), soot) * l; T *= 1.0 - a;
      }
    }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
vec3 keptEmbers(vec3 c, vec3 ro, vec3 rd, float depth) { // sparks, leaves and strips of bark that cool from yellow to black
  for (int i = 0; i < 40; i++) {
    float k = float(i), seed = hash1(vec2(k, 2.0)), m = mod(k, 7.0), big = m < 4.0 ? 0.0 : m < 6.0 ? 1.0 : 2.0, life = 2.0 + 2.0 * big, u = fract(uTime / life + hash1(vec2(k, 8.0))), age = u * life;
    float z = -14.0 + (hash1(vec2(k, 5.0)) - 0.5) * 38.0, rise = (6.0 + 0.5 * big) * (0.65 + 0.7 * fract(seed * 11.0)), fall = 0.5 + 0.38 * big, sway = min(age, 1.0);
    vec3 a = vec3(frontX(z), 0.0, z); a.y = ground(a.xz) + 3.0 + 4.0 * fract(seed * 5.0);
    a += vec3(5.0 * age + 0.5 * sway * sin(age * 3.1 + seed * 60.0), 1.3 * age + rise * age - fall * age * age + 0.6 * sway * sin(age * 4.3 + seed * 20.0), sway * sin(age * 2.6 + seed * 90.0));
    vec3 to = a - ro; float t = dot(to, rd); if (t < 0.5 || t > depth) continue;
    vec3 v = ro + rd * t - a, dir = normalize(vec3(5.0, 1.3 + rise - 2.0 * fall * age, 0.0)); float size = 0.075 + 0.12 * big, r = max(size, t * 0.6 / uRes.y), thin = size / r, d = length(v);
    float s = clamp(dot(v, -dir), 0.0, 1.1), tail = 1.0 - smoothstep(0.0, r * (1.1 - 0.7 * s), length(v + dir * s)), heat = 1.0 - pow(u, 1.4), show = smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(0.92, 1.0, u)) * thin * smoothstep(2.5, 7.0, t);
    vec3 hot = vec3(2.6, 1.45, 0.65) * smoothstep(vec3(0.02, 0.22, 0.62), vec3(0.55, 1.0, 1.1), vec3(heat));
    c = mix(c, vec3(1.7, 0.42, 0.04) * heat, clamp(exp(-d / (r * 2.6)) * 0.75 * heat * show, 0.0, 0.8));
    c = mix(c, hot, clamp(tail * (1.0 - s / 1.1) * 0.7 * show * (0.35 + heat), 0.0, 1.0));
    c = mix(c, vec3(0.025, 0.02, 0.02) + hot * 1.3, (1.0 - smoothstep(r * 0.6, r * 1.3, d)) * show);
  }
  return c;
}
vec3 keptCamera(vec3 c, vec2 pixel) { // glare round the flames, exposure, darker corners
  vec3 ro, w; camera(uRes * 0.5, ro, w); vec3 u = normalize(cross(w, vec3(0, 1, 0))), v = cross(u, w); vec2 p = (2.0 * pixel - uRes) / uRes.y; float f = uView == 0 ? 2.1 : uView == 1 ? 1.75 : uView == 4 ? 1.7 : 1.6, all = 0.0;
  for (int i = 0; i < 12; i++) {
    float z = -42.0 + 4.9 * float(i), H = flameHeight(z); vec3 e = vec3(frontX(z) - 0.6, 0.0, z); e.y = ground(e.xz) + 0.4 * H; e -= ro; float d = max(dot(e, w), 1.0), s = H / d, b = min(s * s, 0.35) * f * 2.0 * step(1.5, dot(e, w));
    vec2 q = p - f * vec2(dot(e, u), dot(e, v)) / d; all += b; c += b * vec3(1.0, 0.42, 0.12) * 0.085 * mix(1.0, 1.6, gNight) / (0.05 + 0.9 * s + 2.6 * dot(q, q));
  }
  c *= mix(1.08, 0.72, smoothstep(0.15, 0.8, all) * (1.0 - 0.6 * gNight)); return c * (1.0 - 0.22 * dot(p * vec2(0.5, 0.75), p * vec2(0.5, 0.75)));
}
vec3 kept(vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd); vec3 c = keptBase(ro, rd, d);
  vec4 f = keptFire(ro, rd, d, 44); c = c * (1.0 - f.a) + f.rgb; f = keptSmoke(ro, rd, d, 30); c = c * (1.0 - f.a) + f.rgb;
  return keptCamera(keptEmbers(c, ro, rd, d), pixel);
}
