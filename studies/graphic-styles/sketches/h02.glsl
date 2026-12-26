// view: wide
// still: 5
// H2 Fire whirl: a turning column of flame and ash on the burnt edge. It stands up, wanders a little and dies away.
const vec2 FOOT = vec2(-9.0, -1.0);
const float BIG = 1.75;                              // size: 1 is about 13 m high
vec4 whirl(vec3 ro, vec3 rd, float depth) {
  float life = smoothstep(0.3, 2.6, loopT()) * (1.0 - smoothstep(9.0, 11.6, loopT())), top = 13.0 * life;
  vec2 q = ro.xz - FOOT - vec2(1.0, 0.0) * BIG; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz), D = B * B - A * (dot(q, q) - 12.0 * BIG * BIG);
  if (D < 0.0 || life < 0.02) return vec4(0);
  float floorY = ground(FOOT), t0 = max((-B - sqrt(D)) / A, 0.5), t1 = min((-B + sqrt(D)) / A, depth), dt = (t1 - t0) / 44.0, t = t0 + dt * hash1(gl_FragCoord.xy), T = 1.0; vec3 L = vec3(0);
  if (dt > 0.0) for (int i = 0; i < 44; i++) {
    if (T < 0.03) break;
    vec3 p = ro + rd * t; float h = (p.y - floorY) / BIG, u = h / max(top, 0.1); t += dt;
    if (h < -0.6 || u > 1.25) continue;
    vec2 axis = vec2(0.10 * h + 0.10 * sqrt(max(h, 0.0)) * sin(h * 0.55 - uTime * 1.3), 0.12 * sqrt(max(h, 0.0)) * cos(h * 0.5 - uTime * 1.1)), v = (p.xz - FOOT) / BIG - axis;
    float r = length(v), core = 0.62 + 0.065 * h + 0.75 * exp(-max(h, 0.0) * 1.1), skirt = core * 1.7 + 0.35 + 0.9 * exp(-max(h, 0.0) * 0.9);
    if (r > skirt * 1.5) continue;
    // The gas turns as one body, with a twist that grows with height: bands that climb round the column.
    float a = uTime * 3.4 - h * 0.95 - 1.1 * log(r + 0.25), ca = cos(a), sa = sin(a); vec3 w = vec3(ca * v.x - sa * v.y, h * 0.34 - uTime * 0.9, sa * v.x + ca * v.y);
    float n = n4(w * vec3(1.05, 0.8, 1.05)), m = n4(w * vec3(0.8, 0.9, 0.8) + 3.3);
    float fold = 1.0 - abs(2.0 * n - 1.0) * 3.0, room = 1.0 - r * r / (core * core) - 1.5 * smoothstep(0.7, 1.2, u + 0.8 * (0.5 - m));
    float g = clamp(fold * 0.8 + room * 1.15 - 0.22, 0.0, 1.0) * life, f = 1.0 - exp(-g * 9.0 * dt);
    float heat = clamp(0.30 + 0.80 * g - 0.20 * u + 0.2 * (1.0 - smoothstep(0.0, 0.25, u)), 0.0, 1.1);
    L += T * f * keptHeat(heat); T *= 1.0 - f;
    float ash = smoothstep(0.40, 0.72, m + 0.22 * (1.0 - r / skirt)) * (1.0 - smoothstep(0.8, 1.45, r / skirt)) * (1.0 - smoothstep(0.85, 1.25, u)) * life, k = 1.0 - exp(-ash * 0.95 * dt);
    vec3 lit = vec3(0.13, 0.115, 0.10) * (sunLight() * 0.30 + skyLight() * 0.8) + vec3(1.0, 0.30, 0.05) * 0.55 * exp(-max(r - core, 0.0) * 1.6) * (1.0 - 0.7 * u);
    L += T * k * lit; T *= 1.0 - k;
  }
  return vec4(L, 1.0 - T);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d);
  if (d < 100.0) { vec3 p = ro + rd * d; float r = length(p.xz - FOOT); c += c * vec3(9.0, 3.2, 0.7) / (1.0 + 0.12 * r * r) * smoothstep(0.3, 2.6, loopT()) * (1.0 - smoothstep(9.0, 11.6, loopT())); }
  vec4 f = keptFire(ro, rd, d, 40); c = c * (1.0 - f.a) + f.rgb;
  f = keptSmoke(ro, rd, d, 24); c = c * (1.0 - f.a) + f.rgb;
  c = keptEmbers(c, ro, rd, d);
  f = whirl(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  float life = smoothstep(0.3, 2.6, loopT()) * (1.0 - smoothstep(9.0, 11.6, loopT())), y0 = ground(FOOT);
  for (int i = 0; i < 26; i++) {                    // sparks carried round and up
    float k = float(i), u = fract(uTime / 3.0 + hash1(vec2(k, 3.0))), h = u * 13.0 * BIG * life, a = 6.28 * hash1(vec2(k, 5.0)) - uTime * 3.4 - h * 0.17, r = 1.4 + 0.12 * h + 1.6 * hash1(vec2(k, 7.0));
    vec3 to = vec3(FOOT.x + 0.10 * h + r * cos(a), y0 + h, FOOT.y + r * sin(a)) - ro; float t = dot(to, rd); if (t < 0.5 || t > d) continue;
    float w = max(0.045, 0.8 * t / uRes.y), e = length(ro + rd * t - ro - to);
    c += vec3(2.4, 0.95, 0.16) * exp(-e * e / (w * w)) * life * smoothstep(0.0, 0.1, u) * (1.0 - u);
  }
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
