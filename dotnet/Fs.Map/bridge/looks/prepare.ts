import type * as THREE from 'three';

/**
 * Prepares the programs of a scene beside the drawing. Where the browser cannot do that (no KHR_parallel_shader_compile),
 * three.js would prepare them at once and write a warning on the console for each look; here it is the same without the warning.
 * `target`: where the scene will be drawn when that is not the screen or the picture of lookHost.ts. three.js makes another program for
 * a target with other colours: prepared for the screen, it would be made again at the first drawing, and the page would wait for it.
 */
export function prepareShaders(renderer: THREE.WebGLRenderer, scene: THREE.Scene, camera: THREE.Camera, target: THREE.WebGLRenderTarget | null = null): Promise<unknown> {
  const before = target && renderer.getRenderTarget();
  if (target) renderer.setRenderTarget(target);
  try {
    if (renderer.getContext().getExtension('KHR_parallel_shader_compile')) return renderer.compileAsync(scene, camera);
    renderer.compile(scene, camera);
    return Promise.resolve();
  } finally {
    if (target) renderer.setRenderTarget(before);
  }
}
