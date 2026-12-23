# 0.11.0: reconnect, then shared runs (draft)

**Ready to build from, once phone check 12 and the memory attacks are done.** Rewritten on 2026-12-23. The word "draft" stays in the title because other pages cite it. Nothing described here is built. No figure below comes from a phone or from real Wi-Fi: section 8 lists the values that check 12 may change.

**What this version replaces.** The first draft had two holes: commands made while the link was down were lost, and a viewer had no way to say hello. It also sent only "the last snapshot" after a reconnect, which would have lost cards and left a gap in the history.

| First draft | Now | Why |
|---|---|---|
| After a reconnect the host sends the last snapshot and the last status | The host sends everything the page did not receive, in order | A snapshot holds only the cards made since the previous one, so a skipped snapshot loses danger cards |
| `welcome` gives a resume token | The page makes the key and sends it in its first hello | A welcome that is lost would lose the token, and leave a session nobody can reach |
| A page that was reloaded can resume (`sessionStorage`) | Not in 0.11.0 | Parked in `../BACKLOG.md` until reconnect works. The key stays in the page's memory only |
| `list` after `welcome` | `list` and `view` are modes of the hello | A viewer needs no engine and must not take a session |
| A viewer gets the scenario and a replayed log of commands, 8 viewers | A viewer gets the present state, then what is new, 4 viewers | A log grows without end, and replaying it needs an engine in the viewer |
| Lanes H2 and Q | Lanes W, H2 and Q | The wire is used by both sides, so it comes first and has one owner |

**Order for 0.11.0.** Phone check 12 (`../PHONE-CHECKLIST.md`; why: section 4.6 d of `../0.10.0/CONTRACT-0.10.0.md`) comes back before any change of behaviour. The memory attacks of 0.9.0 are repeated before the host clean-up (heavy: ask the owner first). Then: the clean-up (`HOST-CLEANUP.md`), reconnect (stage A), shared viewing (stage B). Work that changes behaviour is collected on `feature/0.11.0-desktop-link`, see "Held branches" in `docs/GITFLOW.md`.

The rules for every lane are section 2 of `../0.10.0/CONTRACT-0.10.0.md`.

## 1. The idea in five sentences

1. The link carries two numbered streams, one in each direction. **A lost link is only a long delay in both.**
2. Each side keeps what it sent until the other side confirms it, and after a reconnect goes on from the first part that is missing. So nothing is lost and nothing is done twice.
3. While the owner's link is down the run is parked: the engine is paused and held, and computes nothing.
4. After a reconnect the run stays paused until the person presses Play.
5. A viewer is different. It gets the present state and what is new, may miss pictures (and is told so), and can never command the engine.

**Why a full stream and not "the latest state".** The page builds its history, its cards and its "Why here?" answers from every message in order. After a rewind the engine does not send again what it knows was sent. A stream with nothing missing makes edits, rewinds and history right with the code that exists. The cost is memory for what is not yet confirmed (section 5).

## 2. The hello

### 2.1 The modes

The first frame of a connection is TEXT, JSON, at most 4096 bytes, within 5 s, as in 0.9.0.

| Mode | Fields besides `type: "hello"`, `protocol: 3`, `mode`, `code` | Answer when all is right |
|---|---|---|
| `new` | `key`, `attempt` | `welcome`; a session and an engine start |
| `resume` | `key`, `attempt`, `session`, `have` | `welcome`; the streams go on |
| `list` | none | `sessions`, then the host closes with 1000 |
| `view` | `share` | `welcome`; the scene follows |

| Field | Form | Meaning |
|---|---|---|
| `code` | as in 0.9.0 | The pairing code. **Every mode needs it**, so a client that 0.9.0 refused is still refused |
| `key` | 32 lower-case hexadecimal characters, from `crypto.getRandomValues` | Made by the page, once per run. It proves that a later connection is the same page. (`crypto.subtle` does not exist on a plain `http://` page; `getRandomValues` does) |
| `attempt` | whole number from 1 to 2^31 - 1 | Counts every hello the page has sent for this key. It never goes back. A hello with a number that is not higher than the last one accepted is an old one that arrived late |
| `session` | 12 hexadecimal characters | From the welcome |
| `have` | whole number, 0 or more | The last part the page has received (section 3) |
| `share` | 8 characters of the pairing code's alphabet | The share code |

**`resume` or `new`?** A page that has had at least one part confirmed says `resume`. A page that has had none says `new` again, with the same key: the host ends the old, empty session and gives its place to the new one. Without this rule a page can be refused by its own dead session (found with the model in section 11).

The answers, TEXT:

```
{"type":"welcome","protocol":3,"mode":"new","session":"…","name":"…","cores":8,"node":"…","sessions":1,"maxSessions":3,"keepS":600}
{"type":"welcome","protocol":3,"mode":"resume","session":"…",(the same facts),"have":41,"to":97,"shared":false,"viewers":0}
{"type":"welcome","protocol":3,"mode":"view","label":"…","owner":"here","keepS":600}
{"type":"sessions","protocol":3,"runs":[{"label":"…","ageS":310,"viewers":1,"full":false}]}
```

`keepS` is how long the host keeps a run without its link; 0 means never. `have` is the last part the host received. `to` is the last part it has ready: when the page has received it, the page has caught up. `list` shows shared runs only, at most 32, and never a session id, a code or a scenario.

### 2.2 The order of the host's checks

The first that fails decides the answer. Steps 1 to 4 are those of 0.9.0, in the same order.

| # | Check | If it fails |
|---|---|---|
| 1 | The address is not blocked for wrong codes | 4429 |
| 2 | It is a hello: JSON object, `type`, whole `protocol`, text `code` | 4400 |
| 3 | `protocol` is 3 | 4426, reason `protocol 3`, not counted as a wrong code |
| 4 | The pairing code | 4401, counted |
| 5 | Not for `new`: the address is not blocked for wrong keys or share codes, and has not asked for `list` too often | 4429 |
| 6 | `mode` is known and its fields have the right form | 4400 |
| 7 | `resume`: the session exists and the key is right. `view`: a shared run has that share code | 4404, counted (section 7) |
| 8 | `attempt` is higher than the last one accepted (`resume`, and `new` with a known key) | 4409 |
| 9 | The session's old connection is gone (below) | 4409 |
| 10 | `have` is between the last part the page confirmed and the last part made | 4400 |
| 11 | There is a place: a session for `new`, a viewer's place for `view` | 4503 |

