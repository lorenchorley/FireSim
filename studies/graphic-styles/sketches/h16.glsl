// view: rock
// before: 0.62
// H16 Fire at the cliff: flames at the foot of a sandstone wall, their light on the rock, soot above them, sparks along the wall.
float foot(float z) { return rockEdge(z) - 1.2; }
float flames(float z) { return 1.6 + 5.4 * smoothstep(0.25, 0.8, n1(vec3(z * 0.30, uTime * 0.7, 6.0))); }
// Where the face of the wall is (x), at height y and place z.
float wall(float y, float z) {
  float lay = y * 0.62 + 1.6 * n1(vec3(z * 0.12, y * 0.15, 3.0)), k = floor(lay), f = lay - k, hard = hash1(vec2(k, 9.0));
  float joint = 1.0 - smoothstep(0.0, 0.13, abs(n1(vec3(z * 0.42, y * 0.05 + 0.4 * hard, 8.0)) - 0.5));
  return rockEdge(z) + 0.02 * y + 0.55 * (1.0 - hard) * smoothstep(0.0, 0.10, f) * (1.0 - smoothstep(0.6, 1.0, f)) + 0.8 * joint + 0.9 * (n4(vec3(z * 0.35, y * 0.5, 1.0)) - 0.5);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.62; vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d), p = ro + rd * d; vec3 fire = vec3(1.0, 0.36, 0.08);
  float burntHere = 1.0 - smoothstep(-0.6, 0.6, p.x - foot(p.z) + 1.2 * (n1(p * 1.3) - 0.5));
  if (d < 60.0) { float r = p.x - foot(p.z); c = c * mix(1.0, 0.16, burntHere) + (vec3(0.05) * burntHere + c) * fire * 4.0 / (1.0 + 0.35 * r * r) + vec3(2.6, 0.5, 0.04) * burntHere * smoothstep(0.60, 0.75, n4(p * 1.9)) * exp(-abs(r) * 0.35); }
  // The wall.
  float t = max((12.5 - ro.x) / max(rd.x, 0.01), 0.0), y = 0.0, hit = -1.0;
  if (rd.x > 0.01) for (int i = 0; i < 46; i++) {
    vec3 q = ro + rd * t; float g = wall(q.y, q.z) - q.x;
    if (g < 0.01 + 0.001 * t) { hit = t; break; }
    t += max(g * 0.55, 0.02); if (t > 90.0 || q.y > 40.0) break;
  }
  if (hit > 0.0) {
    vec3 q = ro + rd * hit; float base = 0.27 * 13.0 + 0.4, h = q.y - base, top = 13.5 + 2.5 * n1(vec3(q.z * 0.22, 1.0, 4.0));
    if (h < top && (hit < d || (d < 900.0 && p.x > rockEdge(p.z) - 0.2) || d > 900.0)) {   // it stands in front of the step of the common scene
      float w = wall(q.y, q.z), F = flames(q.z); vec3 n = normalize(vec3(-1.0, (wall(q.y + 0.08, q.z) - w) / 0.08, (wall(q.y, q.z + 0.08) - w) / 0.08));
      float g = n4(q * vec3(1.2, 2.6, 1.2)), k = floor(q.y * 0.62 + 1.6 * n1(vec3(q.z * 0.12, q.y * 0.15, 3.0))), stain = n4(vec3(q.z * 0.55, q.y * 0.06, 5.0));
      vec3 col = mix(vec3(0.58, 0.36, 0.20), vec3(0.50, 0.45, 0.38), hash1(vec2(k, 2.0))) * (0.45 + 1.0 * g) * mix(0.45, 1.0, smoothstep(0.34, 0.52, stain));
      float soot = (1.0 - smoothstep(F * 0.7, F * 1.1 + 8.0, h + 5.0 * (stain - 0.5))) * smoothstep(0.25, 0.60, n1(vec3(q.z * 0.42, h * 0.05, 9.0)) + 0.12);
      col *= mix(1.0, 0.05, soot);
      vec3 to = normalize(vec3(-1.0, clamp(0.45 * F - h, -6.0, 3.0) * 0.6, 0.0)); float l = max(dot(n, to) * 0.85 + 0.15, 0.0) * F * 1.5 / (1.0 + 0.05 * (h - 0.4 * F) * (h - 0.4 * F));
      c = haze(col * (sunLight() * max(dot(n, sunDir()), 0.0) + skyLight() * (0.7 + 0.3 * n.y) + fire * l * 0.30), hit, rd); d = hit;
    }
  }
  // Flames that lean on the rock, and their smoke.
  float T = 1.0; vec3 L = vec3(0); t = 3.0 + 0.3 * hash1(pixel);
  for (int i = 0; i < 48; i++) {
    if (t > min(d, 70.0) || T < 0.03) break;
    vec3 q = ro + rd * t; float h = max(q.y - ground(vec2(min(q.x, foot(q.z)), q.z)), 0.0), s = q.x - foot(q.z) - 0.9 * (1.0 - exp(-h * 0.45)), F = flames(q.z), wide = 1.7 + 0.13 * h, away = max(abs(s) - wide, h - 17.0), dt = 0.22 + 0.013 * t;
    if (away > 0.0) dt = max(away * 0.75, 0.25);
    else {
      float heat = 0.0, g = 0.0; if (h < F * 1.4) g = keptGas(s * 1.5, h * 1.6, q.z * 1.5, F * 1.6, heat);
      float a = 1.0 - exp(-g * 2.2 * dt); L += T * a * keptHeat(heat * 0.92); T *= 1.0 - a;
      float m = smoothstep(0.46, 0.70, n4(vec3(q.x, q.y - 2.4 * uTime, q.z) * 0.26)) * smoothstep(F * 0.5, F * 1.2, h) * (1.0 - smoothstep(9.0, 17.0, h)) * (1.0 - smoothstep(0.4, 1.0, abs(s) / wide)); a = 1.0 - exp(-m * 0.55 * dt);
      L += T * a * (vec3(0.05, 0.045, 0.045) * (sunLight() + skyLight()) + fire * 0.55 * exp(-max(h - F * 0.7, 0.0) * 0.35)); T *= 1.0 - a;
    }
    t += dt;
  }
  c = c * T + L;
  for (int i = 0; i < 34; i++) {                    // sparks that rise along the wall
    float k = float(i), u = fract(uTime / 3.0 + hash1(vec2(k, 3.0))), z = 2.0 - 26.0 * hash1(vec2(k, 5.0)), h = 2.0 + 13.0 * u; vec3 b = vec3(rockEdge(z) - 0.7 - 0.5 * sin(u * 9.0 + k), 0.27 * 13.0 + h, z + 0.7 * sin(u * 7.0 + 2.0 * k)), to = b - ro; float e = dot(to, rd); if (e < 0.5 || e > d) continue;
    vec3 v = ro + rd * e - b; v.y *= 0.4; float w = max(0.035, 0.8 * e / uRes.y); c += mix(vec3(2.8, 1.3, 0.3), vec3(1.2, 0.16, 0.01), u) * exp(-dot(v, v) / (w * w)) * (1.0 - u) * smoothstep(0.0, 0.1, u);
  }
  colour = vec4(toneMap(c * 0.95), 1.0);
}
