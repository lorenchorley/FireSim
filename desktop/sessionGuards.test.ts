/**
 * Guards for the move of the sessions out of server.ts (docs/plans/0.11.0/HOST-CLEANUP.md, section 4): what a session of the
 * desktop host does that no other test saw. G1 to G10 are the rows of that section. Over real sockets, with an engine that runs
 * nothing, like server.test.ts. No test waits for a time to pass: each waits for a state, with the host's clock or the timers in its own hands.
 */
import { request } from 'node:http';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { encodeMessage } from '../src/sim/remote/codec';
import type { EngineFactory } from './engine';
import { startHost, type HostHandle, type HostOptions } from './server';
import { fakeEngines, hello, openClient, rawUpgrade, waitFor, welcomeOf, type FakeEngine, type OpenOptions, type TestClient } from './testHelpers';

const CODE = 'ABCD2345';
const hosts: HostHandle[] = [];
const clients: TestClient[] = [];
/** Lets go the engines whose end a test holds back. */
const letGo: (() => void)[] = [];

afterEach(async () => {
  vi.useRealTimers();
  for (const go of letGo.splice(0)) go();
  for (const c of clients.splice(0)) c.ws.terminate();
  for (const h of hosts.splice(0)) await h.close();
});

/** A host with fake engines. `terminate` replaces the end of every engine (the fake one is gone at once). */
async function host(extra: Partial<HostOptions> = {}, terminate?: () => Promise<void>): Promise<{ h: HostHandle; engines: FakeEngine[]; logs: string[] }> {
  const { factory, made } = fakeEngines();
  const engines: EngineFactory = (events) => {
    const engine = factory(events);
    if (terminate) {
      engine.terminate = () => {
        made.find((e) => e === engine)!.terminated++;
        return terminate();
      };
    }
    return engine;
  };
  const logs: string[] = [];
  const h = await startHost({ distDir: 'no-app-in-these-tests', port: 0, bind: '127.0.0.1', code: CODE, name: 'Test desk', maxSessions: 2, engines, log: (l) => logs.push(l), ...extra });
  hosts.push(h);
  return { h, engines: made, logs };
}

/** The end of an engine that lasts until `letGo` is called. */
const heldEnd = (): Promise<void> => new Promise((resolve) => letGo.push(resolve));

async function connect(port: number, o: OpenOptions = {}): Promise<TestClient> {
  const c = await openClient(port, o);
  clients.push(c);
  return c;
}

/** A client that was welcomed, and its session's id. */
async function joined(port: number, o: OpenOptions = {}): Promise<{ c: TestClient; id: string }> {
  const c = await connect(port, o);
  hello(c, CODE);
  const welcome = await welcomeOf(c);
  expect(welcome?.type).toBe('welcome');
  return { c, id: welcome!.session };
}

/** A short masked text frame, written by hand (the mask is four zeros). */
function textFrame(text: string): Buffer {
  const payload = Buffer.from(text);
  if (payload.length > 125) throw new Error('a longer frame needs another header');
  return Buffer.concat([Buffer.from([0x81, 0x80 | payload.length, 0, 0, 0, 0]), payload]);
}

/** Like `waitFor`, but on turns of the event loop and not on `setTimeout`, for the tests that have the timers in their hands. */
async function waitTurns(pred: () => boolean, what: string, ms = 10_000): Promise<void> {
  const t0 = performance.now();
  while (!pred()) {
    if (performance.now() - t0 > ms) throw new Error(`timed out waiting for ${what}`);
    await new Promise((r) => setImmediate(r));
  }
}

/** From here on `setTimeout` runs only when the test says so. Sockets and `setInterval` go on as usual. */
const holdTimers = (): void => void vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

