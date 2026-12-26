// scene: kept
// view: wide
// J1 Head, flanks and rear: one fire seen whole. The wind drives it uphill (to the right): tall at the head, low at the rear.
// Distance to the edge of the burnt ground, below 0 inside. part: -1 rear, 0 flank, 1 head. along: metres along the edge.
float edge(vec2 p, out float part, out float along) {
  float go = min(loopT() / 10.5, 1.0) * (1.0 - smoothstep(10.5, 12.0, loopT()));
  vec2 q = p - vec2(-6.0 + 1.6 * go, -8.0) + 3.4 * (n2(vec3(p * 0.15, 4.0)) - 0.5) + 1.1 * (n2(vec3(p * 0.6, 9.0)) - 0.5), r = vec2(18.0 + 1.6 * go, 12.0 + 0.6 * go), a = q / r;
  float k = length(a); part = a.x / max(k, 0.05); along = atan(a.y, a.x) * 15.0; return k * (k - 1.0) / max(length(a / r), 1e-4);
}
float tall(float part, float along) {
  return mix(mix(0.9, 2.7, smoothstep(-0.85, 0.2, part)), 9.5, smoothstep(0.45, 0.95, part)) * (0.65 + 0.7 * n1(vec3(along * 0.33, uTime * 0.9, 1.0))) * (1.0 - 0.4 * smoothstep(9.8, 11.0, loopT()) * (1.0 - smoothstep(11.4, 12.0, loopT())));
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d, part, along; camera(pixel, ro, rd); gFront = -300.0;   // the common front is out of sight
  vec3 c = keptBase(ro, rd, d), p = ro + rd * d;
  if (d < 200.0) {
    float e = edge(p.xz, part, along), H = tall(part, along), n = n4(p * vec3(1.1, 0.4, 1.1)), old = 1.0 - smoothstep(-1.6, 0.1, e + 1.2 * (n - 0.5));
    vec3 ash = mix(vec3(0.030, 0.026, 0.025), vec3(0.23, 0.22, 0.21), smoothstep(0.50, 0.66, n4(vec3(p.xz * 0.45, 2.0)))) * (0.55 + 0.9 * n) * (0.35 * sunLight() + skyLight());
    c = mix(c, p.y - ground(p.xz) < 0.3 ? ash : c * vec3(0.42, 0.34, 0.30), old);
    c += vec3(2.8, 0.55, 0.05) * old * exp(e * 0.30) * smoothstep(0.52, 0.72, n4(p * 1.7)) + (c + 0.03) * vec3(1.0, 0.36, 0.08) * H * 0.6 / (1.0 + 0.10 * e * e);
  }
  // Flames: they stand on the edge and lean with the wind on every side.
  float t = 12.0 + 0.6 * keptJitter(), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 48; i++) {
    if (t > min(d, 125.0) || T < 0.03) break;
    vec3 q = ro + rd * t; float h = max(q.y - ground(q.xz), 0.0), e = edge(q.xz - vec2(0.30 * h + 0.03 * h * h, 0.0), part, along), H = tall(part, along), wide = mix(0.45, 1.15, smoothstep(0.3, 0.9, part)), away = max(abs(e) - 2.0 * wide, h - H * 1.25), dt = 0.26 + 0.0045 * t;
    if (away > 0.0) dt = max(away * 0.7, 0.4);
    else { float heat, g = keptGas(e / wide, h * 1.2, along * 1.2, H * 1.2, heat) * (1.0 - smoothstep(0.95, 1.25, h / H)), a = 1.0 - exp(-g * 4.5 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    t += dt;
  }
  gFront = 10.0;                                    // the smoke rises from the head
  vec4 s = keptSmoke(ro, rd, d, 30); c = c * (1.0 - s.a) + s.rgb;
  c = c * T + L;
  colour = vec4(toneMap(keptEmbers(c, ro, rd, d)), 1.0);
}
