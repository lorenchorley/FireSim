/**
 * What a client can make the engine keep (0.9.0). The simulation remembers every fire, edit and option for its replays, and `SimHost` queues what comes
 * while a scenario spins up, neither with an end: a client that never stops sending them would fill the memory of the desktop a few bytes at a time.
 * This counts them for one scenario, in bytes, and says when it has been enough. An ordinary run marks a few dozen, of a few hundred bytes each.
 */
import type { ToWorker } from '../src/sim/protocol';
import { FRAME_OVERHEAD_BYTES } from './engine';

/** The most one scenario may be made to keep: about 32,000 small messages. */
export const MAX_KEPT_BYTES = 32 * 1024 * 1024;

/** The messages the simulation records for the life of the scenario. */
const RECORDED: ReadonlySet<ToWorker['type']> = new Set<ToWorker['type']>(['ignite', 'edit', 'removeEdit', 'removeIgnition', 'setOption', 'setQuality']);
/** The messages that `SimHost` acts on at once and never queues. */
const IMMEDIATE: ReadonlySet<ToWorker['type']> = new Set<ToWorker['type']>(['init', 'run', 'pause']);

export class Intake {
  private kept = 0;

  constructor(private readonly max = MAX_KEPT_BYTES) {}

  /** Another scenario: what the last one kept is gone. */
  reset(): void {
    this.kept = 0;
  }

  /** Count a message of `bytes`; false when it would be kept and there is no room left (it must not be handed on). `ready`: the simulation has spun up. */
  take(type: ToWorker['type'], bytes: number, ready: boolean): boolean {
    if (IMMEDIATE.has(type) || (ready && !RECORDED.has(type))) return true;
    if (this.kept + bytes + FRAME_OVERHEAD_BYTES > this.max) return false;
    this.kept += bytes + FRAME_OVERHEAD_BYTES;
    return true;
  }
}
