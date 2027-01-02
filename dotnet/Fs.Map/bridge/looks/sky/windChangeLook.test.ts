import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneInside } from '../../air/sceneInside';
import { FuelType, type WeatherSeries } from '../../../../../src/core/types';
import type { LookFields } from '../fields';
import { WindChangeLook } from './windChangeLook';

/** The wind turns from 310 to 230 degrees two hours after the start; everything is dry grass. */
function stage(time: number, layers: object = {}) {
  const n = 16;
  const grid = { nx: 4, ny: 4, cellSize: 60, x0: 0, y0: 0 };
  const from = time < 7200 ? 310 : 230;
  const a = (from * Math.PI) / 180;
  const snap = {
    time, moisture: new Float32Array(n).fill(5), fire: { grid, arrivalTime: new Float32Array(n).fill(Infinity) },
    fireWind: { grid, u: new Int16Array(n).fill(-1200 * Math.sin(a)), v: new Int16Array(n).fill(-1200 * Math.cos(a)), block: 2, time },
    stats: { weather: { windSpeed10: 12, windDir10: from, windGust10: 21.6 } },
  }; // prettier-ignore
  const inside = { snap, fuel: { grid, type: new Uint8Array(n).fill(FuelType.Grassland), canopyCover: new Float32Array(n) }, layers: { overlay: 'none', zones: false, vegetation: true, canopyStyle: 'real', ...layers } } as unknown as SceneInside;
  const series = { hours: [0, 7199, 7200, 14400].map((t) => ({ time: t * 1000, windSpeed10: 12, windDir10: t < 7200 ? 310 : 230 })) } as unknown as WeatherSeries;
  const look = new WindChangeLook({ noiseReady: () => true } as unknown as LookFields, () => ({ series, start: 0 }));
  look.light({} as Record<string, THREE.IUniform>, inside);
  return look.compose.uniforms.uDustOn!.value as number;
}

describe('WindChangeLook', () => {
  /** What:  the look draws nothing five minutes before the change, and draws after it.
   *  Why:   a trainee would see the change at another time than the fire feels it.
   *  ELI18: Before the change there is no dust. After the change there is dust. */
  it('WindChangeLook draws only when the simulated change has come (rule 2)', () => {
    // Arrange
    const times = [6900, 7500];
    // Act
    const on = times.map((t) => stage(t));
    // Assert
    expect(on).toEqual([0, 1]);
  });

  /** What:  while a coloured layer is shown there is no dust (GRAPHICS.md rule 3).
   *  Why:   dust over the ground would change colours that have a key, and a trainee would read a wrong number.
   *  ELI18: The colours of the map have a meaning. The dust must not lie over these colours. */
  it.each([[{ overlay: 'slope' }], [{ zones: true }], [{ canopyStyle: 'coded' }]])('WindChangeLook draws nothing when a coloured layer is shown (rule 3): %j', (layers) => {
    // Arrange
    const afterChange = 7500;
    // Act
    const on = stage(afterChange, layers);
    // Assert
    expect(on).toBe(0);
  });
});
