// view: ground
// G13 Ember storm: burning strips of bark, leaves and twigs turn in the wind, hit the ground and bounce; some start a small fire.

const int G13_N = 42;         // large pieces
const int G13_S = 30;         // small sparks behind them
const float G13_LAND = 3.0;   // seconds in the air

float g13Seg(vec3 ro, vec3 rd, vec3 a, vec3 b, out float t, out float s) {   // eye ray to segment
  vec3 u = b - a, w = a - ro;
  float ud = dot(u, rd), wd = dot(w, rd), den = dot(u, u) - ud * ud;
  s = den > 1e-5 ? clamp((ud * wd - dot(w, u)) / den, 0.0, 1.0) : 0.0;
  vec3 q = a + u * s - ro;
  t = dot(q, rd);
  return length(q - rd * t);
}
vec3 g13Heat(float h) {
  return vec3(3.0, 0.0, 0.0) * smoothstep(0.02, 0.55, h) + vec3(0.0, 1.5, 0.0) * smoothstep(0.22, 1.0, h) + vec3(0.0, 0.0, 0.7) * smoothstep(0.65, 1.1, h);
}
// Where piece i comes down: in a fan in front of the eye.
vec2 g13Land(float i) {
  if (i < 2.5) return vec2(11.5, 1.5) + (5.0 + 1.5 * i) * vec2(-0.90, -0.434) + (i < 0.5 ? -1.6 : (i < 1.5 ? 1.9 : -0.2)) * vec2(0.434, -0.90);
  float d = 2.2 + 7.0 * pow(hash1(vec2(i, 21.0)), 1.3), s = (hash1(vec2(i, 22.0)) - 0.5) * 1.5 * d;
  return vec2(11.5, 1.5) + d * vec2(-0.90, -0.434) + s * vec2(0.434, -0.90);
}
bool g13Flier(float i) { return i > 2.5 && mod(i, 2.0) > 0.5; }        // every second piece passes by without landing
vec3 g13Path(float i, vec2 land, vec3 wind, float age) {
  float r = hash1(vec2(i, 23.0)), k = G13_LAND - age;
  vec3 p = vec3(land.x, 0.0, land.y);
  float h;
  if (g13Flier(i)) {
    k = 1.5 - age;
    p.xz -= wind.xz * k * (0.8 + 0.3 * r);
    h = 0.5 + 2.6 * r + 0.16 * k * k + 0.22 * sin(age * 4.2 + i * 3.0);
    p.z += 0.35 * sin(age * 2.9 + i * 5.0);
  } else if (k > 0.0) {                                             // in the air, carried by the wind
    p.xz -= wind.xz * k * (0.75 + 0.15 * r);
    h = (0.55 + 1.2 * r) * k + 0.16 * k * k;
    float sway = min(k, 1.0);
    p.z += 0.45 * sway * sin(age * 3.0 + i * 5.0);
    h += 0.28 * sway * (1.0 + sin(age * 4.1 + i * 3.0));
  } else {                                                   // two bounces, then it lies still
    float g = -k;
    p.xz += wind.xz * 0.26 * (1.0 - exp(-1.7 * g));
    float a = clamp(g / 0.75, 0.0, 1.0), b = clamp((g - 0.75) / 0.45, 0.0, 1.0);
    h = (0.38 + 0.4 * r) * 4.0 * a * (1.0 - a) + 0.12 * 4.0 * b * (1.0 - b);
  }
  p.y = ground(p.xz) + 0.035 + h;
  return p;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  vec3 P = ro + rd * depth;
  bool onGround = depth < 60.0 && abs(P.y - ground(P.xz)) < 0.12;
  c = todayFire(c, ro, rd, depth);

  // Pieces 0 to 2 start a small fire where they lie: they live 12 s, the others 6 s.
  for (int i = 0; i < 3; i++) {
    float fi = float(i), age = fract(uTime / 12.0 + (fi + 0.3) / 3.0) * 12.0;
    vec2 land = g13Land(fi); vec3 q = vec3(land.x, 0.0, land.y); q.y = ground(land);
    vec3 e = g13Path(fi, land, windAt(q + vec3(0.0, 1.5, 0.0)), 6.0);
    float grow = smoothstep(3.4, 7.5, age) * (1.0 - smoothstep(10.6, 12.0, age));
    if (grow < 0.01) continue;
    if (onGround) {
      float n = noise(vec3(P.xz * 9.0, fi)), d = length(P.xz - e.xz);
      float R = 0.10 + 0.42 * grow;
      c *= 1.0 - 0.85 * grow * (1.0 - smoothstep(R * 0.5, R, d + 0.20 * (n - 0.5)));                       // burnt patch
      float ring = exp(-pow((d + 0.22 * (n - 0.5) - R * 0.85) / 0.06, 2.0)), bed = (1.0 - smoothstep(0.0, R, d)) * smoothstep(0.5, 0.8, n);
      c += vec3(2.6, 0.62, 0.06) * grow * (ring * (0.4 + n) + 0.8 * bed);
      c += vec3(0.75, 0.22, 0.04) * grow * exp(-d * d / 0.9) * 0.55;                                       // light on the litter
    }
    // Low flames: a few tongues on an upright picture that turns to the eye.
    vec3 to = e - ro; float t = length(to.xz) / max(length(rd.xz), 0.01);
    if (t < depth + 0.3) {
      vec3 v = ro + rd * t; vec2 side = normalize(vec2(-to.z, to.x));
      float H = 0.95 * grow, x = dot(v.xz - e.xz, side), y = (v.y - e.y + 0.03) / H;
      if (y > 0.0 && y < 1.6) {
        x -= side.x * 0.30 * y * y * H;
        float n = noise(vec3(x * 6.0, y * 2.6 - uTime * 2.3, fi * 7.0)), m = noise(vec3(x * 15.0, y * 5.0 - uTime * 3.6, fi));
        float w = (0.10 + 0.30 * grow) * (1.0 - 0.6 * y), f = 1.0 - smoothstep(0.0, 0.55, abs(x) / w * 0.55 + y * 0.75 - 0.75 * n - 0.25 * m + 0.12);
        c = c * (1.0 - 0.9 * f) + mix(vec3(2.0, 0.30, 0.02), vec3(2.6, 1.15, 0.22), f * (1.0 - 0.5 * y)) * f * 0.85;
      }
    }
  }
  c = todaySmoke(c, ro, rd, depth);

  // Small sparks between the front and the eye.
  for (int i = 0; i < G13_S; i++) {
    float fi = float(i), seed = hash1(vec2(fi, 2.0)), u = fract(uTime / 3.0 + hash1(vec2(fi, 8.0))), age = u * 3.0;
    float z = -14.0 + 32.0 * (hash1(vec2(fi, 5.0)) - 0.4);
    vec3 a = vec3(frontX(z), 0.0, z); a.y = ground(a.xz) + 1.0 + 3.0 * seed;
    vec3 v = windAt(a + vec3(0.0, 2.0, 0.0)) + vec3(0.0, 1.8 - 1.1 * age, 1.2 * sin(age * 3.0 + fi));
    a += windAt(a + vec3(0.0, 2.0, 0.0)) * age + vec3(0.0, 1.8 * age - 0.55 * age * age, 0.4 * (1.0 - cos(age * 3.0 + fi)));
    float t, s, d = g13Seg(ro, rd, a, a - v * 0.045, t, s);
    if (t < 0.6 || t > depth) continue;
    float w = max(0.014, t * 0.65 / uRes.y);
    c += g13Heat(1.05 - 0.75 * u) * smoothstep(0.0, 0.06, u) * (1.0 - smoothstep(0.85, 1.0, u)) * (exp(-d * d / (w * w)) * (1.0 - 0.75 * s) + 0.10 * exp(-d / (w * 4.0)));
  }

  // The large pieces: thin plates that the eye ray crosses.
  float near = depth;
  vec3 plate = vec3(0.0), light = vec3(0.0); float cover = 0.0;
  for (int i = 0; i < G13_N; i++) {
    float fi = float(i), life = i < 3 ? 12.0 : (g13Flier(fi) ? 3.0 : 6.0);
    float age = i < 3 ? fract(uTime / 12.0 + (fi + 0.3) / 3.0) * 12.0 : fract(uTime / life + hash1(vec2(fi, 25.0))) * life;
    vec2 land = g13Land(fi); vec3 q = vec3(land.x, 0.0, land.y); q.y = ground(land);
    vec3 wind = windAt(q + vec3(0.0, 1.5, 0.0)), p = g13Path(fi, land, wind, age);
    float t = dot(p - ro, rd);
    if (t < 0.5) continue;
    float kind = mod(fi, 3.0);                               // 0 bark, 1 leaf, 2 twig
    float L = kind < 0.5 ? 0.42 : (kind < 1.5 ? 0.22 : 0.27), W = kind < 0.5 ? 0.095 : (kind < 1.5 ? 0.068 : 0.016);
    L *= 0.8 + 0.6 * hash1(vec2(fi, 27.0));
    float reach = length(ro + rd * t - p);
    if (reach > L * 5.0) continue;

    float rest = max(age - G13_LAND, 0.0), still = smoothstep(0.7, 1.3, rest);
    float show = smoothstep(0.0, 0.25, age) * (1.0 - smoothstep(life - (life < 4.0 ? 0.3 : 0.8), life, age));
    float heat = clamp(1.05 - 0.14 * age, 0.0, 1.0) * (0.88 + 0.12 * sin(uTime * 4.0 + fi * 9.0));
    if (i < 3) heat = max(heat, 0.45);
    float spin = (min(age, G13_LAND) + 0.6 * (1.0 - exp(-2.0 * rest))) * (2.2 + 2.6 * hash1(vec2(fi, 28.0)));
    float f = fi * 2.3 + spin * 0.6, tilt = sin(spin + fi) * 1.1 * (1.0 - still), roll = mix(spin * 1.3, 0.25, still);
    vec3 A = vec3(cos(f) * cos(tilt), sin(tilt), sin(f) * cos(tilt));
    vec3 S = normalize(cross(A, vec3(0.0, 1.0, 0.0)) + 1e-4), U = cross(S, A);
    vec3 B = S * cos(roll) + U * sin(roll), N = cross(A, B);

    float ts, s, d = g13Seg(ro, rd, p - A * L, p + A * L, ts, s);
    float px = ts * 1.25 / uRes.y;                            // one pixel in metres, about
    vec3 hot = g13Heat(heat);
    if (ts < depth) light += hot * show * heat * (0.05 * exp(-d / (L * 0.22)) + 0.012 * exp(-reach / L));   // glow in the air
    if (t < near) {                                           // short trail of heat behind a flying piece
      float tt, tsn, td = g13Seg(ro, rd, p, p - wind * 0.06, tt, tsn);
      light += hot * show * (1.0 - still) * 0.10 * (1.0 - tsn) * exp(-td * td / (W * W * 1.5 + px * px));
    }

    float dn = dot(rd, N), hit, x = s * 2.0 - 1.0, a, edge;
    if (kind < 1.5 && abs(dn) > 0.06) {
      hit = dot(p - ro, N) / dn;
      vec3 v = ro + rd * hit - p;
      x = dot(v, A) / L; float y = dot(v, B);
      y += W * 0.7 * x * x * (hash1(vec2(fi, 29.0)) > 0.5 ? 1.0 : -1.0);                          // a curved piece
      float w = kind < 0.5 ? W * (0.75 + 0.7 * (noise(vec3(x * 4.0, fi, y > 0.0 ? 1.0 : 5.0)) - 0.3)) * smoothstep(1.0, 0.86, abs(x))
                           : W * pow(max(1.0 - x * x, 0.0), 0.8);
      edge = (w - abs(y)) / W;
      a = step(abs(x), 1.0) * smoothstep(-0.7 * px / W, 0.7 * px / W, edge);
    } else {                                                  // a twig, or a plate seen from its side
      float w = max(kind < 1.5 ? 0.007 : W, 0.6 * px);
      hit = ts; edge = 0.25; a = 1.0 - smoothstep(w * 0.7, w * 1.4, d);
    }
    a *= show;
    if (a < 0.02 || hit < 0.4 || hit > near + 0.05) continue;
    float n = noise(vec3(x * 7.0, edge * 2.5, fi * 3.0 + uTime * 0.35)), burn = 1.0 - smoothstep(0.0, 0.40, edge);
    float end = smoothstep(0.35, 1.0, x + 0.5 * (n - 0.5));    // one end burns most
    float glow = clamp(burn * (0.15 + 1.1 * n) + end * (0.4 + 0.8 * n) + 0.6 * smoothstep(0.66, 0.80, n), 0.0, 1.0);
    vec3 skin = mix(vec3(0.03, 0.025, 0.022), vec3(0.22, 0.13, 0.07), (1.0 - end) * (kind < 1.5 ? 0.7 : 0.4) * (0.5 + n));
    plate = mix(plate * cover, skin * (skyLight() + sunLight() * (0.15 + 0.5 * abs(dot(N, sunDir())))) + hot * glow * (0.35 + 0.65 * heat), a) / max(mix(cover, 1.0, a), 1e-3);
    cover = mix(cover, 1.0, a);
    if (a > 0.5) near = hit;
  }
  c = mix(c, plate, cover) + light;
  colour = vec4(toneMap(c), 1.0);
}
