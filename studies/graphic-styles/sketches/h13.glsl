// view: rock
// still: 8.5
// H13 Falling ash: grey flakes sink, turn and settle, until grass and rock are pale. The ash goes away again at the end of the 12 s.

void mainImage(out vec4 colour, in vec2 pixel) {
  float now = loopT(), lie = smoothstep(0.0, 8.5, now) * (1.0 - smoothstep(10.4, 12.0, now));
  gSunTint = vec3(0.62, 0.56, 0.52);                                           // the sun is weak behind the smoke
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), P = ro + rd * depth;
  float bright = dot(c, vec3(0.3, 0.55, 0.15)); vec3 grey = vec3(0.47, 0.42, 0.365);
  if (depth < 200.0) {
    bool land = abs(P.y - ground(P.xz)) < 0.06 + 0.004 * depth;
    float n = n4(vec3(P.xz * 0.32, 1.5)), m = n1(P * 5.0), flat_ = land ? smoothstep(0.66, 0.90, groundNormal(P.xz).y) : 0.45;
    float a = smoothstep(0.0, 0.40, lie * 1.25 + 0.55 * (n - 0.5) + 0.35 * (m - 0.5) - 0.22) * flat_;
    if (land) a *= 1.0 - 0.70 * smoothstep(0.50, 0.68, 0.55 * n1(vec3(P.x * 25.0, 7.0, P.z * 10.0)) + 0.45 * n4(P * 0.9)); // dry grass still stands through it
    vec3 ash = vec3(1.02, 0.93, 0.83) * (0.09 + 0.82 * bright) * (0.82 + 0.36 * m);
    c = mix(c, ash, 0.88 * a);
    if (land) { float bit = n1(vec3(P.xz * 11.0, 2.5)); c *= 1.0 - 0.45 * a * smoothstep(0.80, 0.88, bit); }   // single dark flakes in the pale layer
  }
  vec4 f = keptFire(ro, rd, depth, 16); c = c * (1.0 - f.a) + f.rgb;
  c = mix(c, grey, 1.0 - exp(-min(depth, 400.0) * 0.0105));                    // dull air

  // Flakes: 22 upright sheets, each with its own squares.
  vec2 right = vec2(0.906, 0.424); float px = 1.25 / uRes.y;
  for (int i = 21; i >= 0; i--) {
    float k = float(i), d = 0.9 * pow(1.165, k), size = 0.42 + 0.10 * d;
    if (d > depth) continue;
    vec3 p = ro + rd * d; float fall = (0.42 + 0.20 * hash1(vec2(k, 1.0))) * uTime;
    vec2 g = vec2(dot(p.xz, right) + 0.30 * sin(uTime * 0.52 + k) + k * 3.7, p.y + fall) / size, id = floor(g);
    float r = hash1(id + k * 17.0), q = hash1(id + k * 17.0 + 5.3); if (r < 0.42) continue;
    float turn = uTime * (0.9 + 1.6 * q) + r * 60.0, spin = uTime * (r - 0.7) * 2.0 + q * 40.0;
    vec2 v = (g - id - 0.5 - 0.24 * vec2(sin(turn * 0.6), cos(q * 50.0))) * size; v = mat2(cos(spin), -sin(spin), sin(spin), cos(spin)) * v;
    float R = 0.014 + 0.024 * q * q, thin = 0.25 + 0.75 * abs(cos(turn)); v.y /= thin;                         // it turns: from flat to edge
    float edge = R * (0.75 + 0.7 * n1(vec3(v / R * 1.3 + 20.0 * r, k))), l = length(v), soft = max(px * d, R * (d < 1.6 ? 0.35 : 0.08));
    float a = (1.0 - smoothstep(edge - soft * 0.5, edge + soft * 0.5, l)) * min(1.0, R / (0.8 * px * d));
    float face = 0.5 + 0.5 * sin(turn + 0.8);
    vec3 col = mix(vec3(0.13, 0.122, 0.118), vec3(0.74, 0.72, 0.69), smoothstep(0.1, 0.7, face) * (0.55 + 0.45 * n1(vec3(v / R * 3.0, r * 30.0))));
    c = mix(c, mix(col, grey, 1.0 - exp(-d * 0.03)), a * 0.95);
  }
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
