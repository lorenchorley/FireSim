import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import { VolumeLook } from './volumeLook';

/** The look without a graphics card. Its programs are prepared only when the test calls `finish`. */
function volume() {
  const waiting: (() => void)[] = [];
  const renderer = { getContext: () => ({ getExtension: () => ({}) }), compileAsync: () => new Promise<void>((done) => waiting.push(done)) } as unknown as THREE.WebGLRenderer;
  const view = { uStill: { value: new THREE.Vector2() } };
  const look = new VolumeLook(view, { noiseReady: () => true, u: {} } as unknown as LookFields);
  const camera = new THREE.PerspectiveCamera();
  return {
    look,
    choose: (...ids: LookId[]) => look.setOn(new Set(ids)),
    prepare: () => look.prepare(renderer, camera),
    finish: async () => {
      for (const done of waiting.splice(0)) done();
      await new Promise((r) => setTimeout(r, 0));
    },
    asked: () => waiting.length,
  };
}

describe('VolumeLook', () => {
  /** What:  another style of flames can be drawn at once, while its program is still being prepared.
   *  Why:   today's flames would flash up for some seconds at each change of the style.
   *  ELI18: The person chooses another style. The style before stays on the screen until the new one is ready. */
  it('VolumeLook stays ready when another style of flames is chosen (the picture never waits)', async () => {
    // Arrange
    const v = volume();
    v.choose('g4');
    v.prepare();
    await v.finish();
    v.prepare();
    v.choose('g3');
    // Act
    const ready = v.prepare();
    // Assert
    expect(ready).toBe(true);
  });

  /** What:  the look says that it is still making the new style until that one is prepared.
   *  Why:   a measurement would give the time of the style before to the new one.
   *  ELI18: The program measures the time of each style. It must wait for the correct style. */
  it('VolumeLook says that it is making a style when its program is not prepared yet (speed is measured)', async () => {
    // Arrange
    const v = volume();
    v.choose('g4');
    v.prepare();
    await v.finish();
    v.choose('g2');
    v.prepare();
    const before = v.look.making;
    await v.finish();
    // Act
    v.prepare();
    // Assert
    expect([before, v.look.making]).toEqual([true, false]);
  });

  /** What:  a style that nobody has chosen is not prepared.
   *  Why:   the start of the map would prepare seven programs, and take several times as long.
   *  ELI18: The graphics card needs time for each style. The program prepares only the chosen one. */
  it('VolumeLook asks for one program when only flames are chosen', () => {
    // Arrange
    const v = volume();
    v.choose('h5');
    // Act
    v.prepare();
    // Assert
    expect(v.asked()).toBe(1);
  });

  /** What:  smoke that is not prepared yet leaves today's smoke in the picture.
   *  Why:   the map would show no smoke at all for some seconds, as if the air were clear.
   *  ELI18: The new smoke is not ready. The old smoke must stay until then. */
  it('VolumeLook keeps the smoke of today when the new smoke is not prepared yet', async () => {
    // Arrange
    const v = volume();
    v.choose('h5');
    v.prepare();
    await v.finish();
    v.choose('h5', 'h10');
    v.prepare();
    // Act
    const parts = v.look.replaces();
    // Assert
    expect(parts).toEqual(['flames']);
  });

  /** What:  a part of the flames or the smoke that is on alone is ready, with nothing to draw.
   *  Why:   the host asks for a new frame every 16 ms as long as a look is not ready: the computer would never rest.
   *  ELI18: A part without its look draws nothing. The program must not wait for it. */
  it('VolumeLook is ready when only a part without its flames or smoke is on', async () => {
    // Arrange
    const v = volume();
    v.choose('h7');
    v.prepare();
    await v.finish();
    // Act
    const ready = v.prepare();
    // Assert
    expect(ready).toBe(true);
  });

  /** What:  every style of flames asks the simulation for the same values.
   *  Why:   a style could be drawn without the simulated height or arrival, and show fire where there is none.
   *  ELI18: All styles must read the same fire. */
  it.each(['g4', 'h5', 'g3', 'g2'] as const)('VolumeLook reads the simulated flames when the style %s is chosen (rule 2)', (style) => {
    // Arrange
    const v = volume();
    v.choose(style);
    // Act
    const needs = v.look.needs();
    // Assert
    expect(needs).toEqual(['flames']);
  });
});