describe('a session of the desktop host: its start and its place', () => {
  /**
   * What:  the order of the first two frames when an engine sends one while it is being started (G1).
   * Why:   the page would take a frame of the engine for the answer to its hello, and give up.
   * ELI18: The host says welcome first. The engine speaks after that.
   */
  it('the host sends the welcome first when an engine sends a frame while it is being started (G1)', async () => {
    // Arrange
    const { factory } = fakeEngines();
    const { h } = await host({
      engines: (events) => {
        events.frame(encodeMessage({ type: 'status', time: 0, running: false, speed: 1 }));
        return factory(events);
      },
    });
    const c = await connect(h.port);
    // Act
    hello(c, CODE);
    await waitFor(() => c.received.length === 2, 10_000, 'both frames');
    // Assert
    expect(c.received.map((m) => (typeof m === 'string' ? 'the welcome' : 'a frame of the engine'))).toEqual(['the welcome', 'a frame of the engine']);
  });

  /**
   * What:  a hello that comes while the engine of the only session is still ending (G2).
   * Why:   the computer would run more engines at once than the owner allowed.
   * ELI18: One place is free only when the old engine is gone. Before that, the host says no.
   */
  it('the host refuses a new session with 4503 when the only one is closed but its engine has not ended (G2)', async () => {
    // Arrange
    const { h, engines } = await host({ maxSessions: 1 }, heldEnd);
    const first = await joined(h.port);
    first.c.ws.close(1000);
    await waitFor(() => engines[0]!.terminated === 1, 10_000, 'the engine to be told to end');
    // Act
    const second = await connect(h.port);
    hello(second, CODE);
    const welcome = await welcomeOf(second); // null: closed without a word
    // Assert
    expect(welcome).toBeNull();
    expect((await second.closed).code).toBe(4503);
  });

  /**
   * What:  the count of live engines while the engine of a closed session is still ending (G2).
   * Why:   an engine that never ends would not show in the count that is there to show it.
   * ELI18: The session is closed. Its engine still runs. The host still counts the engine.
   */
  it('the host counts an engine as live when its session is closed but the engine has not ended (G2)', async () => {
    // Arrange
    const { h, engines } = await host({}, heldEnd);
    const { c } = await joined(h.port);
    // Act
    c.ws.close(1000);
    await waitFor(() => engines[0]!.terminated === 1, 10_000, 'the engine to be told to end');
    // Assert
    expect(h.liveEngines).toBe(1);
  });

  /**
   * What:  the count of sessions after an engine whose end was rejected (G4).
   * Why:   each such engine would take one place away until the host is started again.
   * ELI18: The engine cannot end correctly. The host makes the place free all the same.
   */
  it("the host frees the place when the engine's end is rejected (G4)", async () => {
    // Arrange
    const { h, engines } = await host({ maxSessions: 1 }, () => Promise.reject(new Error('the thread does not end')));
    const { c } = await joined(h.port);
    // Act
    c.ws.close(1000);
    await waitFor(() => engines[0]!.terminated === 1, 10_000, 'the engine to be told to end');
    // Assert
    await waitFor(() => h.sessions === 0, 10_000, 'the place to be free');
  });
});

