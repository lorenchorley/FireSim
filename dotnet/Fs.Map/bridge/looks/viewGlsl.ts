/**
 * Shared shader text of the looks: the view, the light and the place of a pixel. Places are local metres: x east, y north, z above sea level.
 * Every texture is read with an explicit level: a read that needs neighbours inside a loop makes Windows prepare the shader for seconds.
 */
export const FULL_SCREEN_VERT = /* glsl */ `
in vec3 position;
out vec2 vUv;
void main() {
  vUv = position.xy * 0.5 + 0.5;
  gl_Position = vec4(position.xy, 0.0, 1.0);
}
`;

export const VIEW_GLSL = /* glsl */ `
precision highp float;
precision highp int;
precision highp sampler2D;
precision highp sampler3D;
uniform sampler2D uPicture;      // the drawn picture, as the screen shows it
uniform sampler2D uDepth;
uniform mat4 uInvProjection;
uniform mat4 uCameraWorld;
uniform vec3 uCameraPlace;       // local metres
uniform float uVex;              // the ground is drawn this many times as high
uniform float uClock;            // seconds, for movement that is decoration
uniform float uTime;             // shown time of the simulation (s)
uniform float uNight;            // 0 day, 1 night
uniform vec3 uToSun;             // local, unit length
uniform vec3 uSunLight;          // colour times strength
uniform vec3 uSkyLight;
uniform float uLightExposure;
uniform vec3 uFogColour;
uniform float uFogDensity;
uniform float uSmokeNear;        // part of the smoke that is drawn right at the eye
uniform vec3 uSmokeRed;          // 0: sunlight in the smoke keeps its colour; else the power for red, green, blue of what gets through
uniform float uSmokeShade;       // 0: a look puts daylight through smoke on the ground itself, the smoke leaves its own shade out
const float SKY = 1.0e6;         // distance of a pixel that shows no ground

vec3 toLinear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c)); }
vec3 toScreen(vec3 c) { c = clamp(c, 0.0, 1.0); return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c)); }

/** Direction of a pixel (length 1 in the drawn world) and the distance to what it shows. */
vec3 viewRay(vec2 uv, float depth, out float dist) {
  vec4 v = uInvProjection * vec4(uv * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
  v.xyz /= v.w;
  float len = length(v.xyz);
  dist = depth >= 1.0 ? SKY : len;
  vec3 d = mat3(uCameraWorld) * (v.xyz / len);
  return vec3(d.x, -d.z, d.y / uVex);
}
float fogPart(float dist) { float f = dist * uFogDensity; return 1.0 - exp(-f * f); }
`;
