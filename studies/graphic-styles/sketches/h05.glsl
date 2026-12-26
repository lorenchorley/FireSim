// view: near
// H5 Real flames, light version: fewer and longer steps, one read of noise for the shape and one for the folds.
vec4 lightFire(vec3 ro, vec3 rd, float depth) {
  float t = 1.0 + 0.5 * hash1(gl_FragCoord.xy), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 22; i++) {
    if (t > min(depth, 150.0) || T < 0.06) break;
    vec3 p = ro + rd * t; float h = max(p.y - ground(p.xz), 0.0), s = p.x - frontX(p.z) - keptLean(h), away = max(abs(s) - 1.5, h - 12.0), dt = 0.62 + 0.010 * t;
    if (away > 0.0) dt = max(away * 0.9, 0.6);
    else {
      float u = h / max(flameHeight(p.z) * 1.1, 0.05), y = h * 0.42 - uTime * 2.6; vec2 w = n2(vec3(s * 0.4, y * 0.6, p.z * 0.42));
      float fold = 1.0 - abs(2.0 * n4(vec3(s * 0.55 + w.x * (0.5 + u), y * 0.75, p.z * 0.85 + (w.y - 0.5) * (0.6 + 2.2 * u))) - 1.0) * 3.4;
      float g = clamp(fold + 0.62 * (1.0 - s * s * 0.45) - 1.2 * smoothstep(0.15, 1.15, u + 1.5 * (0.5 - w.x)) - 0.55, 0.0, 1.0), a = 1.0 - exp(-g * 3.0 * dt);
      L += T * a * keptHeat(clamp(0.12 + 0.85 * g + 0.32 * (1.0 - u) * (1.0 - u) - 0.12 * u, 0.0, 1.1)); T *= 1.0 - a;
    }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d);
  vec4 f = lightFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  f = keptSmoke(ro, rd, d, 30); c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(keptCamera(keptEmbers(c, ro, rd, d), pixel)), 1.0);
}
