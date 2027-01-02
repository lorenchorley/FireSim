import type * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { FuelType, type AtmosphereView, type FuelMap } from '../../../../../src/core/types';
import { AtmosphereSampler } from '../../../../../src/render/atmosphereSampler';
import { fingerprint, lineFire, smokyAir } from '../testRun';
import { FLAMES_VERT } from './plantFlamesGlsl';
import { FAR_VERT, PLANT_VERT } from './plantsGlsl';
import { drawCard, farCard } from './plantParts';
import { BLEND_S, PlantWind } from './plantWind';
import { windPlaces } from './windPlaces';
import { POINTS, ribbonPath, WindRibbons } from './windRibbons';

/** Air with this wind near the ground in the west half and that one in the east half (m/s, towards the east). */
function air(west: number, east = west): AtmosphereView {
  const a = smokyAir();
  for (let k = 0; k < a.surfaceU.length; k++) a.surfaceU[k] = k % a.grid.nx < a.grid.nx / 2 ? west : east;
  return a;
}
const samplerOf = (a: AtmosphereView | null): AtmosphereSampler => new AtmosphereSampler(a, 0, null);

/** The wind towards the east that the shaders read in the cell i of the first row now: the reading of WIND_READ. */
function shown(wind: PlantWind, i: number): number {
  const { data } = (wind.u.uWindMap!.value as THREE.DataTexture).image as unknown as { data: Float32Array };
  const mix = wind.u.uWindMix!.value as number;
  return data[i * 4]! * (1 - mix) + data[i * 4 + 2]! * mix;
}

/** Wind that is on and has seen this air. */
function windOf(a: AtmosphereView | null): PlantWind {
  const wind = new PlantWind();
  wind.setOn(true);
  wind.step(samplerOf(a), 0, false);
  return wind;
}

