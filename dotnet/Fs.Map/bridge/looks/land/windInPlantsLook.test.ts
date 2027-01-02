import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { FuelType, type FuelMap, type SimSnapshot } from '../../../../../src/core/types';
import { AtmosphereSampler } from '../../../../../src/render/atmosphereSampler';
import type { SceneInside } from '../../air/sceneInside';
import type { LookId } from '../looks';
import { lineFire, smokyAir } from '../testRun';
import { PlantWind } from './plantWind';
import { WindInPlantsLook } from './windInPlantsLook';

/** A map of dry grass with a fire and wind, and the look ready to draw. */
function stage(layers: object = {}) {
  const fire = lineFire();
  const n = fire.grid.nx * fire.grid.ny;
  const fuel = { grid: fire.grid, type: new Uint8Array(n).fill(FuelType.Grassland), canopyCover: new Float32Array(n) } as unknown as FuelMap;
  const v = (value: unknown): THREE.IUniform => ({ value });
  const light = Object.fromEntries(['uVex', 'uExposure', 'uFogColour', 'uFogDensity', 'uSunColour', 'uSunI', 'uSkyAmb', 'uAmbI', 'uTime', 'uClock', 'uHasFire', 'uGlow', 'uGlowXf', 'uGlowGain', 'uSunDir', 'uGroundAmb', 'uMapNight'].map((k) => [k, v(1)]));
  const ground = { mesh: new THREE.Mesh(), material: { fragmentShader: 'x', uniforms: light }, uniforms: { ...light, uOverlayScale: v(new THREE.Vector4()), uPlainBase: v(0), uFireAux: v(null), uFireXf: v(null) } };
  const inside = {
    snap: { time: 3600, fire } as unknown as SimSnapshot, fuel, hf: { heightAt: () => 0 }, sampler: new AtmosphereSampler(smokyAir(), 0, null), scene: new THREE.Scene(), motionQuery: null, heldStill: false, measuring: false, u: light,
    terrainLayer: ground, vegetation: { uniforms: { ...light, uPxPerRad: v(1000) } }, smoke: { uniforms: light },
    layers: { overlay: 'none', zones: false, vegetation: true, canopyStyle: 'natural', crossSection: { enabled: false }, ...layers },
  } as unknown as SceneInside; // prettier-ignore
  const look = new WindInPlantsLook(inside, { uGround: v(null), uGroundPlace: v(null) }, new PlantWind());
  look.setOn(new Set<LookId>(['h18']));
  const renderer = { getContext: () => ({ getExtension: () => null }), compile: () => undefined } as unknown as THREE.WebGLRenderer;
  return { look, renderer };
}

describe('WindInPlantsLook', () => {
  /** What:  waves run over the grass only while no coloured layer is shown.
   *  Why:   a wave makes the ground paler and darker, and a person would read wrong values from the colours of a key (rule 3).
   *  ELI18: Some layers use colours to show numbers. The waves in the grass must not change these colours. */
  it.each([[{}, 1], [{ overlay: 'slope' }, 0], [{ zones: true }, 0], [{ crossSection: { enabled: true } }, 0], [{ canopyStyle: 'coded' }, 0]])('WindInPlantsLook moves the grass only when no coloured layer is shown (rule 3): %j', async (layers, waves) => {
    // Arrange
    const { look, renderer } = stage(layers);
    for (let i = 0; i < 50 && !look.prepare(renderer, new THREE.PerspectiveCamera()); i++) await Promise.resolve();
    // Act
    look.light();
    // Assert
    expect(look.compose.uniforms.h18Waves!.value).toBe(waves);
  });
});
