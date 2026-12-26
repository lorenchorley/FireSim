// view: ground
// G10 Inside the smoke: haze that drifts past, an orange sun, a short view, the fire as a glow.

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  // The flames have no depth of their own: find where the eye ray meets the front, to put the right amount of smoke before them.
  float tf = 1e4;
  if (rd.x < -0.02) { tf = (-1.0 - ro.x) / rd.x; for (int i = 0; i < 2; i++) tf = (frontX(clamp(ro.z + rd.z * tf, -45.0, 20.0)) - ro.x) / rd.x; }
  vec3 fire = todayFire(vec3(0.0), ro, rd, depth) + todayEmbers(vec3(0.0), ro, rd, depth);
  bool sky = depth <= 0.0 || depth > 900.0;
  float far = sky ? 260.0 : min(depth, 260.0);

  vec3 sun = sunDir();
  float mu = max(dot(rd, sun), 0.0);
  vec3 haze = mix(vec3(0.045, 0.028, 0.018), vec3(0.115, 0.052, 0.022), 0.5 + 0.5 * rd.y);
  haze += vec3(1.0, 0.33, 0.05) * (0.09 * pow(mu, 5.0) + 0.22 * pow(mu, 50.0));

  // Steps grow with distance: fine banks of smoke near the eye, coarse ones far away.
  float jit = hash1(pixel + 0.5), T = 1.0, Tf = 1.0, t = 0.0;
  vec3 L = vec3(0.0);
  for (int i = 0; i < 26; i++) {
    float dt = 0.7 + t * 0.16;
    if (t >= far) break;
    dt = min(dt, far - t);
    vec3 p = ro + rd * (t + dt * jit);
    float bank = fbm(p * vec3(0.075, 0.13, 0.075) - vec3(uTime * 0.40, uTime * 0.06, 0.0), 3);
    float d = 0.018 + 0.095 * smoothstep(0.38, 0.68, bank);
    float a = 1.0 - exp(-d * dt);
    float gx = p.x - frontX(p.z), gy = p.y - ground(p.xz) - 3.0;
    vec3 glow = vec3(1.5, 0.36, 0.04) * exp(-sqrt(gx * gx + gy * gy) / 7.5);
    L += T * a * (haze * (0.35 + 1.3 * bank) + glow);
    T *= 1.0 - a;
    t += dt;
    if (t < tf) Tf = T;
  }
  if (sky) c = haze * 0.9;                                        // no blue left
  c = c * T + L + fire * (0.12 + 0.88 * Tf) * vec3(1.0, 0.62, 0.35);
  if (sky) {                                                      // the sun as a dull disc
    float disc = smoothstep(0.99900, 0.99925, dot(rd, sun));
    c = mix(c, vec3(4.5, 0.75, 0.04), disc * (0.65 + 0.35 * smoothstep(0.0, 0.06, T)));
  }

  // Ash that falls past the eye: three sheets of cells.
  for (int k = 0; k < 3; k++) {
    float dist = 2.0 + 2.5 * float(k);
    if (dist > far) break;
    vec3 p = ro + rd * dist - vec3(uTime * 1.5, -uTime * 0.5, 0.0);
    vec2 g = vec2(p.x + p.z * 0.9, p.y) * 2.2, id = floor(g);
    vec2 h = vec2(hash1(id + float(k) * 31.0), hash1(id + 7.0 + float(k) * 31.0));
    if (h.x > 0.90) {
      vec2 q = fract(g) - 0.25 - 0.5 * vec2(h.y, fract(h.y * 7.0));
      float spin = uTime * (1.0 + h.y) + h.y * 40.0;
      q = mat2(cos(spin), -sin(spin), sin(spin), cos(spin)) * q;
      c = mix(c, vec3(0.26, 0.19, 0.15), 0.8 * (1.0 - smoothstep(0.035, 0.06, length(q * vec2(1.0, 2.4)))));
    }
  }
  colour = vec4(toneMap(c), 1.0);
}
