/** Builds the one pass that puts the picture on the screen, from the pieces of the looks that are on (ComposePiece in lookTypes.ts). */
import * as THREE from 'three';
import type { ComposePiece } from './lookTypes';
import { FULL_SCREEN_VERT, VIEW_GLSL } from './viewGlsl';

export type PassPart = 'all' | 'join' | 'finish';

/**
 * The text of the pass. `all` puts everything on the screen in one pass. When a look has `develop` there are two: `join` leaves
 * out `finish` and keeps what is brighter than the screen, `finish` reads that picture (uJoined). The depth is written too:
 * embers, arrows and names are drawn after it and must hide behind the ground.
 */
export function composeText(pieces: readonly ComposePiece[], part: PassPart = 'all'): string {
  // Two looks may share a reading function: each block of text goes in once.
  const blocks = [...new Set(pieces.flatMap((p) => p.glsl))].join('\n');
  const call = (kind: 'bend' | 'surface' | 'over' | 'finish', line: (f: string) => string): string => pieces.flatMap((p) => (p[kind] ? [line(p[kind])] : [])).join('\n  ');
  if (part === 'finish')
    return `
#define DEVELOPED
${VIEW_GLSL}
uniform sampler2D uJoined;
in vec2 vUv;
out vec4 result;
${blocks}
void main() {
  vec2 uv = vUv;
  vec3 c = textureLod(uJoined, uv, 0.0).rgb;
  ${call('finish', (f) => `c = ${f}(c, uv);`)}
  result = vec4(toScreen(c), 1.0);
  gl_FragDepth = textureLod(uDepth, uv, 0.0).r;
}
`;
  return `
${part === 'join' ? '#define DEVELOPED' : ''}
${VIEW_GLSL}
in vec2 vUv;
out vec4 result;
${blocks}
void main() {
  vec2 uv = vUv;
  float depth = textureLod(uDepth, uv, 0.0).r;
  float dist;
  vec3 way = viewRay(uv, depth, dist);
  ${call('bend', (f) => `uv = ${f}(uv, dist);`)}
  vec3 c = toLinear(textureLod(uPicture, uv, 0.0).rgb);
  if (dist < SKY) {
    vec3 place = uCameraPlace + way * dist;
    ${call('surface', (f) => `c = ${f}(c, place, dist);`)}
  }
  ${call('over', (f) => `c = ${f}(c, uv, dist);`)}
  ${part === 'join' ? '' : call('finish', (f) => `c = ${f}(c, vUv);`)}
  result = vec4(${part === 'join' ? 'c' : 'toScreen(c)'}, 1.0);
  ${part === 'join' ? '' : 'gl_FragDepth = depth;'}
}
`;
}

export function composeMaterial(pieces: readonly ComposePiece[], view: Record<string, THREE.IUniform>, part: PassPart = 'all'): THREE.RawShaderMaterial {
  return new THREE.RawShaderMaterial({
    glslVersion: THREE.GLSL3,
    vertexShader: FULL_SCREEN_VERT,
    fragmentShader: composeText(pieces, part),
    uniforms: Object.assign({}, view, ...pieces.map((p) => p.uniforms)) as Record<string, THREE.IUniform>,
    depthTest: part !== 'join',
    depthFunc: THREE.AlwaysDepth,
    depthWrite: part !== 'join',
  });
}
