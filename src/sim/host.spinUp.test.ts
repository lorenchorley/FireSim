/**
 * The picture the host posts when the 3-D air has settled (spin-up), before anybody presses Play: it replaces the first one, which was
 * made before the spin-up, so that the statistics give the air step that Auto measured.
 */
import { describe, expect, it } from 'vitest';
import type { SimSnapshot } from '../core/types';
import { SimHost } from './host';
import { Simulation } from './simulation';
import { snapshotHash } from './testing/hash';
import { pointIgnition, syntheticScenario } from './testing/scenarios';

const scenario = (tier: 'auto' | 'fast'): ReturnType<typeof syntheticScenario> =>
  syntheticScenario({ ignitions: [pointIgnition('a', -300, 0, 0, 60)], extent: 1500, duration: 3600, options: { tier, snapshotInterval: 60 } });

/** A clock that stands still, so that each air step measures 0 ms and Auto keeps the 3-D air. */
const still = (): number => 1000;

/** A host that is built and left alone, or run to `until`; the loop is driven by hand. Returns the pictures it posted. */
function build(tier: 'auto' | 'fast', until = 0): SimSnapshot[] {
  const pictures: SimSnapshot[] = [];
  const pending: (() => void)[] = [];
  const host = new SimHost({ post: (m) => void (m.type === 'snapshot' && pictures.push(m.snapshot)) }, { schedule: (fn) => void pending.push(fn), clock: still, simulation: { minSnapshotWallMs: 0 } });
  host.handle({ type: 'init', scenario: scenario(tier) });
  if (until > 0) host.handle({ type: 'run', until });
  for (let guard = 0; pending.length && guard < 100000; guard++) pending.shift()!();
  host.dispose();
  return pictures;
}

describe('SimHost after the spin-up', () => {
  /**
   * What:  the reason for the tier in the newest picture of a run that was built and not played.
   * Why:   the statistics would say "being timed" until Play is pressed, long after the time is known.
   * ELI18: The app measures how fast the phone is before the fire starts. The statistics must show the result when the
   *        measurement is done. The person does not have to press Play.
   */
  it('SimHost posts a picture that gives the measured air step when the spin-up is done and Play was not pressed', () => {
    // Arrange
    const tier = 'auto';
    // Act
    const last = build(tier).at(-1)!;
    // Assert
    expect([last.time, last.engine!.tierCause, last.engine!.tierReason.startsWith('Detailed 3-D air: each air step takes about')]).toEqual([0, 'auto-tune', true]);
  }, 120000);

  /**
   * What:  the number of pictures of a run on the fast model, which has no spin-up, built and not played.
   * Why:   the same picture would be made and sent twice for nothing.
   * ELI18: The fast model needs no preparation. One picture is enough.
   */
  it('SimHost posts one picture when the tier has no spin-up', () => {
    // Arrange
    const tier = 'fast';
    // Act
    const pictures = build(tier);
    // Assert
    expect(pictures.map((s) => s.time)).toEqual([0]);
  }, 120000);

  /**
   * What:  the picture at 2 minutes of a run through the host, against the same run on the engine alone.
   * Why:   the picture made after the spin-up could change the fire that comes after it.
   * ELI18: To make a picture must not change the fire. The two runs must give the same result.
   */
  it('SimHost gives the same result as the engine alone when it posts the picture after the spin-up', () => {
    // Arrange
    let alone: SimSnapshot | null = null;
    const sim = new Simulation(scenario('auto'), { clock: still, hooks: { snapshot: (s) => void (alone = s) } });
    sim.spinUp();
    sim.advance(120);
    // Act
    const last = build('auto', 120).at(-1)!;
    // Assert
    expect([last.time, snapshotHash(last)]).toEqual([120, snapshotHash(alone!)]);
  }, 120000);
});
