/** G20 [film camera]: the small pictures (glare, brightness) and the last step. All colours are linear; 1 is the brightest that a screen shows. */

const HEAD = /* glsl */ `
precision highp float;
precision highp sampler2D;
uniform sampler2D uFrom;
uniform vec2 uTexel;             // size of one point of uFrom
in vec2 vUv;
out vec4 result;
`;

/** First step, to a quarter of the side: what is brighter than the screen (red, green, blue), and the brightness of the picture (alpha, square root). */
export const BRIGHT_FRAG = /* glsl */ `${HEAD}
uniform bool uFires;             // the simulation has flames now
vec4 part(vec2 uv) {
  vec3 c = min(textureLod(uFrom, uv, 0.0).rgb, vec3(6.0));
  float most = max(c.r, max(c.g, c.b));
  // Flames with volume are brighter than the screen. Today's flames end at its white: there the colour of fire tells them apart.
  float over = max(most - 1.05, 0.0);
  float today = uFires ? 0.45 * smoothstep(0.80, 1.0, c.r) * smoothstep(0.35, 0.75, c.r - c.b) : 0.0;
  float light = dot(c, vec3(0.2126, 0.7152, 0.0722));
  return vec4(c * max(over, today) / max(most, 0.001), sqrt(light));
}
void main() {
  result = 0.25 * (part(vUv + uTexel * vec2(-1.0, -1.0)) + part(vUv + uTexel * vec2(1.0, -1.0)) + part(vUv + uTexel * vec2(-1.0, 1.0)) + part(vUv + uTexel));
}
`;

/** Half the side again. */
export const DOWN_FRAG = /* glsl */ `${HEAD}
void main() {
  vec2 o = uTexel;
  result = 0.25 * (textureLod(uFrom, vUv + vec2(-o.x, -o.y), 0.0) + textureLod(uFrom, vUv + vec2(o.x, -o.y), 0.0) + textureLod(uFrom, vUv + vec2(-o.x, o.y), 0.0) + textureLod(uFrom, vUv + o, 0.0));
}
`;

/** Back up: the wide glare, blurred once more, on the narrower one of this size. */
export const UP_FRAG = /* glsl */ `${HEAD}
uniform sampler2D uHere;
void main() {
  vec2 o = uTexel;
  vec3 wide = 0.25 * textureLod(uFrom, vUv, 0.0).rgb;
  wide += 0.125 * (textureLod(uFrom, vUv + vec2(o.x, 0.0), 0.0).rgb + textureLod(uFrom, vUv - vec2(o.x, 0.0), 0.0).rgb + textureLod(uFrom, vUv + vec2(0.0, o.y), 0.0).rgb + textureLod(uFrom, vUv - vec2(0.0, o.y), 0.0).rgb);
  wide += 0.0625 * (textureLod(uFrom, vUv + o, 0.0).rgb + textureLod(uFrom, vUv - o, 0.0).rgb + textureLod(uFrom, vUv + vec2(o.x, -o.y), 0.0).rgb + textureLod(uFrom, vUv + vec2(-o.x, o.y), 0.0).rgb);
  result = vec4(mix(textureLod(uHere, vUv, 0.0).rgb, wide, 0.62), 1.0);
}
`;

/** Darkest and lightest exposure (stops), the change per second that is never passed, and how fast it follows (s). */
export const EXPOSURE = { least: -0.9, most: 0.4, perSecond: 0.35, follow: 2.5 } as const;

/** One point: the exposure in stops. It goes toward what the picture asks for, never faster than EXPOSURE.perSecond. */
export const ADAPT_FRAG = /* glsl */ `${HEAD}
uniform sampler2D uBefore;
uniform float uDt;               // seconds; below 0: no picture before this one
void main() {
  float sum = 0.0, all = 0.0;
  for (int j = 0; j < 5; j++) for (int i = 0; i < 7; i++) {
    vec2 p = (vec2(float(i), float(j)) + 0.5) / vec2(7.0, 5.0), q = p * 2.0 - 1.0;
    float w = 1.0 - 0.35 * dot(q, q);
    sum += w * textureLod(uFrom, p, 0.0).a;
    all += w;
  }
  // A fifth of white is an ordinary day: there the picture is left as it is. The mean of the square roots lets flames that fill
  // half of a night picture count: the camera closes for them, although the sky is black.
  float mean = sum / all;
  float wish = clamp(-0.65 * log2((mean * mean + 0.004) / 0.20), ${EXPOSURE.least.toFixed(2)}, ${EXPOSURE.most.toFixed(2)});
  float before = textureLod(uBefore, vec2(0.5), 0.0).r;
  float most = ${EXPOSURE.perSecond.toFixed(2)} * uDt;
  float now = uDt < 0.0 ? wish : before + clamp((wish - before) * (1.0 - exp(-uDt / ${EXPOSURE.follow.toFixed(1)})), -most, most);
  result = vec4(now, 0.0, 0.0, 1.0);
}
`;

export const FILM_GLSL = /* glsl */ `
uniform bool uG20On;
uniform sampler2D uG20Glare;
uniform sampler2D uG20Exposure;
uniform float uG20Tick;          // number of the grain picture
float g20Hash(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yzx + 33.33); return fract((p.x + p.y) * p.z); }
vec3 g20Finish(vec3 c, vec2 uv) {
  // Off (a coloured layer is shown): what the screen can show stays as it is, to the last step.
  if (!uG20On) return c / max(1.0, max(c.r, max(c.g, c.b)));
  c += textureLod(uG20Glare, uv, 0.0).rgb * 0.45;
  c *= exp2(textureLod(uG20Exposure, vec2(0.5), 0.0).r);
  vec2 p = uv * 2.0 - 1.0;
  c *= 1.0 - 0.13 * dot(p, p);
  // Film: a little more contrast round the middle, then a soft end. Very bright flames go to a pale yellow instead of a flat patch.
  c = 0.2 * pow(max(c, 0.0) / 0.2, vec3(1.10));
  float light = dot(c, vec3(0.3, 0.6, 0.1));
  c = mix(c, vec3(light) * vec3(1.14, 1.0, 0.70), 0.35 * smoothstep(1.4, 6.0, light));
  c = min(c, vec3(0.62)) + 0.42 * (1.0 - exp(-max(c - 0.62, 0.0) / 0.42));
  float grain = g20Hash(vec3(gl_FragCoord.xy, uG20Tick)) - 0.5;
  return max(c * (1.0 + 0.060 * grain) + 0.0012 * grain, 0.0);
}
`;

