// scene: land
// view: far
// still: 8.6
// J7 Smoke under a lid: in still air the smoke rises a little and spreads flat at one height, until the hot column breaks through at one place.
const float J7_LID = 505.0;                                     // height of the warm layer that holds the smoke down

float j7Break() { float t = loopT(); return smoothstep(3.6, 9.0, t) * (1.0 - smoothstep(10.2, 12.0, t)); }
// The sheet seen as one thin layer: how thick it is at a place. No steps, so no grain.
float j7Sheet(vec2 xz) {
  vec2 q = xz - gPlume.xz; float r = length(q * vec2(0.80, 1.0)), n = n4(vec3(xz * 0.0019 + vec2(0.0833 * uTime, 0.0), 1.5)), m = n4(vec3(xz * 0.0062 + vec2(0.0, 0.0833 * uTime), 5.5));
  return smoothstep(0.0, 0.50, 1.05 - r / 1500.0 + 1.5 * (n - 0.5) + 0.5 * (m - 0.5));
}
float j7Column(vec3 p, float b) {                               // the stem below the lid, and the head that rises through it
  vec2 q = p.xz - gPlume.xz; float h = p.y - gPlume.y, up = p.y - J7_LID, top = max(-60.0 + 1080.0 * b, 1.0) * (1.0 - 0.32 * min(dot(p.xz - gPlume.xz, p.xz - gPlume.xz) / 60000.0, 1.0)), k = clamp(up / max(top, 1.0), 0.0, 1.0);
  q -= vec2(26.0 * sin(p.y * 0.008 + uTime * 0.5236), 18.0 * cos(p.y * 0.010));
  float R = up < 0.0 ? 62.0 + 0.16 * h : 105.0 + 70.0 * b + 0.13 * up + 125.0 * b * smoothstep(0.45, 0.85, k) * (1.0 - smoothstep(0.90, 1.12, up / max(top, 1.0)));
  float n = 0.68 * n4(vec3(p.x, p.y - 72.0 * uTime, p.z) * 0.00926) + 0.32 * n4(vec3(p.x, p.y - 72.0 * uTime, p.z) * 0.02778 + 3.0), r = length(q) / R;
  return smoothstep(0.0, 0.34, 1.0 - r * r * 0.72 - 1.35 * (1.0 - clamp((n - 0.30) / 0.40, 0.0, 1.0)) * smoothstep(0.1, 0.9, r + 0.15) - 1.8 * smoothstep(0.80, 1.10, up / max(top, 1.0)));
}

void mainImage(out vec4 colour, in vec2 pixel) {
  gPlume = vec3(2820.0, 160.0, 2990.0); gFlame = 0.75; float b = j7Break();
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = LAND_SUN, c = landBase(ro, rd, sun, LAND_LIGHT, d), P = ro + rd * d;
  if (d < 60000.0 && P.y < J7_LID) { vec3 q = P + sun * ((J7_LID - P.y) / sun.y); c *= mix(vec3(1.0), vec3(0.36, 0.42, 0.52), 0.9 * j7Sheet(q.xz)); }          // it is dull under the lid
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;

  float tl = rd.y < -0.001 ? (J7_LID - ro.y) / rd.y : 1e6; vec4 lid = vec4(0.0);
  if (tl < d) {
    vec2 q = ro.xz + rd.xz * tl; float s = j7Sheet(q), e = j7Sheet(q + sun.xz * 130.0), w = n4(vec3(q * 0.0046 + vec2(0.0833 * uTime, 0.0), 2.5)), w2 = n4(vec3((q + sun.xz * 55.0) * 0.0046 + vec2(0.0833 * uTime, 0.0), 2.5));
    float a = 1.0 - exp(-s * s * 1.35 * min(1.0 / max(-rd.y, 0.08), 6.0) * 0.62); a *= smoothstep(0.0, 70.0, (d - tl) * max(-rd.y, 0.05));                      // soft where it touches the slopes
    float hump = exp(-dot(q - gPlume.xz, q - gPlume.xz) / 90000.0) * smoothstep(1.5, 5.0, loopT()) * (1.0 - smoothstep(10.2, 12.0, loopT()));
    vec3 l = LAND_LIGHT * (0.17 + 1.5 * clamp(0.16 + (w - w2) * 1.5 + 0.25 * (s - e), 0.0, 0.45)) + vec3(0.13, 0.17, 0.25);
    lid = vec4(landHaze(mix(vec3(0.25, 0.185, 0.13), vec3(0.42, 0.345, 0.27), s * w * 1.6) * l + vec3(0.75, 0.21, 0.03) * (hump * (1.0 - 0.6 * b) + 0.8 * smoothstep(0.55, 0.35, w) * exp(-dot(q - gPlume.xz, q - gPlume.xz) / 330000.0)), tl, rd, sun) * a, a);
  }
  // The column, in a narrow upright box round its axis.
  vec2 o = ro.xz - gPlume.xz; float A = dot(rd.xz, rd.xz), B = dot(o, rd.xz), D = B * B - A * (dot(o, o) - 430.0 * 430.0), T = 1.0; vec3 L = vec3(0.0); bool open = true;
  if (D > 0.0) {
    D = sqrt(D); float t = (-B - D) / A, t1 = min((-B + D) / A, d), dt = max(t1 - t, 0.0) / 42.0; t += dt * (0.25 + 0.5 * keptJitter());
    for (int i = 0; i < 42; i++) {
      if (t > t1 || T < 0.02) break;
      if (open && t > tl) { L += T * lid.rgb; T *= 1.0 - lid.a; open = false; }
      vec3 p = ro + rd * t; float n = p.y > 100.0 && p.y < J7_LID + 1150.0 ? j7Column(p, b) : 0.0;
      if (n > 0.01) {
        float up = p.y - J7_LID, shade = 2.6 * j7Column(p + sun * 48.0, b) + 2.8 * j7Column(p + sun * 135.0, b), k = 1.0 - exp(-n * dt * 0.022), under = up < 0.0 ? 0.40 : 1.0, soot = exp(-max(p.y - 160.0, 0.0) / 520.0);
        vec3 l = LAND_LIGHT * under * (0.70 * exp(-0.72 * shade) + 0.11 * exp(-0.12 * shade)) + vec3(0.17, 0.22, 0.32) * mix(0.6, 1.0, under) + vec3(2.6, 0.62, 0.09) * exp(-max(p.y - 160.0, 0.0) / 80.0);
        L += T * k * landHaze(mix(vec3(0.70, 0.62, 0.54), vec3(0.30, 0.25, 0.21), soot) * l, t, rd, sun); T *= 1.0 - k;
      }
      t += dt;
    }
  }
  if (open) { L += T * lid.rgb; T *= 1.0 - lid.a; }
  colour = vec4(toneMap(c * T + L), 1.0);
}
