// view: near
// G1 Cartoon flames: flat colours, one dark outline, shapes that stretch and bounce.
const float SPACING = 2.1;
// Half width of a flame at height q (0 foot, 1 tip); below 0 above the tip.
float body(float q) { return (1.0 - q) * (1.0 + 2.3 * max(q, 0.0)); }

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = baseScene(ro, rd, depth);
  vec3 side = normalize(vec3(-rd.z, 0.0, rd.x)), face = normalize(vec3(rd.x, 0.0, rd.z));
  float far = depth < 0.0 ? 1e5 : depth;
  float beat = floor(uTime * 15.0) / 15.0;          // drawn by hand: 15 pictures a second
  float dOut = 1e3, dMid = 1e3, dIn = 1e3, near = 30.0;
  for (int i = -16; i <= 16; i++) {
    float id = -7.0 + float(i), r = hash1(vec2(id, 7.3)), r2 = hash1(vec2(id, 2.9));
    float z = (id + 0.5 + 0.5 * (r - 0.5)) * SPACING, x = frontX(z);
    vec3 foot = vec3(x, 0.0, z); foot.y = ground(foot.xz) - 0.3;
    float t = dot(foot - ro, face) / dot(rd, face);
    if (t < 0.5 || t > far + 1.2) continue;
    vec3 p = ro + rd * t - foot;
    float bounce = sin(6.2832 * (beat * (1.0 + 0.5 * r2) + r));
    float big = r2 > 0.55 ? 1.12 : 0.66;
    float H = max(flameHeight(z), 0.01) * big * (1.0 + 0.16 * bounce), W = (0.85 + 0.6 * r) * (big + 0.2) * (1.0 - 0.13 * bounce);
    float q = p.y / H;
    if (q < -0.2 || q > 1.7) continue;
    float h = max(p.y, 0.0);
    float u = dot(p, side) - side.x * (0.12 * h + 0.045 * h * h) - 0.42 * q * sin(q * 5.0 - beat * 7.0 + r * 6.28);
    float slope = 0.8;
    if (H < 0.8) continue;
    float d = (abs(u) - W * body(q)) * slope;
    if (d < dOut) { dOut = d; near = t; }
    dMid = min(dMid, (abs(u) - W * 0.68 * body(q * 1.45 + 0.02)) * slope);
    dIn = min(dIn, (abs(u) - W * 0.38 * body(q * 2.3 + 0.02)) * slope);
    // A drop that jumps off the tip.
    float k = fract(beat * 0.8 + r), size = 0.34 * big * (1.0 - k);
    vec2 drop = vec2(u - 0.3 * sin(r * 40.0), p.y - H * (0.95 + 0.55 * k));
    dOut = min(dOut, length(drop * vec2(1.0, 0.7)) - size);
    dMid = min(dMid, length(drop * vec2(1.0, 0.7)) - size * 0.45);
  }
  float px = 1.2 * max(near, 5.0) / uRes.y, line = max(0.17, 2.2 * px);
  vec3 ink = vec3(0.035, 0.008, 0.012);
  c = mix(c, ink, smoothstep(px, -px, dOut - line));
  c = mix(c, vec3(0.86, 0.09, 0.015), smoothstep(px, -px, dOut));
  c = mix(c, vec3(1.0, 0.36, 0.015), smoothstep(px, -px, dMid));
  c = mix(c, vec3(1.0, 0.82, 0.16), smoothstep(px, -px, dIn));
  c = todaySmoke(c, ro, rd, depth);
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
