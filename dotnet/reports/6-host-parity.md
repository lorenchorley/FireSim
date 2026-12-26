# The desktop host: Node and C# side by side

`dotnet/Fs.Host` is the port of `desktop/`. `dotnet/conformance` runs the same checks against both hosts:

    node conformance/run.mjs node     # the TypeScript host
    node conformance/run.mjs cs       # Fs.Host (build Fs.Host.Cli and conformance/Launcher in Release first)

Result on 2026-12-24, in the Linux container: **72 of 72 on each host**. Each test id below is the start of a test name in
`dotnet/conformance/`; "unit" is a test of `dotnet/Fs.Host.Tests`. Line numbers are those of the files at the commit of this
report.

## Plain requests
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Host header not a name of this computer: 421, empty body, `no-store`, connection closed (requests) | server.ts:224 | Server.cs:328 | H01 |
| Same on the WebSocket handshake: 421 | server.ts:277 | Server.cs:418 | U01 |
| What a Host may be: IPv4 or bracketed IPv6 literal, `localhost`, a listed name; at most 255 characters, port at most 65535 | security.ts:98 | Security.cs:89 | H01, H02, unit `HostAllowed_*` |
| Names of the computer: its name, `<name>.local`, the `--allow-host` ones | security.ts:108 | Security.cs:101 | H02 |
| No Host header: HTTP/1.0 gets 421, HTTP/1.1 gets 400 from the server itself | security.ts:98 | Security.cs:89 | H03, H04 |
| A refused Host is logged once per name, at most 32 names, 80 printable characters | server.ts:217 | Server.cs:312 | G03 (the 32 cap: not tested) |
| `/__firesim/host` says `app`, `protocol`, `requiresCode` and nothing else | server.ts:197 | Server.cs:86 | P01 |
| CORS: a listed origin only gets itself back, never `*`, never credentials; `Vary: Origin` | server.ts:233 | Server.cs:341 | P02 |
| Preflight of a listed origin: 204, GET/HEAD/OPTIONS, 600 s, private network header when asked | server.ts:235 | Server.cs:343 | P03 |
| Probe takes GET and HEAD only: 405 with `Allow` | server.ts:241 | Server.cs:354 | P04 |
| One-use link: only with `--open`, only a GET spends it, 302 once then 410, `no-store`, `no-referrer` | server.ts:250 | Server.cs:369 | O01, O02, O03 |
| One-use token: 32 random bytes, 60 s, at most 8 kept, at most 256 characters read, compared by digest | openToken.ts:10, openToken.ts:50 | OpenToken.cs:7 | unit `Redeem_*`, `Issue_AboveTheCapacity_*` |
| An error while serving: 500 `text/plain`, or the connection dropped | server.ts:269 | Server.cs:291 | not tested |

## Static files
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Static files take GET and HEAD only: 405 | staticFiles.ts:85 | StaticFiles.cs:217 | F05 |
| Path normalised as a WHATWG URL does; an unreadable target: 400 | staticFiles.ts:88 | StaticFiles.cs:52 | F02, unit `Pathname_*` |
| Bad percent encoding: 400 | staticFiles.ts:47 | StaticFiles.cs:93 | F01 |
| NUL or backslash after decoding: 400 | staticFiles.ts:54 | StaticFiles.cs:128 | F01 |
| A `..` segment after decoding: 400 | staticFiles.ts:56 | StaticFiles.cs:130 | F01, unit `Resolve_*` |
| A dot file or dot folder: 404 | staticFiles.ts:57 | StaticFiles.cs:131 | F03 |
| Outside the folder, also through a link or a junction: 404 (400 before links are followed) | staticFiles.ts:60 | StaticFiles.cs:142 | F04 |
| Only a regular file; no folder listing; a folder gives its `index.html` only at the root | staticFiles.ts:70 | StaticFiles.cs:149 | F03 |
| `index.html` `no-store` and no ETag; `/assets/` immutable for a year; the rest `no-cache` | staticFiles.ts:94 | StaticFiles.cs:232 | F06 |
| ETag from size and time; a matching `If-None-Match`: 304; HEAD has no body | staticFiles.ts:103 | StaticFiles.cs:240 | F07 |
| `nosniff` and `no-referrer` on every static answer; content type from the extension | staticFiles.ts:76 | StaticFiles.cs:44 | F06 |

