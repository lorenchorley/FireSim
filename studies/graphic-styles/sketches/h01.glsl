// view: wide
// H1 Crown fire: where trees stand, the fire climbs into the crowns and becomes a wall about twice as high as the trees.
vec4 crownFire(vec3 ro, vec3 rd, float depth) {
  float t = 14.0 + 0.5 * hash1(gl_FragCoord.xy), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 48; i++) {
    if (t > min(depth, 150.0) || T < 0.03) break;
    vec3 p = ro + rd * t; float x = p.x - frontX(p.z), h = max(p.y - ground(p.xz), 0.0), wood = 1.0 - smoothstep(-9.0, 4.0, p.z);
    float H = flameHeight(p.z) * (1.0 + 0.7 * wood) + wood * frontMask(p.z) * (8.0 + 14.0 * n1(vec3(p.z * 0.17, uTime * 0.45, 2.0)));
    float wide = mix(1.0, 2.3, wood), s = (x - 0.24 * h - 0.012 * h * h) / wide;
    // A tree ahead of the front that has caught fire: a torch round its crown.
    vec2 base; float tall;
    if (treeAt(floor(p.xz / CELL), base, tall)) {
      float ahead = base.x - frontX(base.y), lit = (1.0 - smoothstep(5.0, 15.0, ahead)) * step(-4.0, ahead) * frontMask(base.y), r = length(p.xz - base - vec2(0.16 * h, 0.0)) / 1.7;
      if (lit > 0.0 && r < abs(s)) { s = r; H = max(H, tall * 2.0 * lit); }
    }
    float away = max((abs(s) - 1.9) * wide, h - H * 1.25), dt = 0.34 + 0.0045 * t;
    if (away > 0.0) dt = max(away * 0.7, 0.45);
    else { float heat, g = keptGas(s, h * 0.55, p.z * 0.55, max(H, 0.1) * 0.55, heat), a = 1.0 - exp(-g * 2.4 * dt); L += T * a * keptHeat(heat); T *= 1.0 - a; }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd); gGlow = 2.4;
  vec3 c = keptBase(ro, rd, d);
  vec4 f = crownFire(ro, rd, d), s = keptSmoke(ro, rd, d, 30);
  c = c * (1.0 - s.a) + s.rgb; c = c * (1.0 - f.a) + f.rgb;      // the tall flames stand on this side of the smoke
  colour = vec4(toneMap(keptCamera(keptEmbers(c, ro, rd, d), pixel)), 1.0);
}