describe('PlantWind', () => {
  /** What:  each place of the map has the simulated wind of that place.
   *  Why:   all plants would bend alike, also those behind a ridge where the simulated air stands still.
   *  ELI18: The wind is strong in the west and weak in the east. The plants must show this. */
  it('PlantWind gives the wind of each place when the simulated wind is not the same everywhere (H18)', () => {
    // Arrange
    const a = air(12, 2);
    // Act
    const wind = windOf(a);
    // Assert
    expect([shown(wind, 0), shown(wind, a.grid.nx - 1)]).toEqual([12, 2]);
  });

  /** What:  a new wind begins at the wind that is shown.
   *  Why:   every tree would jump each time that the simulation gives a new result.
   *  ELI18: The wind changes from 2 to 10. In the first picture the trees still show 2. */
  it('PlantWind still shows the wind before when a new one has just arrived (H18)', () => {
    // Arrange
    const wind = windOf(air(2));
    // Act
    wind.step(samplerOf(air(10)), 1e-6, false);
    // Assert
    expect(shown(wind, 0)).toBeCloseTo(2, 3);
  });

  /** What:  a third wind that comes during a change begins at the value on the screen.
   *  Why:   with results in quick succession the trees would jump back to the wind before the last one.
   *  ELI18: The wind goes from 2 to 10 and is at 6. A new result comes. The trees go on from 6. */
  it('PlantWind goes on from the middle of a change when the next wind arrives (H18)', () => {
    // Arrange
    const wind = windOf(air(2));
    wind.step(samplerOf(air(10)), BLEND_S / 2, false);
    // Act
    wind.step(samplerOf(air(0)), 1e-6, false);
    // Assert
    expect(shown(wind, 0)).toBeCloseTo(6, 3);
  });

  /** What:  the new wind is there in full after the time of the change.
   *  Why:   the plants would show an old wind for good.
   *  ELI18: The change takes a short time. Then the trees show the new wind. */
  it('PlantWind shows the new wind in full when the time of the change is over (H18)', () => {
    // Arrange
    const wind = windOf(air(2));
    const next = samplerOf(air(10));
    // Act
    for (let t = 0; t < BLEND_S + 0.1; t += 0.05) wind.step(next, 0.05, false);
    // Assert
    expect(shown(wind, 0)).toBe(10);
  });

  /** What:  the gusts travel the way that the simulated wind blows, at its speed.
   *  Why:   waves in the grass could run against the wind, and a trainee would read the wrong direction.
   *  ELI18: The wind blows to the east at 10 m/s. After 2 seconds the gusts are 20 m farther east. */
  it('PlantWind moves the gusts with the mean wind when time goes on (H18)', () => {
    // Arrange
    const a = air(10);
    const wind = windOf(a);
    const sampler = samplerOf(a);
    // Act
    for (let k = 0; k < 20; k++) wind.step(sampler, 0.1, false);
    // Assert
    const shift = wind.u.uGustShift!.value as THREE.Vector2;
    expect([Math.round(shift.x), Math.round(shift.y)]).toEqual([20, 0]);
  });

  /** What:  with a calm picture the clock and the gusts stand still.
   *  Why:   a person who gets ill from movement would still see the trees move.
   *  ELI18: The person asked for a calm picture. Time goes on, but nothing moves. */
  it('PlantWind changes neither clock nor gusts when the picture is calm (H18, calm picture)', () => {
    // Arrange
    const a = air(10);
    const wind = windOf(a);
    const sampler = samplerOf(a);
    const now = (): string => fingerprint([wind.u.uWindClock!.value, (wind.u.uGustShift!.value as THREE.Vector2).toArray()]);
    const before = now();
    // Act
    for (let k = 0; k < 20; k++) wind.step(sampler, 0.1, true);
    // Assert
    expect(now()).toBe(before);
  });

  /** What:  a calm picture asks for no more frames.
   *  Why:   the computer would draw the same picture again and again.
   *  ELI18: Nothing moves. Then the map does not draw new pictures. */
  it('PlantWind says that nothing moves when the picture is calm (H18, calm picture)', () => {
    // Arrange
    const wind = windOf(air(10));
    // Act
    wind.step(samplerOf(air(10)), 0.1, true);
    // Assert
    expect(wind.moving).toBe(false);
  });

  /** What:  the simulated air is the same before and after.
   *  Why:   a look that writes into the result could change the fire.
   *  ELI18: The drawing reads the wind. It must not change the wind. */
  it('PlantWind leaves the simulated air as it is when it takes the wind (rule: a look writes nothing back)', () => {
    // Arrange
    const a = air(7, 3);
    const before = fingerprint(a);
    // Act
    windOf(a);
    // Assert
    expect(fingerprint(a)).toBe(before);
  });
});

describe('the shaders of the plants', () => {
  /** What:  mesh, far picture and crown flames bend with the same function.
   *  Why:   a tree would jump sideways when it changes from a picture to a mesh, and its flames would burn beside it.
   *  ELI18: A tree has more than one drawing. All of them must bend in the same way. */
  it.each([['mesh', PLANT_VERT], ['far picture', FAR_VERT], ['crown flames', FLAMES_VERT]])('the %s of a plant bends with windBend when the wind is on (H18)', (_name, text) => {
    // Arrange
    const main = text.slice(text.indexOf('vec3 windBend('));
    // Act
    const calls = main.split('windBend(').length - 2;
    // Assert
    expect(calls).toBeGreaterThan(0);
  });
});

describe('windPlaces', () => {
  const fire = lineFire();
  const N = fire.grid.nx * fire.grid.ny;
  const fuel = { grid: fire.grid, type: new Uint8Array(N).fill(FuelType.Grassland), canopyCover: new Float32Array(N) } as unknown as FuelMap;
  const burnt = 10 * fire.grid.nx + 3;
  const ahead = 10 * fire.grid.nx + 20;

  /** What:  burnt grass has no waves, grass before the fire has.
   *  Why:   waves would run over black ground where no grass stands.
   *  ELI18: The fire burnt the grass. Burnt grass cannot move in the wind. */
  it('windPlaces has grass only before the fire when a part has burnt (H18)', () => {
    // Arrange
    const time = 3600;
    // Act
    const places = windPlaces(fuel, fire, time);
    // Assert
    expect([places[burnt * 4], places[ahead * 4]]).toEqual([0, 255]);
  });

  /** What:  water and houses give neither leaves nor dust.
   *  Why:   dust would rise from a lake.
   *  ELI18: There is no dry ground on water. No dust comes from it. */
  it('windPlaces has nothing to move when the ground is water (H18)', () => {
    // Arrange
    const water = { ...fuel, type: new Uint8Array(N).fill(FuelType.Water) } as FuelMap;
    // Act
    const places = windPlaces(water, null, 0);
    // Assert
    expect(places.some((v) => v > 0)).toBe(false);
  });
});

