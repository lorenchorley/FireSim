// scene: kept
// view: wide
// still: 7.1
// J4 Two fronts meet: they lean towards each other, rise where they join, and die down together.
const float MEET = 1.0;                              // x of the line where they join
float gap() { float t = loopT(); return 10.5 * (1.0 - smoothstep(-2.0, 7.2, t)) / (1.0 - smoothstep(-2.0, 7.2, 0.0)) + 10.5 * smoothstep(11.0, 12.0, t); }  // half the strip that is left
float power() { float t = loopT(); return smoothstep(0.0, 0.9, t) * (1.0 - smoothstep(8.0, 10.4, t)); }
// Distances to the two fronts; below 0 where the ground has burnt.
vec2 fronts(vec2 p, float open) {
  float w = min(open * 0.25, 1.0), a = 5.0 * (n1(vec3(p.y * 0.13, 5.0, 1.0)) - 0.5) + 1.6 * (n1(vec3(p.y * 0.5, 2.0, 1.0)) - 0.5), b = 5.0 * (n1(vec3(p.y * 0.12, 8.0, 3.0)) - 0.5) + 1.6 * (n1(vec3(p.y * 0.47, 3.0, 3.0)) - 0.5);
  float m = MEET + 2.0 * (n1(vec3(p.y * 0.1, 1.0, 7.0)) - 0.5); return vec2(p.x - m + open - a * w, m + open + b * w - p.x);
}
float ends(float z) { return smoothstep(-44.0, -34.0, z) * (1.0 - smoothstep(9.0, 17.0, z)); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd); gFront = -300.0;
  vec3 c = keptBase(ro, rd, d), p = ro + rd * d; float open = gap(), on = power(), join = exp(-open * open / 7.0), high = (3.6 + 7.5 * join) * on;
  if (d < 200.0) {
    vec2 f = fronts(p.xz, open); float e = min(f.x, f.y), n = n4(p * vec3(1.1, 0.4, 1.1)), sides = smoothstep(-46.0, -40.0, p.z + 4.0 * n) * (1.0 - smoothstep(13.0, 17.0, p.z + 5.0 * n)) * (1.0 - smoothstep(12.0, 14.0, p.x + 2.0 * n)) * smoothstep(-34.0, -28.0, p.x + 5.0 * n);
    float old = (1.0 - smoothstep(-1.4, 0.2, e + 1.2 * (n - 0.5))) * sides;
    vec3 ash = mix(vec3(0.030, 0.026, 0.025), vec3(0.23, 0.22, 0.21), smoothstep(0.50, 0.66, n4(vec3(p.xz * 0.45, 2.0)))) * (0.55 + 0.9 * n) * (0.35 * sunLight() + skyLight());
    c = mix(c, p.y - ground(p.xz) < 0.3 ? ash : c * vec3(0.42, 0.34, 0.30), old);
    c += vec3(2.8, 0.55, 0.05) * old * exp(e * 0.28) * smoothstep(0.50, 0.70, n4(p * 1.7)) * (1.0 - smoothstep(10.5, 11.6, loopT())) + (c + 0.03) * vec3(1.0, 0.36, 0.08) * high * ends(p.z) * 0.6 / (1.0 + 0.09 * e * e);
  }
  float t = 14.0 + 0.6 * keptJitter(), T = 1.0; vec3 L = vec3(0);
  if (on > 0.01) for (int i = 0; i < 48; i++) {
    if (t > min(d, 125.0) || T < 0.03) break;
    vec3 q = ro + rd * t; float h = max(q.y - ground(q.xz), 0.0), pull = min(h * (0.24 + 0.022 * h), open + 0.2);   // they lean over the strip between them, no further than its middle
    vec2 f = abs(vec2(fronts(q.xz - vec2(pull, 0.0), open).x, fronts(q.xz + vec2(pull, 0.0), open).y)); float side = f.x < f.y ? 0.0 : 37.0, s = min(f.x, f.y), wide = 0.8 + 0.5 * join, H = max(high * ends(q.z) * (0.65 + 0.7 * n1(vec3(q.z * 0.3, uTime * 0.8, side))), 0.05), away = H < 0.4 ? 2.0 : max(s - 1.9 * wide, h - H * 1.25), dt = 0.28 + 0.0045 * t;
    if (away > 0.0) dt = max(away * 0.7, 0.4);
    else { float heat, g = keptGas(s / wide, h * 0.9, q.z * 0.9 + side, H * 0.9, heat) * (1.0 - smoothstep(0.95, 1.25, h / H)), a = 1.0 - exp(-g * 4.0 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    t += dt;
  }
  gFront = MEET + 2.0;
  vec4 s = keptSmoke(ro, rd, d, 30); s *= 0.45 + 0.55 * max(on, 0.0); c = c * (1.0 - s.a) + s.rgb;
  c = c * T + L;
  colour = vec4(toneMap(keptEmbers(c, ro, rd, d)), 1.0);
}
