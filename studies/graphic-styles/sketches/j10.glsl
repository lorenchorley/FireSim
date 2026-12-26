// scene: kept
// view: wide
// before: 0.85
// J10 Embers over the edge: the fire has reached the edge of a cliff. Embers pour over it, fall, and rise again with the air along the wall.
const float TALL = 21.0;                             // metres of rock
float foot(float z) { return rockEdge(z) - 0.6 + 5.0 * (n1(vec3(z * 0.055, 3.0, 2.0)) - 0.5); }
float wall(float y, float z) {
  float lay = y * 0.42 + 1.8 * n1(vec3(z * 0.08, y * 0.10, 3.0)), k = floor(lay), f = lay - k, hard = hash1(vec2(k, 9.0));
  float joint = 1.0 - smoothstep(0.0, 0.13, abs(n1(vec3(z * 0.26, y * 0.04 + 0.4 * hard, 8.0)) - 0.5));
  return foot(z) + 0.03 * y + 0.9 * (1.0 - hard) * smoothstep(0.0, 0.10, f) * (1.0 - smoothstep(0.6, 1.0, f)) + 1.3 * joint + 1.6 * (n4(vec3(z * 0.20, y * 0.30, 1.0)) - 0.5);
}
float rim(float z) { return 3.8 + TALL + 4.0 * (n1(vec3(z * 0.09, 1.0, 4.0)) - 0.5); }
float power(float z) { return smoothstep(-50.0, -34.0, z) * (1.0 - smoothstep(6.0, 20.0, z)); }
// An ember on its way: out over the edge, down, back to the wall and up again.
vec3 way(float u, float z, float r) {
  float fall = sin(PI * smoothstep(0.0, 1.0, u * 0.86)), out_ = 1.0 + (3.0 + 5.0 * r) * sin(PI * min(u * 1.25, 1.0)) - 1.2 * smoothstep(0.7, 1.0, u);
  return vec3(foot(z) - out_, rim(z) + 1.0 - (0.35 + 0.55 * fract(r * 7.0)) * TALL * fall + 0.7 * sin(u * 19.0 + r * 40.0), z + 3.0 * (r - 0.5) * u * 3.0 + 0.8 * sin(u * 13.0 + r * 60.0));
}
void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.85; gFront = -300.0; vec3 ro, rd, fire = vec3(1.0, 0.36, 0.08); float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d), p = ro + rd * d;
  float t = max((9.0 - ro.x) / max(rd.x, 0.01), 0.0), hit = -1.0;
  if (rd.x > 0.01) for (int i = 0; i < 48; i++) {
    vec3 q = ro + rd * t; float g = wall(q.y, q.z) - q.x; if (g < 0.02 + 0.001 * t) { hit = t; break; }
    t += max(g * 0.6, 0.03); if (t > 190.0 || q.y > 60.0) break;
  }
  if (hit > 0.0 && (hit < d || p.x > rockEdge(p.z) - 0.2 || d > 900.0)) {
    vec3 q = ro + rd * hit; float top = rim(q.z), h = top - q.y;
    if (h > 0.0) {
      float w = wall(q.y, q.z); vec3 n = normalize(vec3(-1.0, (wall(q.y + 0.12, q.z) - w) / 0.12, (wall(q.y, q.z + 0.12) - w) / 0.12));
      float g = n4(q * vec3(0.8, 1.7, 0.8)), k = floor(q.y * 0.42 + 1.8 * n1(vec3(q.z * 0.08, q.y * 0.10, 3.0))), stain = n4(vec3(q.z * 0.40, q.y * 0.04, 5.0));
      vec3 col = mix(vec3(0.58, 0.36, 0.20), vec3(0.50, 0.45, 0.38), hash1(vec2(k, 2.0))) * (0.45 + 1.0 * g) * mix(0.40, 1.0, smoothstep(0.34, 0.52, stain));
      float l = power(q.z) * (2.4 / (1.0 + 0.07 * h * h) + 0.30 * exp(-h / 9.0)) * (0.35 + 0.9 * max(dot(n, normalize(vec3(-0.75, 0.5, 0.0))), 0.0));
      c = haze(col * (sunLight() * max(dot(n, sunDir()), 0.0) + skyLight() * (0.7 + 0.3 * n.y) + fire * l), hit, rd); d = hit;
    }
  } else if (d < 200.0) { float r = foot(p.z) - p.x; c += (c + 0.01) * fire * 0.8 * power(p.z) / (1.0 + 0.01 * r * r); }
  // Flames on the edge and the smoke that rolls over it; the wind blows from the plateau, towards the left.
  float T = 1.0; vec3 L = vec3(0); t = 20.0 + 0.6 * keptJitter();
  for (int i = 0; i < 48; i++) {
    if (t > min(d, 140.0) || T < 0.03) break;
    vec3 q = ro + rd * t; float h = q.y - rim(q.z), up = max(h, 0.0), s = q.x - foot(q.z) - 1.7 + 0.34 * up + 0.02 * up * up, m = power(q.z), H = max(m * (5.0 + 11.0 * n1(vec3(q.z * 0.22, uTime * 0.7, 6.0))), 0.05), sm = q.x - foot(q.z) - 3.0 + 0.85 * up, ws = 3.0 + 0.30 * up;
    float away = max(max(abs(s) - 2.2, h - H * 1.3), H < 0.4 ? 2.0 : -h - 0.3), as = max(max(abs(sm) - ws * 1.5, h - 34.0), 1.5 - h), dt = 0.34 + 0.005 * t;
    if (away > 0.0 && as > 0.0) dt = max(min(away, as) * 0.65, 0.5);
    if (away <= 0.0) { float heat, g = keptGas(s / 1.15, up, q.z, H, heat) * (1.0 - smoothstep(0.95, 1.25, up / H)), a = 1.0 - exp(-g * 4.0 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    if (as <= 0.0) { float x = sm / ws, e = smoothstep(0.44, 0.62, n4((q + vec3(1.7, -1.9, 0.0) * uTime) * 0.12) + 0.10 * (1.0 - x * x)) * exp(-x * x * 1.2) * smoothstep(1.5, 5.0, h) * (1.0 - smoothstep(20.0, 34.0, h)) * m, a = 1.0 - exp(-e * 0.40 * dt); L += T * a * (vec3(0.16, 0.15, 0.15) * (sunLight() + 1.6 * skyLight()) + fire * 0.34 * exp(-max(h - 5.0, 0.0) * 0.14)); T *= 1.0 - a; }
    t += dt;
  }
  c = c * T + L;
  // A veil of fine sparks that falls before the rock.
  t = (foot(-10.0) - 2.6 - ro.x) / max(rd.x, 0.05); vec3 q = ro + rd * t; t += (foot(q.z) - 2.4 - q.x) / max(rd.x, 0.05); q = ro + rd * t; float down = rim(q.z) + 0.5 - q.y;
  if (t > 0.0 && t < d && down > 0.0) {
    vec2 g = vec2(q.z + 0.5 * sin(down * 0.5 + uTime), q.y + uTime * 5.2 + 3.0 * hash1(vec2(floor((q.z + 0.5 * sin(down * 0.5 + uTime)) / 0.55), 4.0))) / vec2(0.55, 1.9), id = floor(g), f = (fract(g) - 0.5) * vec2(0.55, 1.9); float r = hash1(id), w = max(0.05, 0.9 * t / uRes.y);
    c += vec3(2.8, 0.85, 0.10) * step(r, 0.62 * power(q.z)) * exp(-pow((f.x + 0.3 * (r - 0.2)) / w, 2.0)) * smoothstep(-0.35, -0.25, f.y) * (1.0 - smoothstep(-0.25, 0.55, f.y)) * exp(-down / (5.0 + 11.0 * n1(vec3(q.z * 0.35, uTime * 0.4, 1.0)))) * 2.0;
  }
  for (int i = 0; i < 48; i++) {
    float k = float(i), r = hash1(vec2(k, 3.0)), z = -40.0 + 52.0 * hash1(vec2(k, 5.0)), u = fract(uTime / 6.0 + hash1(vec2(k, 8.0)));
    vec3 a = way(u, z, r), e = way(max(u - 0.035, 0.0), z, r) - a, w = a - ro; float ud = dot(e, rd), wd = dot(w, rd), den = dot(e, e) - ud * ud, l = den > 1e-4 ? clamp((ud * wd - dot(w, e)) / den, 0.0, 1.0) : 0.0, s = wd + ud * l; if (s < 1.0 || s > d + 0.5) continue;
    float g = length(w + e * l - rd * s), size = max(0.13 + 0.10 * r, 0.9 * s / uRes.y), show = smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(0.85, 1.0, u));
    vec3 hot = mix(vec3(3.2, 1.5, 0.35), vec3(1.8, 0.22, 0.02), u); c = mix(c, hot, ((1.0 - smoothstep(size * 0.6, size * 1.5, g)) * (1.0 - 0.85 * l) + 0.35 * exp(-g / (size * 2.5)) * (1.0 - l)) * show);
  }
  colour = vec4(toneMap(c), 1.0);
}
