// scene: land
// view: above
// J20 Real picture with training lines. Orange: the front now, the application's own colour for it. Pale: where it was, on burnt
// ground. White dashes: where it may be next.
float landArrival(vec2 xz) { // without the finest noise: a line has to be calm
  if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -400.0;
  float t = loopT(), go = t < 10.5 ? t : 10.5 * (1.0 - smoothstep(10.5, 12.0, t)); return gFireTime + go - textureLod(uBurn, xz / 6400.0, 0.0).r + 1.6 * (n1(vec3(xz * 0.012, 1.0)) - 0.5);
}
float line(float v, float w, float wide) { return 1.0 - smoothstep(wide * w, (wide + 1.0) * w, abs(v)); } // v in seconds, w seconds for one pixel
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 c = landBase(ro, rd, LAND_SUN, LAND_LIGHT, d);
  vec4 f = landFire(ro, rd, d), s = landSmoke(ro, rd, d, LAND_WIND, 0.8, 36); c = c * (1.0 - f.a) + f.rgb; c = toneMap(c * (1.0 - s.a * 0.8) + s.rgb * 0.8);
  if (d < 6000.0) {
    vec3 p = ro + rd * d; vec2 e = vec2(6.0, 0.0); float a = landArrival(p.xz), px = d / (0.8 * uRes.y), slope = length(vec2(landArrival(p.xz + e) - landArrival(p.xz - e), landArrival(p.xz + e.yx) - landArrival(p.xz - e.yx))) / 12.0;
    float w = clamp(slope * px * 1.25, 0.02, 3.0), show = 1.0 - 0.45 * s.a, go = a - loopT(); // lines of the past stay where they are
    float k = go > -1.0 ? line(mod(gFireTime - go + 3.0, 9.0) - 4.5, w, 0.35) * step(4.0, a) : 0.0;
    c = mix(c, vec3(0.86, 0.80, 0.70), 0.85 * k * show * (1.0 - smoothstep(1.5, 3.0, w)));
    float dash = smoothstep(0.42, 0.50, abs(fract(atan(p.z - 3150.0, p.x - 2750.0) * 26.0) - 0.5) + 0.20), next = line(a + 12.0, w, 0.45);
    c = mix(c, vec3(1.0), 0.90 * next * dash * show);
    c = mix(c, vec3(1.0, 0.98, 0.95), 0.10 * smoothstep(-12.0, -11.8, a) * step(a, 0.0) * show);        // the ground between now and next, a little lighter
    k = line(a, w, 1.0); c = mix(c, vec3(1.0, 0.42, 0.08), max(k, 0.35 * line(a, w, 3.0)) * mix(show, 1.0, 0.5));
  }
  colour = vec4(c, 1.0);
}
