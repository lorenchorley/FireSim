/** Builds the one pass that puts the picture on the screen, from the pieces of the looks that are on (ComposePiece in lookTypes.ts). */
import * as THREE from 'three';
import type { ComposePiece } from './lookTypes';
import { FULL_SCREEN_VERT, VIEW_GLSL } from './viewGlsl';

/** The text of the pass. The depth is written too: embers, arrows and names are drawn after it and must hide behind the ground. */
export function composeText(pieces: readonly ComposePiece[]): string {
  // Two looks may share a reading function: each block of text goes in once.
  const blocks = [...new Set(pieces.map((p) => p.glsl))].join('\n');
  const call = (kind: 'bend' | 'surface' | 'over' | 'finish', line: (f: string) => string): string => pieces.flatMap((p) => (p[kind] ? [line(p[kind])] : [])).join('\n  ');
  return `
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
  ${call('finish', (f) => `c = ${f}(c, uv);`)}
  result = vec4(toScreen(c), 1.0);
  gl_FragDepth = depth;
}
`;
}

export function composeMaterial(pieces: readonly ComposePiece[], view: Record<string, THREE.IUniform>): THREE.RawShaderMaterial {
  return new THREE.RawShaderMaterial({
    glslVersion: THREE.GLSL3,
    vertexShader: FULL_SCREEN_VERT,
    fragmentShader: composeText(pieces),
    uniforms: Object.assign({}, view, ...pieces.map((p) => p.uniforms)) as Record<string, THREE.IUniform>,
    depthTest: true,
    depthFunc: THREE.AlwaysDepth,
    depthWrite: true,
  });
}