describe('a session of the desktop host: what the log says of it', () => {
  /**
   * What:  the code in the log line of a session that its client closed with 4001 (G5).
   * Why:   the log would hide why sessions end.
   * ELI18: The client gives a number when it closes. The log shows the same number.
   */
  it('the host logs the code that the client closed with when a client closes its session (G5)', async () => {
    // Arrange
    const { h, logs } = await host();
    const { c, id } = await joined(h.port);
    // Act
    c.ws.close(4001);
    await waitFor(() => h.sessions === 0, 10_000, 'the session to end');
    // Assert
    expect(logs.filter((l) => l.startsWith('close '))).toEqual([`close 127.0.0.1 session ${id} (4001)`]);
  });

  /**
   * What:  the code in the log line of a session whose client is gone without a close (G5).
   * Why:   a lost link would look like an ordinary goodbye (1000) in the log.
   * ELI18: The connection is cut. The log shows the number for a cut connection.
   */
  it('the host logs 1006 when a client vanishes without closing (G5)', async () => {
    // Arrange
    const { h, logs } = await host();
    const { c, id } = await joined(h.port);
    // Act
    c.ws.terminate();
    await waitFor(() => h.sessions === 0, 10_000, 'the session to end');
    // Assert
    expect(logs.filter((l) => l.startsWith('close '))).toEqual([`close 127.0.0.1 session ${id} (1006)`]);
  });

  /**
   * What:  the code in the log line of a session whose client sends bytes that are not a WebSocket frame (G5).
   * Why:   a broken link would look like a client that left, and nobody would see that the session's own error listener is gone.
   * ELI18: The connection breaks. The log shows the number for a failure.
   */
  it('the host logs 1011 when the socket fails (G5)', async () => {
    // Arrange
    const { h, logs } = await host();
    const { c, id } = await joined(h.port);
    const socket = (c.ws as unknown as { _socket: { write(b: Buffer): void } })._socket;
    // Act
    socket.write(Buffer.from([0xf2, 0x80, 0, 0, 0, 0])); // three reserved bits that no extension uses: ws gives an error
    await waitFor(() => h.sessions === 0, 10_000, 'the session to end');
    // Assert
    expect(logs.filter((l) => l.startsWith('close '))).toEqual([`close 127.0.0.1 session ${id} (1011)`]);
  });

  /**
   * What:  the "connect" lines of two sessions of three (G6).
   * Why:   the owner could not see in the log how full the host is.
   * ELI18: Each new session has a line in the log. The line shows how many places are in use.
   */
  it('the host logs how many sessions of how many run when one connects (G6)', async () => {
    // Arrange
    const { h, logs } = await host({ maxSessions: 3 });
    // Act
    const a = await joined(h.port);
    const b = await joined(h.port);
    // Assert
    expect(logs).toEqual([`connect 127.0.0.1 session ${a.id} (1 of 3)`, `connect 127.0.0.1 session ${b.id} (2 of 3)`]);
  });

  /**
   * What:  the log after five notes of one engine (G7).
   * Why:   a client that sends bad messages without end could fill the disk through the log.
   * ELI18: The engine makes many notes. The log keeps the first three.
   */
  it('the host logs at most 3 notes of a session when its engine makes more (G7)', async () => {
    // Arrange
    const { h, engines, logs } = await host();
    const { id } = await joined(h.port);
    // Act
    for (let i = 1; i <= 5; i++) engines[0]!.events.note(`note ${i}`);
    // Assert
    expect(logs.filter((l) => l.startsWith('session '))).toEqual([`session ${id}: note 1`, `session ${id}: note 2`, `session ${id}: note 3`]);
  });

  /**
   * What:  the log line of a note of 200 characters (G7).
   * Why:   one note could write megabytes to the log.
   * ELI18: A note is too long. The log keeps the first 120 characters.
   */
  it('the host logs the first 120 characters of a note when it is longer (G7)', async () => {
    // Arrange
    const { h, engines, logs } = await host();
    const { id } = await joined(h.port);
    // Act
    engines[0]!.events.note('a'.repeat(120) + 'b'.repeat(80));
    // Assert
    expect(logs.at(-1)).toBe(`session ${id}: ${'a'.repeat(120)}`);
  });

  /**
   * What:  the log line of a note with a line break, a terminal code and a letter outside ASCII (G7).
   * Why:   a client could write false lines into the log, or give commands to the owner's terminal.
   * ELI18: A note has characters that are not plain. The log shows a question mark for each of them.
   */
  it('the host logs a question mark for each character of a note that is not plain ASCII (G7)', async () => {
    // Arrange
    const { h, engines, logs } = await host();
    const { id } = await joined(h.port);
    // Act
    engines[0]!.events.note('one\ntwo\u001b[31mthree\u00e9 ~');
    // Assert
    expect(logs.at(-1)).toBe(`session ${id}: one?two?[31mthree? ~`);
  });

  /**
   * What:  23 refused connections, of which the log takes 20, then a minute with none (G8).
   * Why:   the end of an attack would never be in the log, only when somebody else is refused later.
   * ELI18: The log leaves out some lines. A minute later the host writes how many, without a new event.
   */
  it('the host says how many refusals it left out at the next heartbeat when no other refusal comes (G8)', async () => {
    // Arrange
    let t = 1_000_000;
    const { h, logs } = await host({ now: () => t, pingIntervalMs: 20 });
    for (let i = 0; i < 23; i++) await expect(openClient(h.port, { origin: 'http://evil.example' })).rejects.toMatchObject({ status: 403 });
    expect(logs).toHaveLength(20);
    // Act
    t += 60_000;
    await waitFor(() => logs.length > 20, 10_000, 'the count of the refusals');
    // Assert
    expect(logs.slice(20)).toEqual(['refused 3 more connections (not listed)']);
  });
});