**Step 9, two connections for one session.** If the host still holds a connection for that session, it pings it. An answer within 3 s means that the old page is alive: the newcomer gets 4409. No answer: the old connection is dropped with 4409 and the newcomer has the session. Why: a person who has read the key from the traffic cannot take a run away from a page that is connected. The connection keeps its place among the 16 pending ones (4 per address) during these 3 s. Only a hello that passes every check changes the stored `attempt`.

### 2.3 What each side does with what it does not know

| What | Host | Page |
|---|---|---|
| An unknown field in a hello or an answer | Ignored | Ignored |
| An unknown `mode` | 4400 | (never sent) |
| An unknown link message (section 3) | Ignored, one log line per session, counted in the limits | Ignored |
| An unknown numbered message | Confirmed, then given to the engine, which ignores it as today | Confirmed and ignored |
| A TEXT frame after the hello | 4400, ends the session | Ends the link as broken |
| A part out of order, or that belongs to another message | 4400, ends the session | Closes with 4000 and resumes from its own `have`. The second time in a row: ends the link as broken |

### 2.4 Protocol 3 against 0.9.0

Both sides refuse, with the words that 0.9.0 already has ("update the app or the host"). No side speaks both versions: the host serves the page it belongs to, so only an installed app can be older, and two protocols would double every test in this file.

| Page | Host | What happens |
|---|---|---|
| 0.9.0 | 0.11.0 | `/__firesim/host` says `protocol: 3`, so the page stops there. If it did not ask, its hello gets 4426 |
| 0.11.0 | 0.9.0 | The same, the other way. A 0.9.0 host closes with 4426, reason `protocol 2` |

`desktop/remote.test.ts` (lines 63, 79 and 103) already pins both directions for protocol 2.

### 2.5 Close codes

Those of 0.9.0 keep their meaning. New ones:

| Code | Sent by | Meaning | Does the page try again? |
|---|---|---|---|
| 4000 | page | "I give this connection up and will come back" | It is the page's own |
| 4403 | host | A viewer sent a command | No |
| 4404 | host | No such run: unknown, ended, wrong key or wrong share code. Always the same reason, so that nobody learns which | No. One exception: section 4.4 |
| 4409 | host | The run is in use by another connection, or was taken over | Before the welcome: yes, for 30 s. After it: no |
| 4410 | host, to a viewer | The run has ended | No |
| 4411 | host, to a viewer | The owner stopped sharing | No |

## 3. The streams

### 3.1 Parts

After the hello every frame is BINARY: **8 bytes in front, then at most 256 KiB**.

| Bytes | Content |
|---|---|
| 0 to 3 | `n`, unsigned, little endian. 0 = a link message. From 1: the number of this part |
| 4 to 7 | `left`, unsigned, little endian: the bytes of the message that are still to come, this part included |
| 8 … | The bytes |

- A message of the simulation (the codec frame of 0.9.0, unchanged) is cut into parts. Every part but the last carries exactly 256 KiB. `left` equals the bytes of the part in the last one.
- Each direction counts its own parts, from 1, **for the whole session and not per connection**. A viewer's connection has a count of its own that starts at 1.
- A message is given on only when its last part is there. The receiver keeps the parts in a list and joins them at the end. It never reserves memory on the word of `left`.
- `left` above the largest message (`--max-frame-mib`, 128 MiB by default): 1009.

**Why parts.** Today one picture is one frame, of 2.2 MiB at 30 m and 15.3 MiB at 10 m over 6 km. At 5 Mbit/s the second takes about 26 s (calculated). A link that is cut more often than that would never deliver one. With parts, a resume goes on in the middle of a picture. It also lets a pong pass between two parts, and the host raises the frame limit of `ws` only to 256 KiB + 8 and no longer to 128 MiB.

### 3.2 Link messages (`n` = 0)

Codec frames of at most 4 KiB, read by the host's main thread, never by the engine. They are not numbered, not kept and not sent again.

| Message | From | Fields | Meaning |
|---|---|---|---|
| `ping`, `pong` | page, host | `t` | As today |
| `ack` | both | `n` | "I have received every part up to `n`" |
| `share` | owner | `label` (at most 40 characters) | Start sharing |
| `unshare` | owner | | Stop sharing |
| `shared` | host to owner | `share` (the code) or `refused` (`memory`, `off`) | The answer to `share` |
| `unshared` | host to owner | | The answer to `unshare` |
| `viewers` | host to owner | `count` | When it changes |
| `owner` | host to viewer | `state`: `here`, `away` | The owner's link |
| `skipped` | host to viewer | `count` | Pictures left out since the last one |

`share` and `unshare` can be lost with the link. The page therefore sends again what it wants after each reconnect (the welcome says whether the run is shared). Both have the same effect done once or twice.

### 3.3 Confirming

- Each part is confirmed at once with `ack`. The host sends an `ack` **before** any part that answers what it confirms. So a page that has received an answer knows that its command was taken.
- At most **1 MiB** is sent and not yet confirmed in each direction (the window). The rest waits in the sender. Why: the time a ping waits is the time to send what is in front of it. In 0.9.0 that was 8.8 MiB at the median on a simulated 5 Mbit/s link, and pings took 13.9 s at the median and 24.0 s at the 95th percentile (`desktop/README.md`, "The throttled link"). 1 MiB takes 1.7 s at that speed (calculated).
- An `ack` above what was sent, or a part beyond the window: 1008.
- An `ack` that confirms something new does not count in the limit of 1000 messages a second. Any other one does. (On loopback a real run can confirm hundreds of parts a second.)
- When the engine is behind with the client's messages, the host stops confirming. The client's window is then full and it stops. This replaces `ws.pause()`, so pings are still answered.

