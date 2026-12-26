// view: ground
// H8 Sunbeams through smoke: a low sun behind a tree; leaves and gaps throw beams and shadows into the smoke.

void mainImage(out vec4 colour, in vec2 pixel) {
  gSun = normalize(vec3(-1.06, 0.40, -1.50)); gSunTint = vec3(1.15, 0.80, 0.52);
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), sun = gSun;
  vec4 f = keptFire(ro, rd, depth, 24); c = c * (1.0 - f.a) + f.rgb;
  c = keptEmbers(c, ro, rd, depth);

  vec3 A = normalize(cross(sun, vec3(0.0, 1.0, 0.0))), B = cross(A, sun);           // the plane that the sun looks at
  vec3 crown = vec3(4.5, ground(vec2(4.5, -14.5)) + 9.0, -14.5);                    // the large tree on the right
  float mu = max(dot(rd, sun), 0.0), phase = 0.05 + 0.20 * pow(mu, 3.0) + 0.55 * pow(mu, 20.0);
  float far = min(depth, 75.0), T = 1.0, jit = hash1(pixel), t = 0.0; vec3 L = vec3(0.0);
  for (int i = 0; i < 44; i++) {
    float dt = 0.45 + 0.055 * t;
    if (t > far || T < 0.03) break;
    dt = min(dt, far - t + 0.01);
    vec3 p = ro + rd * (t + dt * jit), q = p - crown;
    float a = dot(q, A), b = dot(q, B), along = dot(q, sun), sway = 0.12 * sin(uTime * 1.05);
    // Shadow of the crown, with holes between the leaves, and of its trunk.
    float r = length(vec2(a, b * 1.15)) / 4.6, leaves = n1(vec3(a * 1.15 + sway, b * 1.15, 3.5));
    float dark = (1.0 - smoothstep(0.55, 1.05, r + 0.9 * (leaves - 0.5))) * smoothstep(0.36, 0.50, leaves + 0.25 * (1.0 - r));
    dark = max(dark, (1.0 - smoothstep(0.18, 0.42, abs(a - 0.1))) * step(b, 0.0)) * smoothstep(1.0, -1.0, along);
    // Other trees up the valley: wide beams.
    float other = smoothstep(0.40, 0.56, n1(vec3(a * 0.62 + sway * 0.4, b * 0.80, 20.5)));
    float sunlit = (1.0 - dark) * (1.0 - 0.92 * other);
    float h = p.y - 0.27 * p.x, n = n4(p * vec3(0.055, 0.09, 0.055) - vec3(0.0555, 0.0, 0.0) * uTime);
    float d = (0.012 + 0.036 * smoothstep(0.34, 0.66, n)) * (1.0 - 0.6 * smoothstep(7.0, 22.0, h));
    float s = 1.0 - exp(-d * dt);
    L += T * s * (vec3(4.6, 2.55, 1.05) * phase * sunlit + vec3(0.050, 0.048, 0.055) + vec3(0.7, 0.16, 0.02) * exp(-abs(p.x + 1.0) / 4.0 - max(h, 0.0) / 5.0));
    T *= 1.0 - s; t += dt;
  }
  c = c * T + L;
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