## The handshake
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Path other than `/__firesim/engine`: 404; unreadable target: 400 | server.ts:284 | Server.cs:431 | U01 |
| Origin: none, the page this host served, or a listed one; else 403 and a log line | server.ts:286 | Server.cs:437 | U01, U02, unit `OriginAllowed_*` |
| At most 16 connections that wait for a hello, 4 from one address (one IPv6 /64): 503 | server.ts:290 | Server.cs:446 | L01, L02 (the /64 grouping: unit `LimitKey_*`) |
| Method not GET: 405; bad `Upgrade`, key or version: 400 (version header `13, 8`); bad subprotocol list: 400 | server.ts:291 | Server.cs:496 | U03, U04 |
| No compression (`permessage-deflate` not offered) | server.ts:210 | Server.cs:534 | U04 |
| Masking, opcodes, reserved bits, fragments, UTF-8: protocol errors end the connection | server.ts:210 | Server.cs:534 | L06 |

## Before the welcome
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Before the welcome a message is at most 4096 bytes: 1009 | server.ts:174, server.ts:210 | Server.cs:533, FrameLimitStream.cs:18 | E08 |
| No hello within 5 s: 4400; the place is given back at once | server.ts:169, server.ts:305 | Server.cs:559 | E06, E07 |
| A refused or closed connection that does not answer the close is dropped after 1 s | server.ts:151 | Link.cs:88 | L07 |
| A first message that is not a good hello: 4400 | server.ts:349 | Server.cs:595 | E05 |
| Another protocol number: 4426 with the version of the host; not counted as a wrong code | server.ts:351 | Server.cs:615 | E04 |
| Wrong code: 4401; compared by digest in constant time; lower case taken | server.ts:352, security.ts:29 | Server.cs:630, Security.cs:35 | E02, E03, unit `CodesMatch_*` |
| 5 wrong codes from one address (/64): refused 60 s with 4429; forgotten after 10 min; at most 4096 addresses; a right code clears the count | security.ts:202 | Security.cs:187 | E09, E10, unit `RateLimiter_*`, `RecordSuccess_*` |
| A handshake refused for Host or Origin does not count | server.ts:277 | Server.cs:418 | U05 |
| No free session: 4503 | server.ts:357 | Server.cs:634 | E11 |
| The code: 8 characters of 32 from the system random source; a given one is 8 to 32 letters and digits | security.ts:13, security.ts:20 | Security.cs:18, Security.cs:27 | unit `GenerateCode_*`, `NormaliseCode_*` |