describe('drawCard', () => {
  /** What:  the card of a far tree covers the same surface in one part and in three.
   *  Why:   far trees would show half a picture or nothing when H18 is off.
   *  ELI18: A far tree is a flat picture. We draw it with two triangles or with six. The size is the same. */
  it('drawCard covers the whole card in one part and in three when the plants do not bend and when they do (H18)', () => {
    // Arrange
    const card = farCard();
    const at = card.getAttribute('position');
    const index = card.getIndex()!.array;
    const surface = (bends: boolean): number => {
      drawCard(card, bends);
      const { start, count } = card.drawRange;
      let sum = 0;
      for (let i = start; i < start + count; i += 3) {
        const [a, b, c] = [index[i]!, index[i + 1]!, index[i + 2]!];
        sum += ((at.getX(b) - at.getX(a)) * (at.getY(c) - at.getY(a)) - (at.getX(c) - at.getX(a)) * (at.getY(b) - at.getY(a))) / 2;
      }
      return sum;
    };
    // Act
    const both = [surface(false), surface(true)];
    // Assert
    expect(both.map((v) => Math.round(v * 1e6) / 1e6)).toEqual([1, 1]);
  });
});

describe('ribbonPath', () => {
  /** What:  a ribbon goes as far as the simulated wind goes in its time.
   *  Why:   a ribbon that is too quick or goes the wrong way would teach a wrong wind.
   *  ELI18: The wind has 5 m/s to the north. In 6 seconds the ribbon goes 30 m to the north. */
  it('ribbonPath ends where the wind carries it when the wind is steady (G18)', () => {
    // Arrange
    const north = (_x: number, _y: number, out: number[]): void => void ([out[0], out[1]] = [0, 5]);
    // Act
    const path = ribbonPath(100, 200, 2, 6, north, () => 0);
    // Assert
    expect([...path.subarray((POINTS - 1) * 4, (POINTS - 1) * 4 + 2)].map(Math.round)).toEqual([100, 230]);
  });

  /** What:  a ribbon keeps its height over the ground.
   *  Why:   it would go into a slope and be lost, or fly off a ridge.
   *  ELI18: The ground goes up. The ribbon goes up with it. */
  it('ribbonPath stays over the ground when the ground rises (G18)', () => {
    // Arrange
    const east = (_x: number, _y: number, out: number[]): void => void ([out[0], out[1]] = [10, 0]);
    // Act
    const path = ribbonPath(0, 0, 2, 6, east, (x) => x * 0.5);
    // Assert
    const over = Array.from({ length: POINTS }, (_, k) => path[k * 4 + 2]! - path[k * 4]! * 0.5);
    expect(over.every((v) => Math.abs(v - 2) < 1e-3)).toBe(true);
  });
});

describe('WindRibbons', () => {
  const starts = (r: WindRibbons): number[] => [...(r.mesh.geometry.getAttribute('aRibbon').array as Float32Array)];
  const step = (r: WindRibbons, clock: number, serial: number): void => r.step(clock, serial, true, [0, 0, 2], [0, 1], (_x, _y, out) => void ([out[0], out[1]] = [5, 0]), () => 0);

  /** What:  in a calm picture the ribbons stay when nothing is new.
   *  Why:   they would jump to new places although the person asked for no movement.
   *  ELI18: The picture is calm. The ribbons stay where they are. */
  it('WindRibbons keeps its ribbons when the picture is calm and the wind is the same (G18, calm picture)', () => {
    // Arrange
    const r = new WindRibbons({}, 8);
    step(r, 0, 1);
    const before = starts(r);
    // Act
    step(r, 0, 1);
    // Assert
    expect(starts(r)).toEqual(before);
  });
});
