// scene: kept
// view: wide
// still: 7.1
// J9 Small fires join: embers have started many fires ahead of the front. They grow, lean towards each other and become one.
const vec2 HEART = vec2(-1.0, 9.5);
float drop(vec2 p, vec2 a, float start, float speed) { return exp(-(length(p - a) - 5.2 * speed * smoothstep(start, 10.5, loopT()) - 0.35) * 0.75) * smoothstep(start, start + 0.8, loopT()); }
// Distance to the edge of the burnt ground, all fires together; below 0 inside.
float field(vec2 p) {
  p += 1.5 * (n2(vec3(p * 0.45, 3.0)) - 0.5) + 0.5 * (n2(vec3(p * 1.7, 6.0)) - 0.5);
  float e = drop(p, vec2(-6.5, 6.5), 0.0, 1.0) + drop(p, vec2(-1.5, 0.0), 0.5, 0.95) + drop(p, vec2(3.5, 5.5), 0.2, 0.9) + drop(p, vec2(-3.5, 14.5), 0.9, 1.0) + drop(p, vec2(3.0, 13.0), 0.4, 1.05) + drop(p, vec2(-0.5, 20.5), 1.3, 0.85) + drop(p, vec2(6.5, 18.5), 1.0, 0.8);
  return -log(max(e, 1e-9)) / 0.75;
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd); gFront = -15.0;
  float now = loopT(), end = 1.0 - smoothstep(10.6, 11.9, now), big = smoothstep(1.0, 9.0, now);
  vec3 c = keptBase(ro, rd, d), p = ro + rd * d, fire = vec3(1.0, 0.36, 0.08);
  if (d < 200.0 && p.y - ground(p.xz) < 0.3) {
    float e = field(p.xz), n = n4(p * vec3(1.3, 0.4, 1.3)), old = (1.0 - smoothstep(-0.9, 0.15, e + 0.8 * (n - 0.5))) * end;
    vec3 ash = mix(vec3(0.030, 0.026, 0.025), vec3(0.22, 0.21, 0.20), smoothstep(0.52, 0.66, n4(vec3(p.xz * 0.5, 2.0)))) * (0.5 + 0.9 * n) * (0.35 * sunLight() + skyLight());
    c = mix(c, ash, old); c += vec3(2.8, 0.55, 0.05) * old * exp(e * 0.45) * smoothstep(0.48, 0.70, n4(p * 1.9)) + (c + 0.02) * fire * end * (0.8 + 2.4 * big) / (1.0 + 0.25 * e * e);
  }
  vec4 f = keptFire(ro, rd, d, 40); c = c * (1.0 - f.a) + f.rgb;
  f = keptSmoke(ro, rd, d, 22); c = c * (1.0 - f.a) + f.rgb;
  // Flames and smoke of the small fires in one march.
  float t = 14.0 + 0.6 * keptJitter(), T = 1.0; vec3 L = vec3(0), light = sunLight() * 0.30 + skyLight() * 0.55;
  for (int i = 0; i < 48; i++) {
    if (t > min(d, 95.0) || T < 0.03) break;
    vec3 q = ro + rd * t; float h = max(q.y - ground(q.xz), 0.0); vec2 in_ = HEART - q.xz; in_ *= min(0.30 * big * h, 3.5) / max(length(in_), 3.5);
    float e = field(q.xz - in_ - vec2(0.12 * h, 0.0)), H = max((1.6 + 5.2 * big) * (0.6 + 0.8 * n1(vec3(q.xz * 0.30, uTime * 0.7))) * end, 0.05), wide = 0.55 + 0.55 * big;
    float es = h > 1.5 ? field(q.xz - vec2(0.55 * h, 0.0)) : 9.0, ws = 0.7 + 0.13 * h, away = H < 0.3 ? 2.0 : max(abs(e) - 1.9 * wide, h - H * 1.25), as = h > 1.5 ? max(es - ws, h - 26.0) : 1.0, dt = 0.30 + 0.004 * t;
    if (away > 0.0 && as > 0.0) dt = max(min(away, max(as, 0.6)) * 0.6, 0.45);
    if (away <= 0.0) { float heat, g = keptGas(e / wide, h * 1.3, (q.z + 0.6 * q.x) * 1.3, H * 1.3, heat) * (1.0 - smoothstep(0.95, 1.25, h / H)), a = 1.0 - exp(-g * 4.5 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    if (as <= 0.0) { float shape = 0.80 * (1.0 - smoothstep(-0.8, 1.0, es / ws)) * (1.0 - smoothstep(10.0, 26.0, h)), m0 = keptPuff(q * 1.5, shape), m = m0 * end * (0.35 + 0.65 * big), lit = clamp(0.55 + 1.6 * (m0 - keptPuff(q * 1.5 + sunDir() * 2.2, shape)), 0.15, 1.6), a = 1.0 - exp(-m * 0.36 * dt); L += T * a * (mix(vec3(0.13, 0.115, 0.10), vec3(0.52, 0.50, 0.47), smoothstep(0.0, 18.0, h)) * light * lit * 1.25 + fire * 0.7 * exp(-max(h - H * 0.6, 0.0) * 0.5)); T *= 1.0 - a; }
    t += dt;
  }
  c = c * T + L;
  colour = vec4(toneMap(keptEmbers(c, ro, rd, d)), 1.0);
}