**Received by the host means done.** The session lives exactly as long as its engine. If the engine dies, the session is over and nobody is told that the command worked. So no second confirmation "applied" is needed.

### 3.4 Commands made while the link is down

The page sends commands in order and keeps the encoded bytes of each until it is confirmed.

**One rule decides: a command may wait if it throws away no picture the page holds.** The pictures it would throw away cannot be computed again until the link is back.

| Command while the link is down | What happens |
|---|---|
| A fire or a change marked at the newest time; an option or the quality set there | Shown at once, waits, is sent after the reconnect |
| A fire or a change in the past; removing one; going back to compute again | Refused, with a sentence |
| Play; a jump beyond the newest picture | Refused, with a sentence. Moving inside the pictures already there works |
| "Why here?" | Refused, with a sentence |
| Pause | Already so |

- At most **64 messages and 256 KiB** wait. Then the next one is refused with a sentence. Why so few: the person sees no effect of what waits, and 64 is more marks than a person makes in a pause. The scenario (`init`) does not count.
- **Refused means refused before anything is drawn.** The page never shows a mark that will not be sent.
- When the page notices that the link is lost it pauses the run and adds a `pause` behind what waits. A `run` that was sent and not confirmed is sent again in front of it, so the engine cannot run away.
- The chip says how many changes wait.

## 4. Losing the link and coming back

### 4.1 Lanes H2 and Q: reconnect and shared sessions

This section keeps its number because other pages cite it. **Today (0.8.0 and 0.9.0):** a session is one worker per socket; closing the socket ends it; the page's only way on is *Continue on this device*, which starts again from time 0. Stage A (sections 2 to 5) replaces that with a reconnect. Stage B (section 6) adds viewers. Section 9 has the lanes.

### 4.2 When the link counts as lost

| Side | It is lost when |
|---|---|
| Page | The socket closes with 1006 or an error, or nothing at all has arrived for **20 s** (it pings every 5 s). It then closes the socket with 4000 |
| Host | The socket closes, or nothing has arrived for 60 s with a ping every 20 s, as in 0.9.0 |

| How the connection ends | What the host does with the session |
|---|---|
| 1000 or 1001 from the page (Close, *Continue on this device*, a closed tab) | Ends it, as in 0.9.0. This is a goodbye |
| 1006, 4000, a socket error, silence | **Keeps it, parked** |
| Any broken rule (1008, 1009, 4400, an error of the WebSocket protocol) | Ends it |
| The engine failed (1011), the host stops (1001) | Ends it |
| Any of these before one part was received | Ends it: there is nothing to keep |

With `--keep-minutes 0` a lost link ends the session, as in 0.9.0.

### 4.3 Parked

The host gives the engine a `pause` and **holds** it. Both are needed: after a `pause` the engine still finishes a replay, and a hold alone would leave the run "playing". The hold for a parked run and the hold for a slow link are two reasons, and the engine runs only when neither applies. An engine that is building its model cannot be stopped: it finishes that and then waits.

The host does this at **every** resume too, also when the old connection was dropped only at that moment. So "Reconnected. The run is paused." is always true.

### 4.4 The page's tries

- After 0.5, 1, 2, 4 and 8 s, then every 10 s, each time plus or minus 20 % by chance. Each try has 10 s to get its welcome. The waiting time starts again at 0.5 s only after a part or an `ack` that brought something new.
- One try at once when the page becomes visible, when the browser says `online`, or on *Try now*.
- It stops `keepS` seconds after the loss, by the clock on the wall. A page that was asleep for longer still makes one try.
- An HTTP refusal (403, 421, 503) looks like 1006 to a page. It is tried again.
- **Final at once:** 4401, 4404, 4426, 1001 from the host, 1008, 1009, 1011. A page never uses up the five wrong codes of its address. 4429: it waits 60 s, then tries again. 4503 on `new`: final.
- **One exception.** 4404 while the scenario (the first message) is not fully confirmed: the page starts over with `new` and the same key. No answer of the engine can have been seen before that, so nothing is done twice.

### 4.5 How the history joins up

Nothing special happens. The missing parts arrive in the order in which they were made, and the page handles them as if they were late.

| Situation | What happens |
|---|---|
| The link is cut in the middle of a picture | The page keeps the parts it has. The rest comes after the reconnect |
| The host was ahead of the page | The page receives the pictures it lacks. Its timeline grows, and it stays paused where it was |
| A change was marked at the page's newest time while the host was already later | The late pictures arrive first, then the change goes out, and the engine answers `rewound`. The page cuts its history there, as it does today on a slow link |
| A rewind was sent and its answer was lost | The host took it. `rewound` and the new pictures arrive after the reconnect |
| A rewind was lost | It is sent again, once |
| Cards | Each arrives once, inside its picture |

### 4.6 The states of the page

| State | Label on the map | Chip | Buttons |
|---|---|---|---|
| **Connected** | Running on the desktop | none | none |
| **Retrying** | Running on the desktop | The desktop link is down. Trying again… (and, if changes wait: "3 changes wait to be sent." or "1 change waits to be sent.") | Try now · Continue on this device |
| **Catching up** | Running on the desktop | Reconnected. Receiving what was missed… | none |
| **Reconnected (paused)** | Running on the desktop | Reconnected. The run is paused. Press Play to go on. | Closes on Play, or when tapped |
| **Given up** | Running on the desktop, as in 0.9.0 | The reason, below | Continue on this device |
| **On this device** | Running on this device again, from the start. | none | none |

The reason when it gave up:

| Cause | Words |
|---|---|
| The time is over; 1008; 1009; 1011 without a word from the engine | The desktop connection closed. |
| 4404 | The desktop no longer has this run. |
| 4401 on a resume | The desktop was started again with another code. This run is gone. |
| 4409 | Another page has taken over this run. |
| 1001 | The desktop program was stopped. |
| 4426 | The version sentence of 0.9.0 |

Said when a command is refused, or a limit is reached:

| When | Words |
|---|---|
| Play, or a jump beyond the newest picture | The desktop link is down. Play works again when it is back. |
| A change in the past, removing one | The desktop link is down. Changes in the past have to wait until it is back. |
| "Why here?" | The desktop link is down. Answers come from the desktop, so ask again when it is back. |
| 64 changes wait | No more changes can wait. Go on when the desktop link is back. |

Under the timeline and in the statistics nothing else changes. The statistics add the number of reconnects, the longest gap in seconds and what was sent again in MiB: these are the figures the next phone check needs.

**About the diagram** (ASD-STE100 Simplified Technical English). This diagram is important because the person must always know where the run is computed and if it is computed. It shows each state of the page after the desktop link opens. It shows what causes the change from one state to the next state. The page does not start the run again by itself. The page does not move the run to this device by itself.

```mermaid
stateDiagram-v2
    [*] --> Connected: welcome
    Connected --> Retrying: link lost
    Retrying --> Retrying: a try fails
    Retrying --> CatchingUp: welcome (resume)
    CatchingUp --> Retrying: link lost again
    CatchingUp --> Reconnected: the last missing part arrived
    Reconnected --> Connected: the person presses Play
    Reconnected --> Retrying: link lost again
    Retrying --> GivenUp: time over, or a final refusal
    Connected --> GivenUp: the host ended the session
    Retrying --> OnThisDevice: the person taps Continue on this device
    GivenUp --> OnThisDevice: the person taps Continue on this device
    OnThisDevice --> [*]
```

*Continue on this device* works as in 0.9.0: from the start, with the fires and changes that were marked, those that were waiting included. It is there from the first second of *Retrying*. After it the page forgets the key and stops trying. The host keeps the parked run until its time is over.

### 4.7 The link is lost while the model is being built

In 0.9.0 the page opens the link on Setup, then builds the model. If the link dies meanwhile, the building screen offers only *Back to setup* and *Try again*, which builds everything again.

1. Nothing is on the host yet, so there is nothing to resume. The page tries again with `new`, at the times of 4.4. The building screen says "The desktop link is down. Trying again…" under the current step. If the link comes back the line goes away.
2. When the model is ready and the link is not, the page waits **10 s** more.
3. Then the building screen shows the reason of 4.6 and offers **Continue on this device**, *Try again* and *Back to setup*. *Continue on this device* uses **the model that was just built**. It is never automatic.
4. If this device cannot hold the finer grid of that model (`continueRefusal` in `desktopDetailRun.ts`), the button is *Continue at the standard detail*, with the note that exists. It builds again at the standard detail. The grid never changes without a word.
5. The same offer appears if the link is given up while the scenario is being sent or the engine is starting.

The code: `app.ts` `buildAndRun` keeps the built scenario; `building.ts` `fail()` takes an optional action `{ label, note, run }`; `desktopHost.ts` gets `ready(timeoutMs)`, which resolves when the link is open and rejects with the reason.

## 5. What the host keeps of a parked session

**The whole session**: the engine with its arrays and checkpoints, the parts that are not confirmed, and a reference to the newest picture. It uses no processor time (test: section 9). The time is `--keep-minutes`, **10** by default, 0 to 120. Why 10: a phone call or a walk out of range is over by then, and the memory of a finer run is too large to keep for an hour. This is a choice, not a measurement.

**Memory.** Measured in 0.8.0 and 0.9.0, on one shared 4-core build machine, on loopback, one run per row (`desktop/README.md`, "What it costs"). Synthetic rows are a slope with one fuel.

| Run | Arrays and heap the session holds | One picture | Kept for sending again, about |
|---|---|---|---|
| Katoomba 6 km, 30 m, 1800 s | 97 MiB | 2.2 MiB | 10 MiB |
| Katoomba 9 km, 30 m, 1800 s | 175 MiB | 4.3 MiB | 12 MiB |
| Katoomba 6 km, 20 m, 600 s | 211 MiB | 5.4 MiB | 13 MiB |
| 6 km, 10 m, synthetic, 1800 s | 567 MiB | 15.3 MiB | 23 MiB |
| 9 km, 10 m, synthetic, 1800 s | 1,242 MiB | 33.8 MiB | 42 MiB |

- The first two columns are measured. The last is calculated: the 8 MiB at which the engine is held, plus one picture. In 0.9.0 the most that was ahead of a ping was more: 17.6 MiB at 30 m and 30.6 MiB at 10 m, because the hold acts a few frames late.
- Long fires need more: peaks of 1.2 GB (6 km) and 1.9 GB (9 km) at 10 m after hours (plan 15e).
- An idle host is about 70 MB (0.8.0). After a session ends, the process keeps about two thirds of its peak, so freeing a parked run does not make the process small at once.

**How it counts.** A parked session counts as one full session in `--max-sessions`, and so in the share of memory behind `--max-session-mib` (60 % of the memory divided by `--max-sessions`). It costs as much as a running one, so counting it less would break the bound of 0.9.0. The parts kept for sending again are not in the estimate; 0.9.0's send queue was not either. The memory attacks must include them.

**When every place is taken**, a `new` hello ends the run that has been parked longest, if that is more than **60 s**. Otherwise 4503. Why: in 0.9.0 a lost link freed its place, so without this rule a host with one session would refuse its own user for 10 minutes. The log says which session was ended. Its page is told "The desktop no longer has this run."

**How much is held back.** The engine is held when more than 8 MiB are not confirmed (sent or waiting), and let go below 4 MiB: the numbers measured in 0.9.0. They now count what is not confirmed, where 0.9.0 counted `ws.bufferedAmount`. That is stricter by what the kernel holds (about 4 MiB on the build machine). A link with more than 64 MiB waiting for more than 10 s is closed with 1008, as in 0.9.0. This clock stands still while a run is parked and starts again at the resume.

**Time to catch up**, calculated, for the last column: 10 MiB take 17 s at 5 Mbit/s and 4 s at 20 Mbit/s; 23 MiB take 39 s and 10 s. That is why *Catching up* is a state with words.

## 6. Viewers (stage B)

### 6.1 Sharing