## A session
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| A message is at most 128 MiB (`--max-frame-mib`), refused from the frame header, fragments counted together: 1009 | server.ts:173, server.ts:370 | Server.cs:641, FrameLimitStream.cs:20 | L03, L04, L05 |
| At most 1000 messages in a second: 1008 | server.ts:416 | Server.cs:745 | S04 |
| A text frame after the welcome: 4400 | server.ts:420 | Server.cs:753 | S01 |
| A ping (frame of at most 512 bytes) is answered by the host; more than 20 in a second: 1008 | server.ts:423, server.ts:436 | Server.cs:756, Server.cs:764 | S02, S03, unit `Pong_*` |
| Engine behind (more than 128 MiB waiting, 1024 bytes added per frame): the socket is not read until half | engine.ts:25, server.ts:387 | EngineWorker.cs:89, Server.cs:119 | S05, unit `Receive_AboveTheQueueLimit_*` |
| More than 8 MiB unsent: the engine is held; below 4 MiB it goes on | server.ts:451, server.ts:460 | Server.cs:778, Server.cs:787 | B01 |
| More than 64 MiB unsent for 10 s: 1008 | server.ts:513 | Server.cs:853 | B02 |
| A WebSocket ping every 20 s | server.ts:170 | Server.cs:538 | K01 |
| Silent for 60 s: dropped | server.ts:171, server.ts:497 | Server.cs:834 | K02 |
| Bytes that come in at 16 KiB/s or more are a sign of life; slower is not | server.ts:495 | Server.cs:832 | K03, K04 |
| At most 3 notes of the engine per session in the log, 120 printable characters | server.ts:381 | Server.cs:116 | S06 |
| Engine failed: an error frame, then 1011 | server.ts:396 | Server.cs:135 | X01 |
| Engine ended by itself: 1011 | server.ts:398 | Server.cs:145 | X02 |
| Engine cannot be started: 1011, no place kept | server.ts:404 | Server.cs:678 | unit `StartAsync_EngineThatCannotStart_*` |
| Only the close codes 1000, 1001, 1008, 1011 and 4000-4999 are sent | server.ts:164 | Server.cs:818 | X03 |
| End of a session: the socket is dropped after 2 s if the close is not answered; the place is free only when the engine has ended | server.ts:475, server.ts:480 | Server.cs:801, Server.cs:803 | X03, L08 |
| Stop: waiting connections dropped, sessions closed with 1001, engines awaited, then the port is freed | server.ts:541 | Server.cs:257 | X04, unit `CloseAsync_InProcess_*` |
| The code, a scenario and a wrong guess are never logged | server.ts:167 | Server.cs:203 | G01 |
| At most 20 lines a minute about refused connections, then the number left out | security.ts:157, server.ts:193 | Security.cs:152, Server.cs:880 | G02, unit `LeftOut_*` (the line with the number: not tested on the host) |

## In front of the simulation (the engine thread)
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Frame checks: header at most 8 MiB, at most 4096 typed arrays, depth 128, arrays aligned, in range and not shared, no `__proto__`, a `type` text | codec.ts:82, codec.ts:83, codec.ts:69 | FrameCodec.cs:101 | W01, W02 |
| A message that cannot be read: an error sentence, the session stays | engineWorker.ts:73 | EngineWorker.cs:150 | W01 |
| Until an `init`, only an `init` is taken; said once | engineWorker.ts:91 | EngineWorker.cs:171 | W03 |
| A scenario estimated above `--max-session-mib` is refused before it is built | engineWorker.ts:80, sessionEstimate.ts:98 | EngineWorker.cs:154, SessionEstimate.cs:93 | W04, unit `EstimateTests` |
| A size that is not a positive finite number (or a fine terrain that does not match) counts as infinite | sessionEstimate.ts:56 | SessionEstimate.cs:79 | W05, unit `CheckSession_ExtentNotASize_*` |
| An ember budget asked during a run is held to the same limit | engineWorker.ts:96 | EngineWorker.cs:177 | W06 |
| At most 32 MiB of fires, changes and early questions kept for a scenario | intake.ts:10, engineWorker.ts:100 | Intake.cs:4, EngineWorker.cs:186 | unit `Take_*` (not on the host) |
| Errors sent to the page: the first line only | engineWorker.ts:34 | EngineWorker.cs:223 | unit `Post_ErrorOfSeveralLines_*`, `Handle_Throws_*` |
| The run waits while the host holds it; a message is read between two steps | holdGate.ts:8 | HoldGate.cs:5 | unit `Schedule_*` |
| One engine thread for each session | engine.ts:72 | EngineWorker.cs:58 | unit `SessionTests` |

## The program
| Guard, limit, refusal or timeout | Node host | C# host | Test |
|---|---|---|---|
| Listens on 127.0.0.1 unless `--lan`, `--lan6` or `--bind`; only one of them | lan.ts:14, cli.ts:175 | Lan.cs:11, Cli.cs:144 | unit `BindAddress_*`, `ParseArgs_Wrong_*` |
| Sessions 1 to 256 (default: cores minus 1, at most 4) | cli.ts:136, cli.ts:44 | Cli.cs:41 | unit `DefaultMaxSessions_*` |
| `--max-frame-mib` 1 to 1024; `--max-session-mib` and `--worker-heap-mib` from 64 | cli.ts:139 | Cli.cs:88 | unit `ParseArgs_Wrong_*` |
| Default limit of a session: 60 % of the memory shared by the sessions, at least 256 MiB | memoryBound.ts:24 | MemoryBound.cs:13 | unit `DefaultMaxSessionMib_*` |
| Name: no control characters, at most 64 | cli.ts:81 | Cli.cs:82 | not tested |
| Exit 0 on stop, 1 port or address not usable, 2 wrong flag or no built app | main.ts:39 | Main.cs:87 | C01-C05 |
| SIGINT or SIGTERM: stop, at most 5 s | main.ts:99 | Main.cs:147 | C05 (SIGINT; SIGTERM not tested) |

