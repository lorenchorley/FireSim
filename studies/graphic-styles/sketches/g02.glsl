// view: near
// G2 Painted flames: every patch of colour is one brush stroke that follows the flame.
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
vec3 paint(float k) {
  vec3 a = vec3(1.1, 0.72, 0.22), b = vec3(1.0, 0.36, 0.025), c = vec3(0.72, 0.10, 0.012), d = vec3(0.36, 0.025, 0.02);
  return k < 0.33 ? mix(a, b, k * 3.0) : k < 0.66 ? mix(b, c, k * 3.0 - 1.0) : mix(c, d, clamp(k * 3.0 - 2.0, 0.0, 1.0));
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = baseScene(ro, rd, depth);
  float far = depth < 0.0 ? 1e5 : depth, time = floor(uTime * 12.0) / 12.0;
  float side, t0 = crossing(ro, rd, far, side);
  for (int s = 0; s < 2; s++) {
    float order = side > 0.0 ? float(1 - s) : float(s), off = order * 1.6 - 0.6;
    float t = sheet(ro, rd, off, t0);
    if (t0 < 0.0 || t < 0.5 || t > far + 0.8) continue;
    vec3 p = ro + rd * t;
    if (abs(gap(p, off)) > 0.4) continue;           // the ray misses the sheet
    float h = p.y - ground(p.xz);
    if (h < -0.8 || h > 13.0) continue;
    // Two coats: broad strokes, then narrow ones.
    for (int coat = 0; coat < 2; coat++) {
      vec2 cell = coat == 0 ? vec2(0.95, 2.1) : vec2(0.55, 1.5);
      float rise = time * (coat == 0 ? 3.2 : 4.4), seed = float(coat) * 31.0 + order * 57.0;
      vec2 at = vec2(p.z, h - rise) / cell; vec2 id0 = floor(at);
      float best = -1.0; vec3 bestC = vec3(0.0); float bestA = 0.0;
      for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
        vec2 id = id0 + vec2(i, j);
        float r = hash1(id + seed), r2 = hash1(id.yx * 1.7 + seed + 9.0);
        vec2 m = (id + 0.5 + vec2(0.7, 0.5) * (vec2(r, r2) - 0.5)) * cell;
        float hc = m.y + rise;
        float H = max(flameHeight(m.x), 0.01) * (0.3 + 1.05 * smoothstep(0.2, 0.8, noise(vec3((m.x - 0.25 * hc) * 0.62, time * 0.8, seed - float(coat) * 31.0))));
        float k = hc / H + 0.2 * (r - 0.5);
        if (k > 1.05 || r < best) continue;
        // The brush turns with the flame and gets thinner at the tip.
        float turn = 0.75 * (noise(vec3(m.x * 0.5, hc * 0.45 - time * 1.6, 4.0 + seed)) - 0.5) + 0.25 * (r2 - 0.5);
        vec2 d = vec2(p.z, h) - vec2(m.x, hc);
        d = mat2(cos(turn), sin(turn), -sin(turn), cos(turn)) * d;
        d.x += 0.12 * d.y * d.y * (r - 0.5) * 2.0;
        vec2 size = cell * vec2(0.6, 0.72) * mix(1.0, 0.55, clamp(k, 0.0, 1.0));
        float bristle = noise(vec3(d.x * 17.0 / cell.x, d.y * 0.9, r * 90.0));
        float edge = 1.0 - pow(abs(d.x / size.x), 3.0) - pow(abs(d.y / size.y), 2.0) - 0.75 * bristle * smoothstep(-0.3, 0.9, d.y / size.y);
        float a = smoothstep(0.0, 0.16, edge);
        if (a < 0.04) continue;
        best = r; bestA = a;
        bestC = paint(clamp(k * (order < 0.5 ? 0.88 : 1.0) + (coat == 0 ? 0.2 : 0.0), 0.0, 1.0)) * (0.72 + 0.5 * bristle);
      }
      c = mix(c, bestC, bestA);
    }
  }
  c = todaySmoke(c, ro, rd, depth);
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
