/**
 * The sessions of the desktop host: a client that said the right code, and its engine. `server.ts` meets the strangers and checks
 * them; from the welcome on a connection belongs to this file.
 */
import { availableParallelism, cpus } from 'node:os';
import type { Socket } from 'node:net';
import type { WebSocket } from 'ws';
import { CLOSE } from '../src/sim/remote/wire';
import type { Engine } from './engine';
import type { FixedWindowCounter } from './security';

/**
 * The flow control's pair of numbers (desktop/README.md, "The throttled link"): the host holds the engine back when more than 8 MiB wait to be sent to a
 * page and lets it go below 4 MiB. 0.8.0 had 16 and 4. On the simulated links of the 0.9.0 measurement the run took as long with either (a slow link is the
 * limit, whatever the hold) and a ping, a Pause or a "Why here?" waited a third to a half less behind the snapshots already queued (what stands ahead
 * is about the high mark plus the frame in flight); the low mark stays at 4 MiB so that a link only a little faster than the engine's frames is not left
 * idle while the next one is made.
 */
export const DEFAULT_HIGH_WATER_BYTES = 8 * 1024 * 1024;
export const DEFAULT_LOW_WATER_BYTES = 4 * 1024 * 1024;

export interface Session {
  id: string;
  ws: WebSocket;
  /** The connection under the WebSocket (its count of bytes is the only sign of life in the middle of a frame), and that count at the last ping. */
  socket: Socket;
  bytesRead: number;
  address: string;
  engine: Engine;
  lastSeen: number;
  held: boolean;
  /** The link has been behind at least once (logged once, not at every change). */
  wasHeld: boolean;
  /** Since when more than `maxBufferedBytes` have been waiting to be sent (null: not now). */
  overSince: number | null;
  /** The engine is behind with this client's frames, and no more are read from it. */
  paused: boolean;
  readonly pings: FixedWindowCounter;
  readonly messages: FixedWindowCounter;
  notes: number;
  closing: boolean;
}

export type Data = ArrayBuffer | Buffer | Buffer[];

export const cores = (): number => {
  try {
    return availableParallelism();
  } catch {
    return Math.max(1, cpus().length);
  }
};

/** Only these close codes may be sent; anything else (1005, 1006: "none", "abnormal") is a plain close. */
export const sendable = (code: number): number => (code === 1000 || code === 1001 || code === 1008 || code === 1011 || (code >= 4000 && code <= 4999) ? code : CLOSE.normal);