## Where the framework's default differs, and what is set

| Default of ASP.NET Core / .NET | Set to | Why |
|---|---|---|
| `Server: Kestrel` header | off | Node sends none |
| Keep-alive of an idle connection 130 s | 5 s | Node's default |
| Request headers 32 KB | 16 KiB | Node's default |
| Request body 30 MB | 0 | nothing takes a body |
| Configuration files, environment variables, arguments read by the web builder | empty builder | only the code says where the host listens |
| Request logging | none (no logging provider) | paths and queries could carry a token |
| Ctrl+C handled by the host builder | taken out of the library | the program that starts the host stops it |
| Kestrel's least data rates on an upgraded connection | off | the heartbeat decides, as in Node |
| WebSocket sends only pongs unless a timeout is set | timeout of 20 days, so pings are sent | the heartbeat decides |
| `WebSocket` has no size limit of a message | `FrameLimitStream` | replaces `maxPayload` of `ws` |

## Differences on the wire or in behaviour

1. `welcome.node` is `.NET <version>`. The field name is kept; a released page shows the text as it is.
2. Kestrel's own parser answers some requests before the host does, with 400 and an empty body: a NUL in a path (Node: 400
   `Bad request`), a Host with user information (Node: 421), more than one Host header.
3. Kestrel keeps stricter limits than Node: 100 request headers, a request line of 8 KiB (414), 30 s for the headers.
4. A handshake that is not one (405, 400) gets an empty body; the `ws` package sends a short `text/html` text.
5. The Origin check is stricter: an origin with user information or a path is refused. The TypeScript accepts it
   (desktop/security.ts, `originAllowed` reads it with `new URL`). No browser sends such an origin.
6. On Windows a path segment with `:`, a final dot or space, or a device name is 404: Windows would give another file.
   Added for .NET; **not tested** (the run is on Linux).
7. A named pipe inside the built app would be answered as an empty file (Node: 404). Not tested.
8. `--worker-heap-mib` is read and not used: .NET has no heap limit for one thread. A session that runs out of memory is
   not isolated as a Node worker is.
9. A busy engine thread cannot be killed as a worker can. The host sets `IEngineCorePort.Stopping`; the session keeps its
   place until the step returns. **The simulation plugged in here must look at that token in its long steps.**
10. New flag `--dist DIR` (default: `dist` next to the program). The usage text and "Build it first" name it.

## A whole session with the real simulation

