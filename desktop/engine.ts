/**
 * The engine of one session as the host sees it (contract 0.8.0 J, 3.2): a worker thread running `SimHost`, to which the
 * host hands the client's frames as they came and from which it takes the frames to send. The host never decodes a
 * simulation message (a scenario is tens of MB): the worker does the codec work, so the thread that serves the page and
 * the socket stays free. Behind an interface, so the host's tests can stand in a small engine of their own.
 */
import { Worker } from 'node:worker_threads';

/** Set once at the start of the worker (`workerData`). Tests use `simulation` to switch off the wall-clock coalescing of snapshots. */
export interface EngineWorkerData {
  simulation?: { minSnapshotWallMs?: number; tier?: 'auto' | 'fast' | 'standard' | 'high' };
  chunkMs?: number;
  /** The most memory (bytes) a scenario may be estimated to need (`--max-session-mib`, sessionEstimate.ts): a bigger one is refused with an engine error. Absent: no limit. */
  maxSessionBytes?: number;
}

export interface EngineLimits {
  /** The JavaScript heap of the worker thread (`--worker-heap-mib`). Typed arrays are outside it. */
  maxOldGenerationSizeMb?: number;
  /** The engine is `busy` above this many bytes of frames that the worker has not taken yet (default {@link DEFAULT_MAX_QUEUED_BYTES}), and no longer below half of it. */
  maxQueuedBytes?: number;
}

/** One frame of the largest size the host takes by default (`--max-frame-mib`): an ordinary page, which sends one scenario and then small messages, never waits. */
export const DEFAULT_MAX_QUEUED_BYTES = 128 * 1024 * 1024;

/** What a waiting frame costs besides its bytes (a flood of tiny ones is a queue too). */
export const FRAME_OVERHEAD_BYTES = 1024;

export interface EngineEvents {
  /** One frame for the client (a codec frame; ownership passes to the receiver). */
  frame(bytes: Uint8Array): void;
  /** A line for the host's log about this session (a message the worker dropped); never a frame's content. */
  note(text: string): void;
  /** The worker is behind with the client's frames (true: take no more from the client) or has caught up (false). An engine that takes every frame at once never says it. */
  busy(on: boolean): void;
  /** The engine failed (an uncaught error in the worker): it is finished. */
  failed(message: string): void;
  /** The thread has ended, for whatever reason. */
  exited(): void;
}

export interface Engine {
  /** One frame from the client (ownership passes to the engine). */
  receive(bytes: Uint8Array): void;
  /** Hold the simulation back while the link to the client is behind, and let it go again. */
  hold(on: boolean): void;
  /** End it and resolve when the thread is gone. */
  terminate(): Promise<void>;
}

export type EngineFactory = (events: EngineEvents) => Engine;

/** What the main thread sends to a worker besides frames. */
export interface HoldMessage {
  hold: boolean;
}

/** What a worker sends to the main thread besides frames. */
export interface NoteMessage {
  note: string;
}

/** What a worker says when it takes a frame from its queue: the bytes of the frame. */
export interface TakenMessage {
  taken: number;
}

/** An engine in a worker thread started from `file` (the built `engineWorker.mjs`). */
export function workerEngines(file: string | URL, data: EngineWorkerData = {}, limits: EngineLimits = {}): EngineFactory {
  return (events) => {
    const worker = new Worker(file, { workerData: data, ...(limits.maxOldGenerationSizeMb ? { resourceLimits: { maxOldGenerationSizeMb: limits.maxOldGenerationSizeMb } } : {}) });
    // The frames posted to the worker and not taken by it yet: while it builds a scenario it takes none, and a client could fill the computer's memory with the next ones.
    const max = limits.maxQueuedBytes ?? DEFAULT_MAX_QUEUED_BYTES;
    let queued = 0;
    let busy = false;
    const count = (bytes: number): void => {
      queued += bytes;
      if (busy ? queued <= max / 2 : queued > max) events.busy((busy = !busy));
    };
    worker.on('message', (m: unknown) => {
      if (m instanceof Uint8Array) events.frame(m);
      else if (m && typeof (m as TakenMessage).taken === 'number') count(-((m as TakenMessage).taken + FRAME_OVERHEAD_BYTES));
      else if (m && typeof (m as NoteMessage).note === 'string') events.note((m as NoteMessage).note);
    });
    worker.on('error', (e: Error) => events.failed(`The simulation engine stopped: ${e.message.split('\n')[0]}`));
    worker.on('exit', () => events.exited());
    return {
      receive: (bytes) => {
        const cost = bytes.byteLength + FRAME_OVERHEAD_BYTES; // before the transfer empties it
        worker.postMessage(bytes, [bytes.buffer as ArrayBuffer]);
        count(cost);
      },
      hold: (on) => worker.postMessage({ hold: on } satisfies HoldMessage),
      terminate: async () => {
        await worker.terminate();
      },
    };
  };
}
