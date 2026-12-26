// view: near
// G6 Hot air: the view trembles above and behind the front. The flames are today's.
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; baseScene(ro, rd, depth);
  float far = depth < 0.0 ? 250.0 : min(depth, 250.0);
  float t = 1.0, hot = 0.0, where = 0.0; vec2 bend = vec2(0.0);
  for (int i = 0; i < 40; i++) {
    if (t > far) break;
    vec3 p = ro + rd * t;
    float h = p.y - ground(p.xz);
    float s = p.x - frontX(p.z) - 0.16 * h - 0.02 * h * h, wide = 2.0 + 0.16 * h;
    float away = max(abs(s) - wide * 1.6, h - 30.0);
    if (away > 0.0) { t += max(away * 0.7, 0.4); if (h > 60.0 && rd.y > 0.0) break; continue; }
    float dt = 0.8 + 0.004 * t;
    float m = exp(-s * s / (wide * wide)) * smoothstep(0.0, 3.0, h) * exp(-max(h - 8.0, 0.0) * 0.09) * dt;
    // Rising cells of hot air: large ones low down, with small ones on them.
    vec3 q = vec3(p.x * 0.7, h * 0.5 - uTime * 2.2, p.z * 0.7);
    vec2 w = vec2(noise(q), noise(q + 31.0)) - 0.5;
    w += 0.6 * (vec2(noise(q * 2.3 + 7.0), noise(q * 2.3 + 53.0)) - 0.5);
    bend += w * m; hot += m; where = t;
    t += dt;
  }
  float size = uRes.y / 360.0;
  vec2 shift = bend * vec2(5.0, 3.2) * size;
  vec3 c = today(clamp(pixel + shift, vec2(1.0), uRes - 1.0));
  colour = vec4(toneMap(c), 1.0);
}