`$NODE22 conformance/real-session.mjs [tier] [extent] [seconds] [threads]` plays the same session on both hosts through the
socket: scenario of Katoomba, a fire, a run, a rewind to a third of it, a change of the wind direction, five more minutes, an
explanation. Every message but the status ones is decoded and compared value by value, without `snapshot.engine` and
`stats.msPerSimMinute` (they are clock times). Result on 2026-12-24, 6 km, 900 s: **equal** on the fast tier (1 thread, 24 messages, 14.1
million values) and on the standard tier (3 threads on the C# side, 25 messages, 16.6 million values).
Also equal on the high tier at 9 km, 600 s, with 1 and with 3 threads (20 messages, 28.3 million values each). There 600 s of fire took
6.1 s on Node, 6.1 s in C# with 1 thread and 5.3 s with 3, one run each on a shared machine: not a benchmark. The host keeps 1 thread for a session.

Node 22 is the reference. With Node 24 as the TypeScript host one value of the vertical wind differs in its last bit.

## Memory and a slow link

One run each on 2026-12-26 in a shared, loaded container: an indication, not a benchmark. `conformance/measure.mjs` against
`desktop/measure.mjs`, Katoomba, 6 km, 30 m cells, 900 s of fire, resident memory of the process:

| Tier | C#, after init | C#, after 900 s | Node, after init | Node, after 900 s | Wall time C# / Node |
|---|---|---|---|---|---|
| fast | 134 MiB | 137 MiB | 210 MiB | 217 MiB | 2.2 s / 2.5 s |
| standard | 147 MiB | 158 MiB | 219 MiB | 241 MiB | 6.0 s / 6.1 s |

`conformance/link.mjs`, the same client in front of each host, 900 s of fire on the fast tier, a link of 100 Mbit/s with 10 ms:

| Scenario, hold | Host | Run | Ping, median / 95 % | Pause answered | Host peak |
|---|---|---|---|---|---|
| Katoomba 30 m, 8:4 MiB | C# | 3.3 s | 0.50 / 1.25 s | 1.3 s | 246 MiB |
| | Node | 3.2 s | 0.47 / 0.96 s | 0.9 s | 271 MiB |
| synthetic 10 m, 8:4 MiB | C# | 20.1 s | 0.97 / 1.61 s | 1.4 s | 1,072 MiB |
| | Node | 20.5 s | 0.85 / 1.51 s | 1.4 s | 773 MiB |
| synthetic 10 m, no hold | C# | closed for slowness after 14 s | 5.9 / 11.6 s | none | 1,086 MiB |
| | Node | closed for slowness after 15 s | 5.3 / 10.8 s | none | 920 MiB |

The flow control does the same on both. This table is from before the correction below: the peaks of the C# host are lower now.

### The 300 MiB more on a 10 m grid: found and corrected

Both hosts hold the same: about 540 MiB after a forced collection (`measure.mjs 6000 fast 900 10`: C# 544 MiB of heap, Node 530). The rest
was garbage. Each picture leaves 15 MiB of arrays and a frame of 15 MiB in the large object heap, and .NET did not collect that heap once in the
last 570 MiB of allocations. Other settings of the collector did less: not concurrent 1,079 to 1,102 MiB, conserve memory 957 to 988, both 880.
Now the host asks for a collection in the background after each 64 MiB (`PictureMemory.cs`). After the last session it gives the memory back.

`link.mjs`, loopback except where a row says otherwise, hold 8:4, 900 s of fire, fast tier, the three hosts in turns in a loaded container, resident memory:

| Ground | | C# before | C# now | Node |
|---|---|---|---|---|
| synthetic 10 m, 3 turns | peak | 1,100 to 1,107 MiB | 771 to 811 MiB | 757 to 776 MiB |
| | 2 s after the page left | 1,101 to 1,108 MiB | 131 to 160 MiB | 556 to 575 MiB |
| the same at 100 Mbit/s with 10 ms, 2 turns | peak | 1,074 to 1,075 MiB | 782 to 783 MiB | 767 to 821 MiB |
| Katoomba 30 m, 2 turns | peak | 232 to 238 MiB | 223 MiB | 263 to 269 MiB |
| | 2 s after the page left | 233 to 240 MiB | 106 to 107 MiB | 193 to 209 MiB |

The times of the runs differ more from turn to turn than between before and now, so they show no cost. `real-session.mjs` still says EQUAL.

At 10 Mbit/s the synthetic run with the hold did
not end within the 80 s it was given on either host (its scenario alone is 30 MiB), so there is no figure for that link.

### The same inside the application, without a host

`conformance/app.mjs`: the engine, the history and the encoded picture for the map as the Windows and Android programs use them, 900 s of fire
shown at 180×, 4 threads, simulations one after the other in one process. "Web view" also makes the text message in which a web view gets the
bytes, with the code of its package. The page's own memory is not counted. Before and now in turns, one run each in a loaded container, MiB:

| Case | Held, after a forced collection | Allocated per picture shown | Peak before, simulation 1 / 2 / 3 | Peak now | 3 s after leaving, before | Now |
|---|---|---|---|---|---|---|
| Katoomba 30 m, fast | 103 | 6 to 8 | 246 / 477 / 470 | 228 / 255 / 262 | 239 / 442 / 439 | 84 / 100 / 101 |
| Katoomba 30 m, standard | 101 to 115 | 6 to 8 | 286 / 468 / 501 | 238 / 249 / 252 | 260 / 393 / 384 | 84 / 99 / 102 |
| the same, web view | 105 to 108 | 18 to 19 (fast tier) | 449 / 550 | 282 / 296 | 389 / 504 | 95 / 105 |
| synthetic 10 m, fast | 623 to 659 | 36 to 51 | 1,634 / 2,387 / 2,179 | 760 / 823 / 827 | 1,448 / 1,524 / 1,514 | 153 / 159 / 160 |
| the same, web view | 630 to 683 | 118 to 135 | 2,357 / 2,877 | 906 / 1,013 | 1,951 / 2,484 | 178 / 182 |

The collection does not show: the longest pause was 8 to 21 ms now and 9 to 98 ms before, and the longest time that the thread of the screens did
not answer was 20 to 230 ms now and 20 to 1,667 ms before; it grows with the size of the picture on both sides. The full collection after a simulation comes one
second after the screen has gone. In the real screens (`e2e/memory.spec.ts`, three simulations of Katoomba left through the menu) the program ran at 389 to 423 MiB and went
back to 185 to 236 (two runs); before, it ran at 408 to 485 and stayed at 407 to 475 (two runs).

### The real Windows program

`FireSim.exe` of the package (commit 987046b9 [the page lets go of the map]) on a laptop with Windows 11, an Intel Core Ultra 7 255H, its own graphics and 32 GB, while other work kept
the processor and the memory busy. The program was started with an empty data folder and no test hook, the phone link off (the second run used the folder of the first). Two simulations of
Katoomba, 6 km, one after the other, two hours of fire shown at 300×. Private memory in MiB, read every half second; "web view" is the sum of the WebView2 processes that the
program started. One run for each grid. The 10 m grid was a build for this measurement only; since then the
program offers it (see "The finer grids in the Windows program").

| Simulation 1 / 2 | Program | Web view | of which the page | of which graphics |
|---|---|---|---|---|
| Setup, before the first | 46 | not complete | not read | not read |
| 30 m, Normal: peak | 324 / 303 | 701 / 721 | 254 / 270 | 377 / 386 |
| 5 s after leaving | 54 / 45 | 626 / 654 | 195 / 223 | 360 / 359 |
| 15 s after leaving | 54 / 45 | 419 / 406 | 73 / 65 | 275 / 271 |
| 10 m, Fast: peak | 1,394 / 1,337 | 1,012 / 994 | 556 / 521 | 407 / 417 |
| 5 s after leaving | 47 / 46 | 739 / 747 | 269 / 276 | 398 / 396 |
| 15 s after leaving | 47 / 46 | 428 / 436 | 59 / 65 | 295 / 296 |

- The second simulation does not come on top of the first, and the program goes back to the memory of its first screen. With 30 m the peak is near the container's (282 to 296).
  With 10 m it is higher (906 to 1,013 there), but the two are not the same run: 900 s of fire there and two hours here, and the finest level may keep 384 MiB of
  history on a computer like this one. Which part each has was not measured.
- The page keeps no picture: after a collection it held 4 MiB of arrays after each of the four simulations, and 1 before the first. It collects by itself within 15 s. The graphics
  process keeps 270 to 300 MiB, the same after both simulations. With 30 m the web view takes twice the memory of the program.
- While the fire was playing: 59.9 pictures a second with 30 m, longest pause 34 ms; 49 to 51 with 10 m, longest pause 169 ms. The longest pause of all is the first picture of the
  first simulation after a start: 2.1 s with 30 m, 0.9 s with 10 m; in the second simulation 0.4 and 0.7 s.
- An hour of fire took 12.3 and 13.1 s with 30 m, where 300× allows 12: the engine waits for the clock. With 10 m it took 23 and 27 s; whether the
  solver, the encoding or the page sets that pace was not separated.
- First screen after 6.8 and 15.2 s; each was the first start of a new file, and the page itself needed 1.1 and 1.7 s of it. A second start of the same file was not measured.

### The finer grids in the Windows program

Setup of the Windows program offers 20 m and 10 m cells and calculates them itself (`Fs.App/OwnDetail.cs`, `Screens/OwnDetailRow.razor`); the phone and the web have no such row.

The solver alone (`Fs.Desktop.Check speed`), the same computer, 4 threads, Katoomba on the hot day with the wind change, a fire line of 300 m, one run each. Seconds of
calculation for the first / the second hour of fire:

| Grid | Fast | Standard 3-D air | High 3-D air |
|---|---|---|---|
| 30 m, 6 km | 2.1 / 2.5 | 6.2 / 6.4 | not measured |
| 20 m, 6 km | 3.0 / 4.7 | 7.6 / 10.1 | 16.5 / 21.6 |
| 10 m, 3 km | 6.1 / 8.9 | 9.2 / 10.0 | 10.8 / 16.0 |
| 10 m, 6 km | 9.1 / 16.3 | 13.9 / 22.4 | 28.3 / 50.8 |
| 10 m, 9 km | 15.6 / 21.8 | 21.7 / 38.9 | not measured |

- Fast and standard are offered with every grid. High is kept with 10 m cells over 3 km and with 20 m cells up to 6 km; elsewhere the run gets the standard air and Setup says so:
  over 6 km with 10 m cells the second hour took 51 s, and an hour takes longer as the fire grows. The areas marked "not measured" follow this rule by reasoning only.
- The expected time on Setup is a formula fitted to this table (within 45 % of each figure), until this computer has its own run of the same kind: then that run's mean speed.

The program itself, two hours of fire shown at 300×, Normal detail, one run each, private memory in MiB:

| Grid, 6 km | Program | Web view | Both |
|---|---|---|---|
| 30 m (from the table above) | 324 | 701 | 1,025 |
| 20 m | 492 / 494 | 787 / 796 | 1,279 / 1,290 |
| 10 m | 1,317 | 1,121 | 2,438 |

On Setup before any run both hold 309. A start asks for the difference and 512 MiB more for the rest of the computer: 1.4 GB free for 20 m and 2.6 GB for 10 m over 6 km, 4.5 GB for 10 m
over 9 km (this last figure from the number of cells; no such run was made). With less, Build starts nothing, the sentence names both figures, and one button goes on with the finest grid that fits.
What the program still holds of the last run counts as free: the page gives it back within 15 s.
The final package (11db652e), with 1.9 GB free: 10 m refused over 6 km, the button went on with 20 m, peak 460 + 765 MiB, no refusal on Setup right after leaving.

### The first picture

The first picture stopped the page for 2.5 s (2.1 s in the earlier run). A profile of the page put 2.48 s of it into one call: three.js asks the graphics driver for a shader program at its first
use and waits until it is linked. In a second simulation the driver has the programs ready. Now `Fs.Map/bridge/firstPicture.ts` compiles all programs beside the page
(`KHR_parallel_shader_compile`), the drawing loop waits for them, and a sign says "Preparing the map…". Longest pause, first / second simulation after a start:

| | Before | After |
|---|---|---|
| 30 m, empty data folder and the profiler on both times | 2,533 / 466 ms | 417 / 317 ms |
| 10 m (Fast before, Normal after) | 852 / 734 ms | 434 ms / not measured |
| 20 m, Normal, the final package | not measured | 533 ms / not measured |

What is left is the making of the ground and the trees (`setScenario`, 380 to 550 ms in the profile, in the frozen `src/render`). The sign stood for 3.3 s in a first simulation with
10 m and 1.3 s in a second with 20 m; the page answers during that time.

### The looks in the Windows program

Katoomba, 6 km, Standard detail (30 m), Normal, preset weather, one hour of fire at 300x, then 12 s at 60x with the camera 450 m from the front. One run each, each with a new data folder
(no kept shaders), window 1280 x 800, a laptop with other work going on. "Everything" is the best picture of a computer: 20 looks, finest detail.

| Settings, Graphics | Plain | Balanced (14 looks) | Everything (20 looks) |
|---|---|---|---|
| First picture after Build | 2.7 s | 3.7 s | 3.2 s |
| All looks drawn after | none asked | 7.1 s | 6.3 s |
| Longest pause up to there | 383 ms | 417 ms | 400 ms |
| Pictures a second, wide / near the front | 32 / 33 | 37 / 38 | 38 / 38 |
| Longest pause while the fire plays, wide / near | 20 / 22 ms | 22 / 67 ms | 35 / 50 ms |
| Graphics card for one picture, wide / near | not measured | 22.5 / 20.2 ms | 17.9 / 21.8 ms |
| Peak, private MiB: program / web view / both at one time | 297 / 794 / 1,064 | 293 / 1,039 / 1,325 | 318 / 1,101 / 1,419 |

- The longest pause is `setScenario` in the frozen `src/render` in all three. The first drawing itself holds the page for 0.25 s with looks and 0.09 s without: each look prepares its programs beside the page, and today's picture stays
  until they are ready. One was prepared for the wrong place (the pictures of the plants) and would have been made again at its first drawing; that is corrected (`looks/prepare.ts`).
- The switches act on a running fire within 1.5 s: flames, trees, calm picture, lowering, Plain, Everything, My own. The clock went on. The choice was there again after a restart. No process stayed.
- 20 m cells with Everything (shaders kept from the run before): first picture 3.4 s, longest pause 500 ms, 30 pictures a second wide and near, peak 449 / 1,139 / 1,551 MiB. Near the front the map lowered its detail
  by one step by itself.
- The looks take 260 to 355 MiB more than the plain map. The memory look of Setup counts the largest, 355 MiB, as soon as the map will draw one look (`OwnDetail.LOOKS_BYTES`). Free memory asked for over 6 km, plain / with looks: 1.2 / 1.5 GB with 30 m cells, 1.4 / 1.8 GB with 20 m, 2.6 / 2.9 GB with 10 m.

A page that is too busy to answer kept the map: in the container, where the processor draws the 3-D map, the call that ends the map waited for more than the 60 s that a browser
connection allows, the two references were not given back, and the page held 40 MiB of ground, light and mesh. Now 3 (`Fs.Map/SceneView.cs`).
The Windows runs, made with this change, do not say whether the Windows program ever had the fault.

The solver itself, `Fs.Desktop.Check` built from one commit for both, 4 threads, three runs each in one process, milliseconds for one hour of fire (all pictures and arrival times
had the recorded bits on both):

| Recording | Windows | Container, same computer |
|---|---|---|
| Katoomba 6 km, fast, 4 h | 2,218 to 2,623 | 2,166 to 2,920 |
| Katoomba 3 km, standard, 16 min | 4,496 to 6,566 | 4,260 to 8,205 |

For Android (`Fs.Shell` runs on CoreCLR, so the same collector), **not tried on a phone**: Katoomba standard with the web view's message, 4 simulations each, peak:

| Settings | Peak |
|---|---|
| none | 289 to 319 MiB |
| not concurrent | 270 to 298 MiB |
| conserve memory 5 | 280 to 317 MiB |
| both | 258 to 288 MiB |

Keep the defaults first. If a phone closes the application, set `ConcurrentGarbageCollection` to false and `System.GC.ConserveMemory` to 5 (a `RuntimeHostConfigurationOption`)
together: about 30 MiB less, but each collection then stops the program, for longer on a phone than here. Do not set a hard limit of the heap: the
simulation would end with an error where the system might still have had room.

## Not tested

- Floods, many connections or messages, memory exhaustion: out of scope, no program was written for them.
- The released 0.9.0 phone app, or any real phone or browser.
- Windows: the run and the unit tests are on Linux. IPv6 binding, `--open` starting a browser, SIGTERM.
- The 32 MiB intake and the /64 grouping through the host (unit tests only); the cap of 32 refused names.

## A fault of the TypeScript, ported as it is

While the engine is behind, the client is not read, so it cannot be heard: after 60 s the heartbeat drops it as silent
(desktop/server.ts, the `busy` event and the heartbeat). Noted in `docs/plans/0.11.0/HOST-CLEANUP.md`.
