/**
 * The cross-engine check's two helpers (engines.ts): a scenario survives the trip to a browser page as bytes (every typed array and number as it
 * was, down to NaN and -0), and the page's fingerprint code, which is source text, gives exactly the numbers of src/sim/testing/hash.ts.
 */
import { describe, expect, it } from 'vitest';
import type { ScenarioData, SimSnapshot } from '../../../core/types';
import { Simulation } from '../../simulation';
import { snapshotHash, snapshotPartHashes } from '../../testing/hash';
import { difference } from '../../testing/compare';
import { GOLDEN_HASH_SKIP } from './run';
import { REVIVE_SOURCE, pageHasher, serializeScenario } from './engines';
import { point, synth } from '../harness';

const revive = (0, eval)(REVIVE_SOURCE) as (v: unknown, buf: ArrayBuffer) => unknown;

const thereAndBack = (v: unknown): unknown => {
  const { json, blob } = serializeScenario(v);
  return revive(JSON.parse(JSON.stringify(json)), blob.buffer.slice(blob.byteOffset, blob.byteOffset + blob.byteLength) as ArrayBuffer);
};

describe('serializeScenario and the page reviver', () => {
  /**
   * What:  a whole scenario after the trip to bytes and back.
   * Why:   the browser would run a slightly different scenario, and the difference would be blamed on its engine.
   * ELI18: We send the fire to the browser. The browser must get the same fire.
   */
  it('the reviver gives back the same scenario when serializeScenario made the bytes', () => {
    // Arrange
    const sc = synth({ extent: 900, windKmh: 15, ignitions: [point(0, 0, 0, 30)], edits: [{ kind: 'windDirection', id: 'w', dir: 180, time: 600 }] });
    // Act
    const back = thereAndBack(sc) as ScenarioData;
    // Assert
    expect(difference(sc, back)).toBeNull();
  });

  /**
   * What:  the numbers that JSON cannot hold: NaN, the infinities and minus zero, in a list and in a typed array.
   * Why:   a missing value would become 0 in the browser, and 0 is a real value.
   * ELI18: Some special numbers get lost easily. They must arrive as they were.
   */
  it('the reviver keeps NaN, the infinities and minus zero when the value has them', () => {
    // Arrange
    const list = [NaN, Infinity, -Infinity, -0, 1.5];
    const typed = new Float64Array([NaN, -0]);
    // Act
    const back = thereAndBack({ list, typed }) as { list: number[]; typed: Float64Array };
    // Assert
    expect(back.list.map((v, i) => Object.is(v, list[i]))).toEqual([true, true, true, true, true]);
    expect([...back.typed].map((v, i) => Object.is(v, typed[i]))).toEqual([true, true]);
  });

  for (const [name, value, says] of [['a function', { f: () => 1 }, /function/], ['a Map', { m: new Map() }, /Map/]] as const) {
    /**
     * What:  a value that cannot travel as bytes is refused with its kind.
     * Why:   it would be dropped in silence, and the browser would run without it.
     * ELI18: If we cannot send something, the program must say so.
     */
    it(`serializeScenario throws when the value holds ${name}`, () => {
      // Arrange
      const scenario = value;
      // Act
      const act = (): unknown => serializeScenario(scenario);
      // Assert
      expect(act).toThrow(says);
    });
  }
});

describe('the page fingerprint (pageHasher)', () => {
  /** The snapshots of a short fire with embers. */
  const snapshots = (): SimSnapshot[] => {
    const snaps: SimSnapshot[] = [];
    const sim = new Simulation(synth({ extent: 1500, windKmh: 25, duration: 1200, ignitions: [point(-200, 0, 0, 40)], options: { embers: true, maxEmbers: 500, seed: 7 } }), { tier: 'fast', hooks: { snapshot: (s) => snaps.push(s) } });
    sim.spinUp();
    sim.advance(900);
    return snaps;
  };

  /**
   * What:  the hash and the part hashes of the page's code against those of src/sim/testing/hash.ts, on every fourth snapshot.
   * Why:   the browser and Node would be compared with two different rulers.
   * ELI18: Two programs compute the same mark. The two marks must agree.
   */
  it('pageHasher gives the numbers of snapshotHash when both read the same snapshots', () => {
    // Arrange
    const h = pageHasher();
    const some = snapshots().filter((_, i) => i % 4 === 0);
    // Act
    const page = some.map((s) => [h.hash(s, GOLDEN_HASH_SKIP), h.hash(s, ['stats.msPerSimMinute']), h.parts(s, ['stats.msPerSimMinute'])]);
    // Assert
    expect(some.length).toBeGreaterThan(1);
    expect(page).toEqual(some.map((s) => [snapshotHash(s, [...GOLDEN_HASH_SKIP]), snapshotHash(s), snapshotPartHashes(s)]));
  });

  /**
   * What:  two snapshots of the same fire at two times have two hashes.
   * Why:   a hash that is always the same would find every run identical.
   * ELI18: The fire changed. The mark must change too.
   */
  it('pageHasher gives another number when the snapshot is another one', () => {
    // Arrange
    const h = pageHasher();
    const [, , a, b] = snapshots();
    // Act
    const hashes = [h.hash(a!, GOLDEN_HASH_SKIP), h.hash(b!, GOLDEN_HASH_SKIP)];
    // Assert
    expect(hashes[0]).not.toBe(hashes[1]);
  });
});