describe('a session of the desktop host: silence and the end', () => {
  /**
   * What:  a client that was not read for 59 s of the 60 s of silence, and a heartbeat 2 s after it is read again (G9).
   * Why:   a page would lose its session because the host itself did not listen.
   * ELI18: The host did not listen for a time. It does not count this time against the client.
   */
  it('the host keeps a session when its engine was behind for nearly as long as a silent client is given, and the next heartbeat comes after that time (G9)', async () => {
    // Arrange
    let t = 1_000_000;
    const { h, engines } = await host({ now: () => t, pingIntervalMs: 20, deadAfterMs: 60_000 });
    const { c } = await joined(h.port, { autoPong: false }); // no answer to a ping: only the host's own clock counts
    let pings = 0;
    c.ws.on('ping', () => pings++);
    engines[0]!.events.busy(true);
    t += 59_000;
    // Act
    engines[0]!.events.busy(false);
    t += 2000;
    const before = pings;
    await waitFor(() => pings >= before + 5 || c.ws.readyState !== c.ws.OPEN, 10_000, 'more heartbeats, or the end'); // one or two pings may be on their way already
    // Assert
    expect(c.ws.readyState).toBe(c.ws.OPEN);
  });

  /**
   * What:  a client that gets the close and never answers it, 3 s later (G10).
   * Why:   the socket would stay for the 30 s that ws waits, and many such clients would hold many sockets.
   * ELI18: The host says goodbye. The client does not answer. The host does not wait long, and closes the connection.
   */
  it('the host drops the socket within 3 s when the client does not answer the close (G10)', async () => {
    // Arrange
    const { h, engines } = await host();
    const { socket, closed } = await rawUpgrade(h.port); // it reads, and never answers
    letGo.push(() => socket.destroy());
    socket.write(textFrame(JSON.stringify({ type: 'hello', protocol: 2, code: CODE })));
    await waitFor(() => h.sessions === 1, 10_000, 'the session');
    holdTimers();
    engines[0]!.events.failed('boom');
    // Act
    vi.advanceTimersByTime(3000);
    // Assert
    await waitTurns(closed, 'the socket to be dropped');
  });

  /**
   * What:  the end of a session whose client is not read, while no timer runs (G10).
   * Why:   the host would not see the client's answer, and each such close would last until the host drops the socket 2 s later.
   * ELI18: The host did not read from the client. At the end it reads again, and the two sides close without a wait.
   */
  it('the host finishes the close without waiting for a timer when the client was not being read (G10)', async () => {
    // Arrange
    const { h, engines } = await host();
    const { c } = await joined(h.port);
    engines[0]!.events.busy(true);
    holdTimers();
    // Act
    engines[0]!.events.failed('boom');
    // Assert
    await waitTurns(() => c.ws.readyState === c.ws.CLOSED, 'the close');
  });

  /**
   * What:  the order of two events: an engine that was already ending is gone, the host's close is done (G3).
   * Why:   the program would stop while an engine still runs.
   * ELI18: One engine is slow to end. The host waits for it. Then the host stops.
   */
  it("the host's close resolves only when an engine that was already ending is gone (G3)", async () => {
    // Arrange
    const { h, engines } = await host({}, heldEnd);
    const { c } = await joined(h.port);
    c.ws.close(1000);
    await waitFor(() => engines[0]!.terminated === 1, 10_000, 'the engine to be told to end');
    const order: string[] = [];
    // Act
    const stopping = h.close().then(() => order.push('the host is stopped'));
    await answers(h.port); // the host stops to listen last: while it answers, it is waiting for the engine
    order.push('the engine is gone');
    for (const go of letGo.splice(0)) go();
    await stopping;
    // Assert
    expect(order).toEqual(['the engine is gone', 'the host is stopped']);
  });
});

/** Resolves when the host answers a request, and rejects when it does not listen. */
function answers(port: number): Promise<void> {
  return new Promise((resolve, reject) => {
    const req = request({ host: '127.0.0.1', port, path: '/__firesim/host', agent: false }, (res) => {
      res.resume();
      res.on('end', resolve);
    });
    req.on('error', reject);
    req.end();
  });
}
