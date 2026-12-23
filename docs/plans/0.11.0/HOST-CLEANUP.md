# 0.11.0: moving the sessions of the desktop host into a file of their own

**A plan. No code was changed.** Written on 2026-12-23 against `desktop/server.ts` as released in 0.9.0 (547 lines). Lane H2 does the work, before anything of `CONTRACT-0.11.0.md` is built.

**Why.** `startHost` is one function of nearly 400 lines. It answers HTTP, checks strangers and runs sessions, all in one closure. Reconnect and viewers change only the sessions. In a file of their own they can be changed and tested without touching the checks that keep strangers out.

**The one rule: no change in behaviour.** Not a close code, a reason, a log line, the order of two log lines, a default or a time. A fault found on the way is written down and repaired later, in a commit of its own. The protocol stays 2.

**Before the start:** the memory attacks of 0.9.0 are run again on the present code (`../BACKLOG.md`; heavy, the owner's yes), so that a hole is not carried over.

## 1. What moves

| Now in `desktop/server.ts` | Goes to |
|---|---|
| `interface Session` (line 108) | `sessions.ts`, exported as a type |
| `sendable` (159), `cores` (137) | `sessions.ts`: only sessions use them |
| `sessions`, `liveEngines`, `ended` (196 to 202) | Private in `sessions.ts` |
| `start` (353), `answerPing` (422), `sendFrame` (439), `relieve` (450), `end` (458) | `sessions.ts` |
| The loop over the sessions in `heartbeat` (483 to 490) | `sessions.beat(t)` |
| `watch` (495 to 509), its timer included | `sessions.ts` |
| The session part of `close()` (538, 539) | `sessions.stop()` |
| `DEFAULT_HIGH_WATER_BYTES`, `DEFAULT_LOW_WATER_BYTES` and their comment | `sessions.ts`; `server.ts` exports them again, because `server.test.ts` imports them from there |

**What stays:** `startHost`, the HTTP routes, `hostRefused`, the `upgrade` handler, `meet`, `checkHello`, `closeSoon`, `refuse`, the two limiters, `logRefusal` and `sayLeftOut`, `pending`, the open tokens, the heartbeat timer, `HostOptions`, `HostHandle`, `PROTOCOL`, `ENGINE_PATH`, `HOST_PATH`, `CLOSE`.

`type Data` is used on both sides. `sessions.ts` exports it. `server.ts` imports from `sessions.ts`, never the other way round.

`desktop/build.mjs` needs no change: it follows the imports from `main.ts`. The test includes in `vite.config.ts` already take `desktop/**/*.test.ts`.

## 2. The interface

```ts
// desktop/sessions.ts
export interface SessionLimits {
  maxSessions: number;
  maxFrameBytes: number;
  minUploadPerPing: number;
  deadAfterMs: number;
  maxBufferedBytes: number;
  maxBufferedMs: number;
  pingsPerSecond: number;
  messagesPerSecond: number;
  highWaterBytes: number;
  lowWaterBytes: number;
}

export interface SessionsOptions {
  /** What the welcome calls this host. */
  name: string;
  engines: EngineFactory;
  limits: SessionLimits;
  log: (line: string) => void;
  now: () => number;
}

export interface Sessions {
  /** Sessions running, and those whose engine is still ending. */
  readonly size: number;
  readonly liveEngines: number;
  /** The code was right and there is a place: welcome, and start the engine. */
  start(ws: WebSocket, address: string, socket: Socket): void;
  /** One turn of the host's heartbeat: drop who is silent, ping the others. */
  beat(t: number): void;
  /** End every session (1001) and resolve when every engine is gone, those that were ending before included. */
  stop(): Promise<void>;
}

export function createSessions(o: SessionsOptions): Sessions;
```

- **The defaults stay in `startHost`.** It fills `SessionLimits` completely, so there is one place where a default is written.
- **`checkHello` keeps the test for a free place**, with `sessions.size >= o.maxSessions`. Its place in the order of the checks is part of the behaviour.
- **A function that returns an object, and not a class**, like the rest of `desktop/`. The bodies then move without `this`, and the diff can be read as a move.

## 3. The steps

One commit for each step. After each: `npx tsc --noEmit`, then `npx vitest run desktop/server.test.ts desktop/remote.test.ts desktop/sessionGuards.test.ts --maxWorkers=2`. At the end `desktop/engine.test.ts` and `desktop/main.test.ts` too (they build the host and start real workers), and `npm run test:fast` before the merge.

| # | Step | Guarded by (`server.test.ts` unless said) |
|---|---|---|
| 0 | **Done.** The missing guards of section 4 are written, on the old code: `desktop/sessionGuards.test.ts`. They guard steps 3, 4 and 6 | Themselves |
| 1 | Create `sessions.ts` with `Session`, `Data`, `sendable`, `cores` and the two water marks. `server.ts` imports them | Type-check; 428 (the welcome's facts), 535 (the two numbers) |
| 2 | Inside `startHost`, collect the ten numbers in one `limits` object. Nothing moves yet | 336, 351, 369, 862 (frame sizes); 813, 827, 837 (rates and waiting bytes); 519, 535 (hold); 553, 572, 588 (silence) |
| 3 | Move `answerPing`, `sendFrame`, `relieve`, `end`, `start`, the map, `liveEngines` and `ended` together into `createSessions`. They call each other, so they cannot move one by one | 101, 233, 247, 265, 277, 285, 300, 314, 323, 381, 395, 490, 606, 626; `remote.test.ts` 114 to 189; `engine.test.ts` 140, 230, 309, 337, 603, 646, 658 |
| 4 | Move the loop of the heartbeat into `beat(t)`. The timer stays and calls `sayLeftOut(t)`, then `beat(t)` | 553, 572, 588 |
| 5 | Move `watch` with its timer. `stop()` clears it | 837 |
| 6 | Replace the session part of `close()` by `stop()` | 247, 638; `engine.test.ts` 669; `main.test.ts` 108, 151 |
| 7 | Remove the imports nobody uses, correct the comment at the head of both files and the file list in `desktop/README.md` | Type-check |

**Look at the diff with `git diff --color-moved=dimmed-zebra`.** Steps 3 to 6 must show moved lines and few others.

### What is easy to change by accident

1. **The welcome goes out before the engine is started**, and its `sessions` counts the new session.
2. **`end` keeps the session in the map until the engine is gone.** Until then its place is taken and `size` counts it. `liveEngines` goes down at the same moment.
3. **`end` first removes every listener of the socket, then adds one for `error`.** Without that one, a late error ends the whole host.
4. **`meet` leaves its own `error` listener on the socket** for its whole life. It runs before the one of the session: it drops the socket, and then the session ends with "socket error".
5. **`end` reads again from a socket that was paused**, so that the closing handshake can finish.
6. **The order in `close()`:** both timers, strangers, sessions, wait for the engines, then the server. `stop()` must also wait for engines that were ending before it was called.
7. **`sayLeftOut` runs before the sessions in each heartbeat.** Keep it so. No test can see this order today: the heartbeat only drops the socket, and the line of the closed session is written later, when `ws` says that the socket is closed. A `beat` that ends a session directly would make the order visible.
8. **An engine that fails while it is being started** goes through the `catch` in `start` and not through `end`: one line in the log, no "connect" line, `liveEngines` back by one.
9. **Both timers are `unref`'d.** Otherwise the program does not stop by itself.
10. **`now()` is the host's clock,** which tests replace. No `Date.now()` in the new file.

## 4. The guards that were missing, and the tests that now stand there

**How they were found.** `server.ts` was broken in one place at a time, and `server.test.ts` and `remote.test.ts` were run (83 tests, all green before; 2026-12-23, on Windows). Of 17 breaks chosen because a move could cause them, one was caught (every close sent as 1000). Of the other 16, three cannot be tested or change nothing (below) and 13 are in this table. It has 16 rows: writing the tests added two breaks (`liveEngines`, and the code of a lost link) and split one (a note that is not cut, or not cleaned). As a control, five breaks in places that have a test were caught, all five.

**`engine.test.ts` and `main.test.ts` do not catch them either** (52 tests, 2026-12-23, in the Linux container). The breaks of the table were put in together, in two runs, and all 52 tests passed both times. So each row needed a test of its own.

**The tests** are in `desktop/sessionGuards.test.ts`. The title of each ends with its number. Each was seen to fail on its break in `server.ts`, and to pass on the code as it is.

| # | The break | The test that now fails on it: the host... |
|---|---|---|
| G1 | The welcome is sent after the engine started | sends the welcome first when an engine sends a frame while it is being started |
| G2 | The place is free before the engine is gone | refuses a new session with 4503 when the only one is closed but its engine has not ended |
| G2 | `liveEngines` goes down before the engine is gone | counts an engine as live when its session is closed but the engine has not ended |
| G3 | `close()` does not wait for engines that are ending | 's close resolves only when an engine that was already ending is gone |
| G4 | An engine whose end fails keeps its place for ever | frees the place when the engine's end is rejected |
| G5 | The log says another code than the client's | logs the code that the client closed with when a client closes its session |
| G5 | The log says 1000 for a lost link (the code that `sendable` gives) | logs 1006 when a client vanishes without closing |
| G5 | The session's `error` listener is missing | logs 1011 when the socket fails |
| G6 | The "connect" line has no counts | logs how many sessions of how many run when one connects |
| G7 | Any number of notes of an engine is logged | logs at most 3 notes of a session when its engine makes more |
| G7 | A note is not cut | logs the first 120 characters of a note when it is longer |
| G7 | A note is not cleaned | logs a question mark for each character of a note that is not plain ASCII |
| G8 | The refusals that were left out are said only at the next refusal | says how many refusals it left out at the next heartbeat when no other refusal comes |
| G9 | The silence is not counted anew when the engine has caught up | keeps a session when its engine was behind for nearly as long as a silent client is given, and the next heartbeat comes after that time |
| G10 | A client that never answers the close holds its socket | drops the socket within 3 s when the client does not answer the close |
| G10 | A paused socket is not read again at the end | finishes the close without waiting for a timer when the client was not being read |

**What to know when a guard fails during the move:**

- **G3** also needs the order in `close()`: the host answers requests until the engines are gone, and only then stops to listen.
- **G10** takes `setTimeout` into its own hands, so it needs no real waiting. The timer of `end` must stay a plain `setTimeout`.
- **`server.test.ts`, "closes a session that has had more than the limit waiting to be sent for longer than the grace time, and not one that catches up in time"**, depends on the speed of the computer. In the container, with other jobs beside it, it failed on the unchanged code 10 times in 12. On a busy computer, run it alone before you blame the move.

**A fault of 0.9.0 found by reading, not by running:** a client that is not read because its engine is behind (line 378) cannot be heard, so after 60 s the heartbeat closes it as silent. It needs more than 128 MiB waiting for the engine, so an ordinary page does not get there. Do not repair it in the clean-up. In stage A it goes away, because the host goes on reading (contract, 3.3).

**Without a test, and why:**

- The refusal "cannot raise the frame limit of this version of ws" (line 356). It needs another version of `ws`. Compare it by eye.
- The test for `closing` in `sendFrame` (line 440). The next test, for an open socket, gives the same result, so no test can tell.
- The change of 1005 and 1006 into 1000 in `sendable` (line 159). These codes come only from a socket that is closed already, and then `end` sends nothing.
- "one frame, one message" (line 413). `ws` is set to give an `ArrayBuffer`, so the line is not reached.

## 5. Done when

- `server.ts` has no `Session` and no `encodeMessage` in it, and of the engine only the type `EngineFactory` in `HostOptions`. `sessions.ts` has no `Host` header, no origin, no code and no HTTP in it.
- No existing test was changed. If one has to be, something else than a move was done.
- The tests of section 4 (`desktop/sessionGuards.test.ts`) pass on the old code, which they do, and on the new.
- The five desktop test files (`server`, `remote`, `sessionGuards`, `engine`, `main`) pass, with the numbers in the commit message.
- The rows of "What it costs" are not measured again: nothing they depend on has changed.

What it does **not** do: the `ws` field `_receiver._maxPayload` stays (in stage A it raises the limit to 256 KiB + 8 in place of 128 MiB); the item "1006 in place of 1009, about 2 times in 10" of the backlog stays; no name in a log changes.
