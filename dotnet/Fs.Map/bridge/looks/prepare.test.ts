import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { prepareShaders } from './prepare';

describe('prepareShaders', () => {
  /** What:  the place that is set for drawing while the programs of a scene for a picture are prepared, and after it.
   *  Why:   three.js makes one program for the screen and another for a picture: the wrong one would be prepared, and the page would stop at the first drawing.
   *  ELI18: A drawing program belongs to the place where it draws. We must prepare the program for the correct place. */
  it('prepareShaders prepares for the picture and puts the old place back when a target is given', async () => {
    // Arrange
    const target = new THREE.WebGLRenderTarget(4, 4);
    const seen: unknown[] = [];
    let now: unknown = null;
    const renderer = {
      getContext: () => ({ getExtension: () => ({}) }),
      getRenderTarget: () => now,
      setRenderTarget: (t: unknown) => void (now = t),
      compileAsync: () => (seen.push(now), Promise.resolve()),
    } as unknown as THREE.WebGLRenderer;
    // Act
    await prepareShaders(renderer, new THREE.Scene(), new THREE.PerspectiveCamera(), target);
    // Assert
    expect([...seen, now]).toEqual([target, null]);
  });
});
