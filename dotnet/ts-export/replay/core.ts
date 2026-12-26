// The messages an application gave to its solver, played again with no application around it (dotnet/reports/ENGINE-DIFFERENCE.md).
import { decodeMessage } from '../../../src/sim/remote/codec';
import { Simulation } from '../../../src/sim/simulation';
import { snapshotHash } from '../../../src/sim/testing/hash';

export interface Figure { t: number; time: number; areaHa: number; arrivalHash: string; snapshotHash: string; arrival: Float32Array }

export const MARKS = [600, 1800, 3600];

function fnv(a: Float32Array): string {
  let h = 0x811c9dc5;
  for (const b of new Uint8Array(a.buffer, a.byteOffset, a.byteLength)) h = Math.imul(h ^ b, 0x01000193) >>> 0;
  return h.toString(16);
}

export function replay(frames: Uint8Array[], embers = true): Figure[] {
  const messages = frames.map((f) => decodeMessage(f) as { type: string; scenario?: never; ignition?: never });
  const init = messages[0] as unknown as { type: string; scenario: { options: { embers: boolean } } };
  if (init.type !== 'init') throw new Error('the first frame is not init');
  if (!embers) init.scenario.options.embers = false;
  // 'standard' is what Auto chose in both applications: given here, so that no clock takes part.
  const sim = new Simulation(init.scenario as never, { minSnapshotWallMs: 0, tier: 'standard' });
  sim.spinUp();
  let ran = false;
  for (const m of messages.slice(1)) {
    if (m.type === 'run' || m.type === 'pause') ran = true;
    else if (m.type === 'ignite' && !ran) sim.ignite(m.ignition!);
    else throw new Error(`cannot replay ${m.type}${ran ? ' after run' : ''}`);
  }
  return MARKS.map((t) => {
    sim.advance(t);
    const s = sim.snapshot();
    return { t, time: s.time, areaHa: s.stats.burntAreaHa, arrivalHash: fnv(s.fire.arrivalTime), snapshotHash: snapshotHash(s).toString(16), arrival: s.fire.arrivalTime.slice() };
  });
}
