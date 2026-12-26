// scene: land
// view: gully
// still: 5.4
// J2 Fire in a gully: the narrow gully draws the fire up like a chimney. It lies along the slope, runs fast, and leaps out at the top.
float bend(float r) { return 3260.0 + 110.0 * sin(r / 250.0) + 45.0 * sin(r / 91.0); }                       // as in land.mjs: the line of the gully, r metres from the creek
float creek(float x) { float u = x / 6400.0; return 3400.0 + 330.0 * sin(2.0 * PI * u) + 170.0 * sin(4.0 * PI * u + 1.0); }
float run() { float t = loopT(); return t < 10.5 ? t : 10.5 * (1.0 - smoothstep(10.5, 12.0, t)); }
float landSpeed(vec2 xz) { return 0.85; }
float landArrival(vec2 xz) {                         // the front runs up the bottom of the gully; on its sides it is later
  float r = creek(xz.x) - xz.y, side = abs(xz.x - bend(r)), wide = 52.0 + 0.09 * max(2300.0 - r, 0.0) + 0.7 * max(1050.0 - r, 0.0), s = side / wide;
  if (r < 2230.0 && s > 0.95) return -40.0;           // not on the walls
  float a = r < 2230.0 ? run() + 0.8 - (r - 1250.0) / 118.0 - 2.4 * s * s : run() - 7.5 - length(vec2(side * 0.8, r - 2230.0)) / 65.0;
  vec3 q = vec3(xz * 0.022, 1.0); return a + 1.3 * (n1(q) - 0.5) + 0.7 * (n1(q * 3.1) - 0.5);
}
vec4 gullyFire(vec3 ro, vec3 rd, float depth) {
  float dt = 13.0, t = max(min(depth, 1650.0) - 45.5 * dt + dt * (keptJitter() - 0.5), 60.0), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 46; i++) {
    if (T < 0.04 || t > depth) break;
    vec3 p = ro + rd * t; t += dt; float h = p.y - landHeight(p.xz); if (h > 210.0 || h < -12.0) continue; h = max(h, 0.0);
    float a = landArrival(p.xz + vec2(0.0, 0.62 * h)), r = creek(p.x) - p.z; if (a < -0.25 || a > 4.8) continue;     // the flames lean up the gully
    float H = mix(42.0, 135.0, smoothstep(1500.0, 2230.0, r)) * (0.45 + 1.1 * n1(vec3(p.xz * 0.024, uTime * 0.9))), u = h / H, y = h * 0.030 - uTime * 1.25; vec2 w = n2(vec3(p.x * 0.020, y * 0.8, p.z * 0.020)) - 0.5;
    float fold = 1.0 - abs(2.0 * n4(vec3(p.x * 0.045 + w.x * (0.5 + 1.5 * u), y, p.z * 0.045 + w.y * (0.5 + 1.5 * u))) - 1.0) * 3.2;
    float k = clamp(fold * 0.75 + 0.85 - 1.15 * u - 0.40 * smoothstep(1.2, 4.8, a), 0.0, 1.0) * smoothstep(-0.25, 0.10, a) * (1.0 - smoothstep(3.4, 4.8, a)) * (1.0 - smoothstep(0.95, 1.25, u)), c = 1.0 - exp(-k * 1.1);
    L += T * c * keptHeat(clamp(0.20 + 0.85 * k - 0.15 * u, 0.0, 1.05)); T *= 1.0 - c;
  }
  return vec4(L, 1.0 - T);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; landCamera(pixel, ro, rd);
  float r = min(1250.0 + 118.0 * run(), 2260.0), x = bend(r), z = creek(x) - r; gPlume = vec3(x, landHeight(vec2(x, z)) + 25.0, z - 30.0);
  vec3 c = landBase(ro, rd, LAND_SUN, LAND_LIGHT, d);
  if (d < 5000.0) { vec3 e = ro + rd * d - gPlume; e.y *= 0.8; c += (c + 0.02) * vec3(1.0, 0.36, 0.08) * 3.2 / (1.0 + dot(e, e) / 16000.0); }   // light on the walls
  vec4 s = landSmoke(ro, rd, d, vec3(1.5, 0.0, -4.0), 0.62, 38) * vec4(0.74, 0.67, 0.60, 1.0), f = gullyFire(ro, rd, d);
  c = c * (1.0 - s.a) + s.rgb; c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(c), 1.0);
}