The owner taps *Share* on the desktop label. A sheet says what will be seen and lets them change the name of the run (at most 40 characters; the default is the site's name for a demo site, and "Shared run" for any other place). After *Start sharing* it shows an 8-character **share code** and a link, `http://HOST:PORT/#code=CODE&watch=SHARE`. The part behind `#` is not sent to a server. The page reads it once and removes it from the address bar, as it does with `#code=`.

A viewer needs **both** codes. Why two: everybody who may use the desktop has the pairing code, and that must not open every run.

Before sharing, the engine checks its estimate plus twice the size of the scenario message against `--max-session-mib`. If it does not fit: `refused: "memory"`. `--max-viewers` is **4** per run (0 = sharing is off, `refused: "off"`). Viewers do not count in `--max-sessions`: they have no engine.

### 6.2 What a viewer gets

1. `scene`: the scenario, the fires, changes and options marked so far, and every card so far. The engine's worker encodes it once, at the first viewer, and the host keeps it while the run is shared (6.5 MiB for Katoomba at 6 km and 30 m, 29.9 MiB at 10 m).
2. The newest picture, if it is still valid. After a rewind that made it wrong: "Waiting for the next picture from the desktop."
3. Then what is new: pictures, `cards`, `marks` (the full list of fires, changes and options, after each change), `rewound`, `status`.

`scene`, `cards` and `marks` are new messages of the codec, made only while a run is shared. The worker marks each frame it hands to the host with its kind and its time, so that the host's main thread never decodes one. The worker must not call `sim.snapshot()` for a viewer: that takes the waiting cards away from the owner.

**What a viewer does not have**, and the page says it: the time before they joined ("You see this run from the moment you joined."); "Why here?"; roads, homes and place names, which the page never sends to the host.

### 6.3 A slow viewer never slows the owner

- A viewer never causes a hold of the engine.
- `cards`, `marks`, `rewound` and `status` are never left out. Pictures are: at most one is on its way to a viewer, and when it has arrived the newest one follows. The page says "Some pictures were skipped: this link is slower than the run." and leaves the gap in the timeline as it is.
- While the owner's link is behind (more than 4 MiB not confirmed) no new picture is started for a viewer.
- A viewer that confirms nothing for 60 s, or has more than 1 MiB of small messages waiting, is closed with 1008.
- Wi-Fi is shared by all. A viewer still takes air time from the owner, and the host cannot prevent it. The sheet says: "Each viewer uses the same Wi-Fi as you."

### 6.4 Who leaves, and what the others see

| What happens | The viewer sees |
|---|---|
| A viewer leaves | Nothing. The owner's count goes down |
| A viewer's link is lost | It tries again with `view`, at the times of 4.4, and gets a new `scene`. "The desktop link is down. Trying again…" |
| The owner's link is lost | "The person who runs this lost the link. The run is paused." The viewer stays |
| The owner comes back | The line goes away. The run is still paused |
| The owner stops sharing | 4411: "The owner stopped sharing this run." The pictures stay on the screen |
| The owner closes the run, its time is over, or its engine failed | 4410: "This run has ended." |
| The owner continues on their own device | 1000 or, if the link is down, the end of the kept time: as the row above |

Stopping makes the share code useless at once. Sharing again makes a new one. The code stays valid through a reconnect of the owner.

### 6.5 A viewer cannot command

The host refuses, not only the page. A viewer's connection has no way to the engine in the code: it is another type of object, without `receive`. A viewer may send `ping` and `ack`. Any part with `n` of 1 or more, `share` or `unshare`: closed with 4403. Its frames may be 4 KiB + 8 at most.

The page of a viewer shows "Watching a run on the desktop (read-only)" and has no Play, no tools for fires, changes or options, and no "Why here?". It can move through the pictures it has, turn the map and choose layers.

## 7. Security

### 7.1 What a person on the same network can do

**There is no TLS. A person who can read the traffic of the network can read everything**: the pairing code, the key, the share code, the scenario and the pictures. This was so in 0.9.0 (without the last two codes) and Setup says it where an address is typed ("The link is not encrypted: use a network you trust.").

| That person can | In 0.9.0 | In 0.11.0 |
|---|---|---|
| Use the pairing code to start their own session | Yes | Yes |
| See the owner's run | Yes, from the traffic | The same; also as a viewer, if it is shared |
| Take over a run whose page is connected | No, unless they can change the traffic | The same: step 9 of 2.2 |
| Take over a run that is parked | (it did not exist) | **Yes.** They have the key. The owner's page then says "Another page has taken over this run." In 0.9.0 that run was already lost |
| End a parked run | (it did not exist) | Yes, with the key, or by filling the places after 60 s |

A person who can **change** the traffic can do anything, in both versions. Only TLS would help, and it is not in 0.11.0.

### 7.2 Secrets

| Secret | Entropy | Lives until | Kept where |
|---|---|---|---|
| Pairing code | 40 bits | The host stops | As in 0.9.0 |
| Key | 128 bits | The session ends | The page's memory only; the host keeps a SHA-256 digest |
| Share code | 40 bits, from `crypto.randomInt` | Sharing stops or the session ends | The host's and the owner's memory |

- All are compared in constant time, on digests, like the pairing code.
- The key does not change at a reconnect. A new one would travel over the same open link, so it would protect nothing, and a lost welcome would lock the page out.
- A page that makes a weak key harms only its own run.
- **Never in a log:** a code, a key, a share code, any wrong guess, the content of a hello, a label, a scenario. The log gets one line for each of: parked, resumed (and "from another address" if so), ended because its time was over, ended for its place, shared, not shared any more, viewer in, viewer out.

### 7.3 Limits

| Limit | Value |
|---|---|
| Wrong pairing codes | As in 0.9.0: 5, then 60 s for that address |
| Wrong keys and share codes (4404) | The same numbers, **in a counter of their own**. A right pairing code clears the first counter, so with one counter a person who has the code could guess share codes for ever. **Nothing right clears this one**, only time: a person could otherwise resume a run of their own after every fourth guess. It stops `resume`, `view` and `list`, not `new` |
| `list` | 20 a minute for an address, then 4429 |
| Guessing a share code | 5 tries a minute from one address. All 2^40 codes from 254 addresses would take about 1,600 years (calculated) |
| Pending connections, hello size and time, 20 pings and 1000 messages a second, 128 MiB for a message, 32 MiB of marks | As in 0.9.0 |
| Sessions, parked ones included | `--max-sessions` |
| Viewers | `--max-viewers` for each run |
| One frame after the welcome | 256 KiB + 8, where 0.9.0 took 128 MiB |

**Using up memory.** A person with the code can fill every place, as in 0.9.0. New: they can leave, and each place stays full for up to 60 s, or 10 minutes if nobody asks for it. The memory stays inside the same bound, because a parked session counts in full. A parked session cannot grow: nothing comes in and nothing is computed.

**Not weaker than 0.9.0**, point by point: every mode needs the pairing code; the checks before it are the same and in the same order; Host and Origin checks are untouched; the frame limit is smaller; the memory bound is the same. What is new and has no earlier version to compare with is the parked run (7.1).

### 7.4 A test for each refusal

In `desktop/sessions.test.ts` or `desktop/server.test.ts`, with the test form of the project.

| The host refuses … | Code |
|---|---|
| a resume, a list and a view when the pairing code is wrong (three tests) | 4401 |
| a hello when its mode is unknown | 4400 |
| a hello when its key, attempt, have, session or share has the wrong form (one test for each) | 4400 |
| a resume when the session does not exist | 4404 |
| a resume when the key is wrong, with the same words as for an unknown session | 4404 |
| a sixth wrong key, also when the pairing code was right each time, and also when a run of the same address was resumed in between (two tests) | 4429 |
| a view when the share code is wrong; when sharing was stopped; when the session has ended | 4404 |
| a resume when its attempt is not higher than the last | 4409 |
| a resume when the connected page answers the ping; and keeps that page's run going | 4409 |
| a `new` with the key of a run whose page is connected | 4409 |
| a hello with a very high `attempt` from a second page, and still takes the first page's next resume | 4409 |
| a resume when `have` is above what was made; when it is below what was confirmed | 4400 |
| a part out of order; a part beyond the window; an `ack` above what was sent | 4400, 1008, 1008 |
| a message when `left` is above the limit, without reserving the memory | 1009 |
| a frame above 256 KiB + 8 | 1009 |
| a command, a `share` and an `unshare` from a viewer, and the engine receives nothing (three tests) | 4403 |
| a viewer above `--max-viewers` | 4503 |
| sharing when the memory does not allow it | `refused` |
| the 21st `list` in a minute | 4429 |
| a new session when every place is taken and none has been parked for 60 s | 4503 |

And one that searches the whole log for the code, the key, the share code, a wrong guess of each, the label and a mark after a session that did everything (the test at `server.test.ts:490` is the model).

## 8. Values that wait for the phone

Each is a constant with this name in `src/sim/remote/wire.ts` (host-only ones in `desktop/`), a default, and no other place where it is written. Check 12 copies the statistics, which hold the delay of the link.

| Value | Default | From where | What would change it |
|---|---|---|---|
| Waiting time between tries | 0.5, 1, 2, 4, 8, then 10 s | Chosen | How long the phone needs to be back on Wi-Fi after it was off. If it is regularly more than 15 s, start at 2 s |
| Time for one try | 10 s | 0.9.0's time for a welcome | A connect that takes more than 5 s on real Wi-Fi: 20 s |
| Silence before the page gives a connection up | 20 s | Four pings | The 95th percentile of the delay while a finer run plays. If it is more than 7 s: three times that value |
| Ping of the page | 5 s | 0.9.0 | A phone that loses the link when nothing is sent for less than 5 s |
| Host's ping and silence | 20 s, 60 s | 0.9.0 | A phone in the pocket that is dropped although it comes back: the time it was away |
| Window | 1 MiB | Calculated, 3.3 | Speed and delay of the real link: at least twice speed times delay. At 200 Mbit/s and 30 ms that is 1.5 MiB, so 2 MiB |
| Size of a part | 256 KiB | Chosen: 0.4 s at 5 Mbit/s | With the window: a quarter of it or less |
| Held above, let go below | 8 MiB, 4 MiB | Measured in 0.9.0 on a simulated link | Time to catch up after a cut. If it is more than 20 s at the real speed: 4 and 2 MiB |
| Kept without a link | 10 min | Chosen | How long the phone was away in real use |
| Wait at the end of the build | 10 s | Chosen | As the first row |

**Check 12 as it is written does not measure three of these**: how long the app needs to notice that Wi-Fi is gone, how long the phone needs to come back, and the speed of the link. One more step would: *while the finer run plays, turn the phone's Wi-Fi off, note when the app says something, turn it on again after 20 s and note when the browser reaches the computer.* Without these figures the defaults above are used, and the statistics of 0.11.0 give them afterwards.

## 9. Lanes

All on `feature/0.11.0-desktop-link`. The clean-up (`HOST-CLEANUP.md`) is merged first.

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **W** the wire | parts, windows, the hello's forms, the controller that comes back by itself | `src/sim/remote/*` with new `stream.ts` (pure, used by both sides) and `hello.ts` (pure: read and check a hello) | `desktop/*`, `src/ui/*` |
| **H2** the host | sessions that are parked, resumed, ended; later viewers | `desktop/*` | `src/ui/*`, `src/sim/remote/*` |
| **Q** the page | states, words, refused commands, the building screen; later sharing and watching | `src/ui/desktop*.ts`, `runController.ts`, `session.ts` (hooks only), `app.ts` and `modules.ts` (4.7 only), `screens/building.ts`, `screens/desktopBar.ts`, `screens/engineRow.ts`, `screens/debugStats.ts` (three figures), new `screens/shareSheet.ts`, `screens/watch.ts`, `e2e/desktopStub.ts`, `e2e/desktop-*.spec.ts` | `desktop/*`, `src/sim/remote/*` |

Nobody changes `src/sim/host.ts` or `src/sim/simulation.ts`. The results must be the same: the test at `desktop/engine.test.ts:140` compares the hashes.

### 9.1 The interfaces, committed first by lane W (step 0)

```ts
// src/sim/remote/stream.ts: no DOM, no Node, no clock
export class PartSender {
  constructor(o?: { partBytes?: number; windowBytes?: number });
  /** Queue one codec frame. Returns the number of its last part. */
  push(message: Uint8Array): number;
  /** The next frame to send on this connection, or null: nothing is left, or the window is full. */
  next(): Uint8Array | null;
  /** An ack. False: it is above what was sent (a broken peer). */
  confirm(n: number): boolean;
  /** A new connection; the peer has `have`. False: outside what can be sent again. */
  resume(have: number): boolean;
  /** Number everything again from 1 (`new` again: nothing of the first message was fully confirmed). */
  restart(): void;
  readonly confirmed: number;
  readonly last: number;
  readonly unconfirmedBytes: number;
  readonly waitingMessages: number;
}
export class PartReceiver {
  constructor(o: { maxMessageBytes: number });
  take(frame: Uint8Array): { kind: 'link' | 'message'; bytes: Uint8Array } | { kind: 'more' } | { kind: 'broken' | 'tooBig' };
  readonly got: number;
}

// src/sim/remote/index.ts: RemoteConnection gets
export type LinkState =
  | { kind: 'open' }
  | { kind: 'down'; sinceMs: number; waiting: number }
  | { kind: 'catchingUp' }
  | { kind: 'restored' }
  | { kind: 'ended'; why: 'time' | 'gone' | 'newCode' | 'taken' | 'stopped' | 'version' | 'closed'; sentence: string };
state(): LinkState;
onState(cb: (s: LinkState) => void): () => void;
tryNow(): void;
/** May this command wait? False also when 64 messages or 256 KiB wait. */
canQueue(message: ToWorker): boolean;
stats(): { reconnects: number; longestGapMs: number; sentAgainBytes: number };

// desktop/sessions.ts (made by the clean-up): added by H2
detach(s: Session): void;
resume(s: Session, connection: Connection, have: number): void;
findByKey(key: string): Session | null;
endLongestParked(minMs: number): boolean;

// desktop/engine.ts, stage B
frame(bytes: Uint8Array, kind: 'ready' | 'snapshot' | 'status' | 'rewound' | 'explain' | 'error' | 'cards' | 'marks' | 'scene', time: number): void;
share(on: boolean): void;
```

`onClosed` keeps its meaning: once, when the link has **ended**. It is not called while the page is retrying.

### 9.2 Order and proof

| Step | Lane | What | Proof (all in Node unless said) |
|---|---|---|---|
| 0 | W | The interfaces above, the constants, `protocol: 3` in one place | Type-check |
| 1 | W | `stream.ts`, `hello.ts` | Every rule of 3.1 and 3.3 has a test. One test with random cuts, late frames and restarts (section 11 is the model): what comes out is what went in, once and in order |
| 1 | H2 | Parked, resume, keep time, places, limits, flags `--keep-minutes`, the log | Fake engines as in `server.test.ts`. 7.4 without the viewers. A parked engine got `pause` and `hold` and made no picture in 2 s of a real run |
| 1 | Q | States, words, refused commands, building screen | The stub in `e2e/desktopStub.ts` gets `state()`; node tests for the words and for which command may wait |
| 2 | W, then H2 | The controller against the real host in one process | A `cut` helper in `desktop/testHelpers.ts` drops the socket at a chosen frame. **Each row of 11.1 is one test.** The hash of a run that was cut 5 times equals the hash of one that was not |
| 3 | Q | A browser against the real host | `e2e/desktop-real.spec.ts`: the socket is killed in a run; the page comes back paused; Play goes on; a fire marked in between is there. The host is killed: test 4 of today, with the new words |
| 4 | H2 | `desktop/linkMeasure.ts` in protocol 3 | The rows of 0.9.0 again, in the container. The delay at 5 Mbit/s goes down. **On loopback the run takes at most 10 % longer than 0.9.0 on the same machine on the same day**, otherwise the window is too small |
| 5 | H2 | Stage B, host | 7.4 for viewers. A viewer that never reads: the owner's run has the same number of holds and pictures as without it |
| 5 | W | `scene`, `cards`, `marks` in the codec; `watchRemote()` | Codec round trips |
| 5 | Q | Share sheet, list, the watching page | e2e with two pages: a late viewer sees the fire, the marks and the cards of the owner; no control for the run is there |
| 6 | all | `desktop/README.md`, Help, the memory attacks again with parked sessions and viewers | Heavy: the owner's yes |

Steps with the same number run at the same time. Q does not wait for the host in step 1: it works against the stub.

Tests of today that change with intent, and nothing else: those that say `protocol: 2`; the frame limits (`server.test.ts:351`, `:369`, `:381`, `:862`, `main.test.ts:218`), which become a limit of the message; `server.test.ts:606` and `:626`, where the host stops confirming in place of stopping to read; `server.test.ts:247` and `engine.test.ts:658`, where a dropped link now parks (they keep their old meaning with `--keep-minutes 0`); `engine.test.ts:230`. A test that a document cites keeps its name.

**Size of the page.** The JavaScript is 1,002.0 of 1,060 kB. Everything new is in chunks that load only with the desktop engine, and stage A and B together may add at most 12 kB.

**Ports:** previews H2 4411, Q 4412, W 4413; real hosts in tests H2 4511 to 4513, Q 4514 to 4516, W 4517 to 4519.

## 10. Decided here, and not in 0.11.0

Decided here, each a default that the owner can change: 10 minutes; the run stays paused after a reconnect; a parked run gives way to a new one after 60 s; two codes for a viewer; 4 viewers; viewers see nothing from before they joined; the owner's pictures are never left out on a slow link (the default answer in the backlog).

Not in 0.11.0: a run that goes on after the page was reloaded; a run that computes without its page; TLS; a viewer who takes over; "Why here?" for a viewer; one page and host that speak two protocols.

## 11. The attack on this contract

### 11.1 Walked through by hand

"Cut" means that the link dies without a word, and that each side notices at another time.

| # | Where it is cut | What happens |
|---|---|---|
| 1 | While connecting | No session. `new` again |
| 2 | After the hello was sent, before it arrived | As 1 |
| 3 | After the hello arrived, before the welcome is back | The host has an empty session. The page says `new` with the same key and gets its place |
| 4 | After the welcome, before the first part | As 3 |
| 5 | Inside the scenario | The parts that arrived stay. The page resumes and sends the rest |
| 6 | Inside the scenario, and no confirmation came back | The page has nothing confirmed and says `new`. The host drops the parts it had |
| 7 | Scenario complete, its last confirmation lost | The page resumes, `have` in the welcome confirms it, `ready` follows |
| 8 | While the engine builds or starts its air | It finishes that, then waits. `ready` waits for the page |
| 9 | Inside a picture | The rest of the picture follows |
| 10 | Between a command and its confirmation | The welcome says whether it was taken. If yes, it is not sent again. If no, it is |
| 11 | Between `run` and its confirmation | `run` may be sent again, and the page's `pause` is behind it. The run is paused |
| 12 | While catching up | Again from the last part received. Less is missing each time |
| 13 | Twice in a row, the second time before the welcome | `attempt` grows. The first hello, if it arrives late, is refused with 4409 and touches nothing |
| 14 | Only the page notices | The host still holds the old connection. Its ping is not answered in 3 s, and the page has its session. If the page's 4000 arrived, there is no wait |
| 15 | Only the host notices | The host parks. The page's next ping meets a closed socket, or 20 s pass |
| 16 | The old connection is alive, only slow | 4409, and the page tries again for up to 30 s. Its 4000 arrives in that time, because the connection is alive |
| 17 | Two pages with the same key at the same time | One is connected and answers the ping: the other gets 4409 |
| 18 | Two pages, one after the other | The second gets the parked run. The first one's `attempt` is too low, and it says "Another page has taken over this run." |
| 19 | The host was restarted, with a new code | 4401, final, one wrong code counted. The offer |
| 20 | The host was restarted with the same `--code` | 4404. If the scenario was not complete: `new`. Otherwise the offer |
| 21 | The run was ended for its place, or its time was over | 4404, the offer |
| 22 | The page slept longer than the time | One try, then the reason |
| 23 | The page closes the tab while the link is down | No goodbye arrives. The run stays parked until its time is over or its place is needed |
| 24 | A change is marked at the page's newest time while the host was later | 4.5, third row |
| 25 | 5 cuts, each before the first part | No wrong key is counted: the page says `new`, not `resume` |
| 26 | The owner's link is cut while sharing starts | The welcome says `shared`. If it is false and the owner wanted it, the page asks again. If it is true, the host sends `shared` with the code again after the welcome |
| 27 | A viewer joins while the owner is away | The scene and the newest picture, and "lost the link" |
| 28 | The engine dies while the run is parked | The session ends. 4404 at the next try |
| 29 | The host stops confirming because its engine is busy, and the link is cut then | The host tells in its welcome what it **received**, confirmed or not |

### 11.2 What broke, and was fixed

| Found | Fixed by |
|---|---|
| With one picture in one frame, a link that is cut often never delivers a 15 MiB picture | Parts (3.1) |
| A lost welcome left an empty session, which then refused its own page on a host with one place | The page makes the key; `new` with a known key takes the place (2.1) |
| A hello that was late replaced the page's own newer connection | `attempt`, on `new` as well as on `resume` (2.2, step 8) |
| `have` of a late hello was below what the host had already dropped | The same |
| A person with the key could take a connected run | The ping of the old connection (2.2, step 9) |
| Five cuts at the start would have blocked the page's address for a minute | `new` and not `resume` when nothing is confirmed (2.1) |
| A `run` that was sent again started the engine with nobody there | The page's own `pause` behind it; the host pauses at each resume (3.4, 4.3) |
| `pause` alone did not stop a replay | Pause and hold (4.3) |
| A confirmation held back to save traffic could arrive after the answer it belongs to, and the page would do the command twice after starting over | The host confirms first (3.3) |
| A share code could be guessed without end by somebody with the pairing code, and still by somebody with a run of their own | A counter of its own, which no success clears (7.3) |
| A stranger with the key and a very high `attempt` could lock the page out, although refused | A refused hello does not change `attempt` (2.2) |

### 11.3 Tried with a model

A throw-away program modelled the page, the host, the parts, the window, frames that arrive late on an old connection, cuts seen by one side only, hosts that restart, and a second page that has the key, with one place on the host. It has no time, no real socket and no engine. It is not in the repository.

- 100,000 random sequences with the rules above (762,112 cuts, 141,072 restarts): no message lost, none given twice, none out of order. A sequence ended either complete, or with a final refusal and the part that had arrived in order.
- 20,000 sequences with a second page that has the key: a connected run was never taken.
- With one rule taken out, 20,000 sequences each: without `attempt`, 9 sequences broke (`have` outside what the host still had). Without the known key, the page was refused by its own dead session 8,749 times. Without the ping of the old connection, a connected run was taken 1,336 times. So the model does see these faults.
- **570 of the 100,000 sequences ended with "taken over" although no other page was there** (and 30 more before the scenario had started). In the model a page gives up after four refusals without time between them. The contract gives it 30 s (2.5). Step 2 of 9.2 must show that this is enough.

### 11.4 Not checked

- Nothing was run on a phone, on Wi-Fi, or in a browser. How a browser answers a ping on a connection it is closing is not known; the contract works in both cases (14 and 16).
- How long a phone's browser holds back `ack` while it draws. If long, the window is the limit of the speed: step 4 of 9.2 and the statistics show it.
- The memory with parked sessions and viewers. The bound is a calculation until the attacks are repeated.
- A 9 km run at 10 m on a slow link. Two pictures of 34 to 39 MiB are more than the 64 MiB that may wait for 10 s, so the host may close it with 1008. 0.9.0 has the same limit.
