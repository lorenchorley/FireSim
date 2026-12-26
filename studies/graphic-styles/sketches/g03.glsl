// view: near
// G3 Layered flames: six thin sheets of flame, one behind the other, each with its own shape.
float lean(float h) { return 0.16 * h + 0.035 * h * h; }
float gap(vec3 p, float off) { return p.x - frontX(p.z) - off - lean(max(p.y - ground(p.xz), 0.0)); }
// First place where the ray goes through the front among the flames. side: 1 if it goes uphill there, -1 downhill.
float crossing(vec3 ro, vec3 rd, float far, out float side) {
  float t = 0.5, last = gap(ro + rd * t, 0.0); side = 1.0;
  for (int i = 0; i < 56; i++) {
    float dt = max(0.4 * abs(last), 0.35); t += dt;
    if (t > far + 3.0 || t > 160.0) return -1.0;
    vec3 p = ro + rd * t; float g = gap(p, 0.0);
    if (g * last < 0.0 && frontMask(p.z) > 0.0 && p.y - ground(p.xz) < 14.0) { side = sign(g); return t - dt * g / (g - last); }
    last = g;
  }
  return -1.0;
}
// Distance to a leaning sheet of flame that stands "off" metres from the front; t0 is where the front itself is.
float sheet(vec3 ro, vec3 rd, float off, float t0) {
  float t = t0;
  for (int i = 0; i < 3; i++) {
    float g = gap(ro + rd * t, off), k = (gap(ro + rd * (t + 0.2), off) - g) / 0.2;
    t -= clamp(g / (abs(k) < 0.08 ? 0.08 * (k < 0.0 ? -1.0 : 1.0) : k), -6.0, 6.0);
  }
  return t;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = baseScene(ro, rd, depth);
  float far = depth < 0.0 ? 1e5 : depth;
  float side, t0 = crossing(ro, rd, far, side);
  for (int i = 0; i < 6; i++) {                     // from the back to the front
    float n = side > 0.0 ? float(5 - i) : float(i), off = (n - 3.0) * 0.75;
    float t = sheet(ro, rd, off, t0);
    if (t0 < 0.0 || t < 0.5 || t > far + 0.4) continue;
    vec3 p = ro + rd * t;
    if (abs(gap(p, off)) > 0.4) continue;           // the ray misses the sheet
    float h = p.y - ground(p.xz);
    if (h < -0.5 || h > 14.0) continue;
    h = max(h, 0.0);
    float H = max(flameHeight(p.z), 0.01) * (1.0 - 0.09 * abs(n - 2.5));
    float sway = (noise(vec3(p.z * 0.35, h * 0.3 - uTime * 1.5, n * 7.0)) - 0.5) * 2.4 * h / H;
    float a = p.z + sway + n * 13.7;
    // Tongues: narrow shapes that climb, wide at the foot and split at the top.
    float tongue = 0.50 * noise(vec3(a * 0.8, h * 0.16 - uTime * 1.3, n * 3.1)) + 0.34 * noise(vec3(a * 2.1, h * 0.34 - uTime * 2.6, n * 5.3)) + 0.16 * noise(vec3(a * 4.7, h * 0.8 - uTime * 4.5, n * 7.9));
    float u = h / H, v = tongue * 2.7 - 0.62 - u;
    float shape = smoothstep(0.0, 0.16, v) * smoothstep(-0.4, 0.3, p.y - ground(p.xz) + 0.4);
    float hot = clamp(v * 1.15, 0.0, 1.0);
    vec3 f = mix(vec3(0.42, 0.03, 0.004), vec3(0.95, 0.20, 0.012), smoothstep(0.03, 0.4, hot));
    f = mix(f, vec3(1.35, 0.68, 0.12), smoothstep(0.4, 1.0, hot));
    c = mix(c, f, shape * mix(0.5, 0.8, hot));
  }
  c = todaySmoke(c, ro, rd, depth);
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
