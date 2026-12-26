// view: wide
// G5 Light from the fire, at dusk: ground, trees and smoke are lit by the front, and trees throw long shadows.
const vec3 FIRE = vec3(1.0, 0.36, 0.08);
// A slow, small change of the light: no flashing.
float breath(float z) { return 0.85 + 0.3 * noise(vec3(z * 0.12, uTime * 1.1, 3.0)); }

// Light of the front on a point: seven lamps along the flames, the nearest one with shadows.
vec3 fireLight(vec3 p, vec3 n) {
  float sum = 0.0;
  for (int i = -3; i <= 3; i++) {
    float z = p.z + float(i) * (4.0 + 1.6 * abs(float(i)));
    float H = flameHeight(z);
    vec3 lamp = vec3(frontX(z) + 0.8, 0.0, z); lamp.y = ground(lamp.xz) + 0.5 * H;
    vec3 d = lamp - p; float r2 = dot(d, d), r = sqrt(r2);
    float l = max(dot(n, d / r) * 0.8 + 0.2, 0.0) * H * 9.0 / (r2 + 12.0) * breath(z);
    if (i == 0 || i == -2 || i == 2) {
      vec4 tree = traceTrees(p + n * 0.25 + d / r * 0.5, d / r, r - 1.5);
      if (tree.x > 0.0) l *= 0.12;
    }
    sum += l;
  }
  return FIRE * sum;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  const float DUSK = 0.88;
  gNight = DUSK;
  float depth; vec3 c = baseScene(ro, rd, depth);
  float far = depth;
  if (depth < 200.0) {
    vec3 p = ro + rd * depth, n = groundNormal(p.xz);
    vec4 hit = traceTrees(ro, rd, depth + 0.5);
    bool tree = hit.x > 0.0 && hit.x < depth + 0.3;
    if (tree) n = normalize(vec3(sign(frontX(p.z) - p.x) * 0.7, 0.35, 0.0) - rd * 0.5);
    gNight = 0.0;                                   // the day picture gives the colour of the thing
    vec3 own = tree ? shadeTree(p, hit) : shadeGround(p);
    gNight = DUSK;
    c += (own * 0.8 + 0.02) * fireLight(p, n);
  }
  // Smoke lit from below, and the shine in the air round the flames.
  float end = min(far, 170.0), dt = end / 28.0, t = dt * hash1(pixel), through = 1.0; vec3 air = vec3(0.0);
  for (int i = 0; i < 28; i++) {
    vec3 p = ro + rd * t;
    float h = p.y - ground(p.xz), dx = p.x - frontX(p.z), dy = h - 3.0;
    float near = 1.0 / (1.0 + 0.022 * (dx * dx + dy * dy));
    float s = smokeDensity(p), stop = exp(-s * dt * 0.11);
    air += through * ((1.0 - stop) * (vec3(0.012, 0.016, 0.028) + FIRE * 1.3 * near * breath(p.z)) + FIRE * near * near * 0.0035 * dt);
    through *= stop; t += dt;
  }
  vec3 withFire = todayFire(c, ro, rd, depth);
  c = withFire * through + air;
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
