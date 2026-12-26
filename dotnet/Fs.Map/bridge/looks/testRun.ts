/** Small hand-made fires and air for the tests of the looks. */
import { BurnState, type AtmosphereView, type FireField } from '../../../../src/core/types';

/** A fire that came from the west at `ros` m/s: at `now` it has reached the column `reached`; the cells before `out` have burnt out. */
export function lineFire(opts: { n?: number; cell?: number; ros?: number; reached?: number; out?: number; now?: number } = {}): FireField {
  const { n = 24, cell = 20, ros = 0.2, reached = 14, out = 6, now = 3600 } = opts;
  const N = n * n;
  const fire: FireField = {
    grid: { nx: n, ny: n, cellSize: cell, x0: 100, y0: -300, origin: { lat: -33.7, lon: 150.3 } } as FireField['grid'],
    arrivalTime: new Float32Array(N).fill(Infinity), burnState: new Uint8Array(N), ros: new Float32Array(N), intensity: new Float32Array(N),
    flameHeight: new Float32Array(N), spreadDir: new Float32Array(N).fill(90), driver: new Uint8Array(N), phase: new Uint8Array(N),
  }; // prettier-ignore
  for (let j = 4; j < n - 4; j++) {
    for (let i = 1; i <= reached; i++) {
      const k = j * n + i;
      fire.arrivalTime[k] = now - ((reached - i) * cell) / ros;
      fire.burnState[k] = i < out ? BurnState.BurntOut : BurnState.Burning;
      fire.ros[k] = ros;
      fire.intensity[k] = 4000;
      fire.flameHeight[k] = 6;
    }
  }
  return fire;
}

/** Air of 10 x 12 columns and 8 flat levels with a block of smoke over the middle. */
export function smokyAir(amount = 6e-4): AtmosphereView {
  const nx = 12;
  const ny = 10;
  const nz = 8;
  const n = nx * ny * nz;
  const zero = (): Float32Array => new Float32Array(n);
  const air: AtmosphereView = {
    grid: { nx, ny, cellSize: 100, x0: 0, y0: 0, origin: { lat: -33.7, lon: 150.3 } } as AtmosphereView['grid'],
    nz, levels: Float32Array.from({ length: nz }, (_, l) => 50 + l * 100), terrainHeight: new Float32Array(nx * ny), layout: 'flat', baseM: 600,
    surfaceU: new Float32Array(nx * ny), surfaceV: new Float32Array(nx * ny), u: zero(), v: zero(), w: zero(), thetaAnomaly: zero(), smoke: zero(),
  }; // prettier-ignore
  for (let l = 1; l <= 3; l++) for (let j = 4; j <= 5; j++) for (let i = 5; i <= 6; i++) air.smoke[(l * ny + j) * nx + i] = amount;
  return air;
}

/** The bytes of every array of a value, one after the other, as text: equal before and after means that nothing was written. */
export function fingerprint(value: unknown): string {
  let h = 2166136261;
  let count = 0;
  const walk = (v: unknown): void => {
    if (ArrayBuffer.isView(v)) {
      for (const b of new Uint8Array(v.buffer, v.byteOffset, v.byteLength)) {
        h = Math.imul(h ^ b, 16777619);
        count++;
      }
    } else if (v && typeof v === 'object') Object.values(v).forEach(walk);
    else for (const c of String(v)) h = Math.imul(h ^ c.charCodeAt(0), 16777619);
  };
  walk(value);
  return `${count}:${h >>> 0}`;
}
