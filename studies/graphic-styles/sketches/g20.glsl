// view: near
// G20 Film camera: sharp at the flames and soft in front, exposure that follows the brightness, glare, long trails of moving sparks, grain.
vec3 film(vec3 x) { // soft shoulder: very bright parts go to yellow-white instead of a flat patch
  x = max(x, 0.0); float l = dot(x, vec3(0.3, 0.6, 0.1)); x = mix(x, vec3(l), smoothstep(1.2, 9.0, l) * 0.55);
  x = (x * (2.51 * x + 0.02)) / (x * (2.43 * x + 0.62) + 0.16); return pow(clamp(x, 0.0, 1.0), vec3(1.0 / 2.2));
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 a, w, r0, dummy; camera(uRes * 0.5, a, w); vec3 u = normalize(cross(w, vec3(0, 1, 0))), v = cross(u, w);
  // A hand holds this camera: small slow drift
  vec2 drift = uRes.y * 0.006 * vec2(noise2(vec2(uTime * 0.7, 1.0)) - 0.5, noise2(vec2(uTime * 0.8, 5.0)) - 0.5);
  vec3 ro, rd; camera(pixel + drift, ro, rd);
  float focus = 16.5, open = 0.11, spin = 6.283 * hash1(pixel + 0.37), d, near = 1e3; vec3 c = vec3(0);
  for (int i = 0; i < 5; i++) { // five places on the lens
    float k = float(i), an = spin + k * 2.39996; vec2 l = open * sqrt((k + 0.5) / 5.0) * vec2(cos(an), sin(an));
    vec3 o = ro + u * l.x + v * l.y, q = normalize(ro + rd * (focus / dot(rd, w)) - o);
    vec3 s = baseScene(o, q, d); s = todayFire(s, o, q, d) ; near = min(near, d); c += min(s, vec3(8.0));
  }
  c /= 5.0;
  float hot = 0.0, all = 0.0; vec2 p = (2.0 * (pixel + drift) - uRes) / uRes.y; vec3 glare = vec3(0);
  for (int i = 0; i < 24; i++) { // glare: light of each flame spread by the lens
    float z = -44.0 + 2.6 * float(i), h = flameHeight(z); if (h < 0.3) continue; vec3 f = vec3(frontX(z) - 0.6, 0.0, z); f.y = ground(f.xz) + 0.4 * h; vec3 e = f - ro; float dz = dot(e, w); if (dz < 1.0) continue;
    vec2 s = 1.75 * vec2(dot(e, u), dot(e, v)) / dz, q = p - s; float size = h / dz, b = size * size * 1.75; all += b;
    glare += b * (vec3(1.0, 0.42, 0.12) * (0.55 / (0.10 + 2.6 * dot(q, q)) ) + vec3(1.0, 0.5, 0.2) * 1.3 * exp(-abs(q.y) * 38.0) * exp(-abs(q.x) * 1.3));
  }
  c = todaySmoke(c, ro, rd, near) + glare * 0.16;
  vec2 px = pixel;
  for (int i = 0; i < 34; i++) { // sparks: the shutter is open while they move, and those near the lens are large and soft
    float k = float(i), r = hash1(vec2(k, 7.0)), T = 3.0 + 3.0 * r, life = fract(r * 7.0 + uTime / T), z = -20.0 + 30.0 * hash1(vec2(k, 9.0)), s = (life - 0.15) * 26.0;
    vec3 e = vec3(frontX(z) + s * (r < 0.3 ? -0.35 : 1.0), 0.0, z + 1.6 * sin(k + uTime)); e.y = ground(e.xz) + 1.0 + (5.0 + 9.0 * r) * sin(PI * life); vec3 vel = vec3(26.0 / T, 0.27 * 26.0 / T + (5.0 + 9.0 * r) * PI / T * cos(PI * life), 1.6 * cos(k + uTime));
    vec3 e0 = e - vel * 0.10 - ro, e1 = e - ro; float d0 = dot(e0, w), d1 = dot(e1, w); if (d0 < 0.8 || d1 < 0.8 || d1 > near) continue;
    vec2 A = 1.75 * vec2(dot(e0, u), dot(e0, v)) / d0, B = 1.75 * vec2(dot(e1, u), dot(e1, v)) / d1, ba = B - A, pa = p - A; float m = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0), q = length(pa - ba * m);
    float blur = 1.75 * open * abs(1.0 / d1 - 1.0 / focus) * 0.9, W = 0.006 + blur; c += mix(vec3(1.5, 0.22, 0.03), vec3(5.0, 2.2, 0.6), 1.0 - life) * (1.0 - smoothstep(W * 0.75, W * 1.1, q)) * min(1.0, 0.00009 / (W * W) + 0.10) * 1.5 * sin(PI * life);
  }
  float expo = mix(0.95, 0.52, smoothstep(0.25, 0.75, all + 0.18 * sin(uTime * 2.0 * PI / 12.0))); // the brighter the flames, the darker the rest
  c *= expo * 1.05; c = mix(c, c * vec3(1.05, 0.97, 0.90), 0.7);
  c *= 1.0 - 0.30 * dot(p * vec2(0.5, 0.75), p * vec2(0.5, 0.75));                                 // darker corners
  vec3 o = film(c); o += (hash1(vec3(pixel, floor(uTime * 12.0))) - 0.5) * 0.035;                    // grain
  colour = vec4(o, 1.0);
}
