# 0.11.0: reconnect, then shared runs (draft)

**A draft, not ready to build from.** It was written on 2026-11-08 as part of 0.10.0 and moved here on 2026-12-23 (decision D41). **Two holes must be closed first:** commands made while the link is down are lost, and a viewer has no way to say hello. Section 4.1 keeps its old number because other pages cite it.

**Order for 0.11.0.** The phone check of the desktop link (check 12 of `../PHONE-CHECKLIST.md`; why: section 4.6 d of `../0.10.0/CONTRACT-0.10.0.md`) comes back before any work that changes behaviour; writing the contract, the memory attacks and the clean-up can start without it. The connection contract; the host clean-up (sessions in a file of their own, no change in behaviour); the page's retry and reconnect screen; the host keeping a run alive; reconnect on a real host; then shared viewing. Before the clean-up starts, repeat the 0.9.0 memory attacks on the host (heavy: ask the owner first), so that a hole is not carried into the new code. Work that changes behaviour is collected on `feature/0.11.0-desktop-link`, see "Held branches" in `docs/GITFLOW.md`.

The rules for every lane are section 2 of `../0.10.0/CONTRACT-0.10.0.md`.

## 3. Lanes, owners of files

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **H2** sessions, host side | reconnect and shared sessions in the host and the controller | `desktop/*` (sessions registry, replay, viewers, limits), `src/sim/remote/*`, protocol 3 | `src/ui/*` |
| **Q** sessions, page side | the page's reconnect state, the Share control, the viewer mode | `src/ui/desktop*.ts`, `runController.ts`, `session.ts` (read-only mode and reconnect hooks), `screens/desktopBar.ts`, `engineRow.ts`, new `src/ui/screens/shareSheet.ts` and a viewer model, e2e | `desktop/*`, `src/sim/remote/*` |

## 4. The work

### 4.1 Lanes H2 and Q: reconnect and shared sessions

**Today (0.8.0 and 0.9.0):** a session is one worker per socket; closing the socket ends it; the page's only recovery is *Continue on this device*, which restarts from time 0.

**Reconnect.** The host keeps a session alive for `--keep-minutes` (default 10, 0 = never keep) after its owner's socket drops without a goodbye, **paused** (a detached session computes nothing: ground rule 2, and it bounds memory and CPU). `welcome` carries `session: { id, resumeToken }` (128-bit random, never logged). A `hello` with `resume: { id, token }` and the pairing code reattaches the owner: the host replays what the page needs (the last snapshot and the last status and engine info, kept per session, small) and the session continues **paused** until the owner says play. The controller (`RemoteSimController`) retries by itself on an unexpected close (a short, bounded backoff, for a stated total window, never forever) and reports `reconnecting` and `restored` as link events the chip words ("Reconnecting to the desktop…", "Reconnected. The run is paused."); when the window passes, today's closed path (the chip with *Continue on this device*) applies unchanged. While reconnecting, commands are not queued silently: the controls say the link is down (Q decides the exact behaviour, bounded, and says it). A page that reloaded can resume too (the token is kept for the page load only in memory and in `sessionStorage`, never in `localStorage`) and gets the latest state with **"earlier history is not kept"** said. A gap in a page's history while the link was down is said, not hidden.

**Shared sessions.** The owner can share the run read-only: a *Share* control on the desktop chip's sheet creates a share code (8 characters, same alphabet, valid for that session only, revocable); the host lists shared sessions to a paired page (`list` after `welcome`, only label, age, viewers and whether it is running: no scenario data); a viewer joins one with the share code. Viewers get every engine message the owner gets, replayed for a late joiner (the session's init: scenario, options and the ordered command log kept in memory for that purpose, bounded and said, then the last snapshot), then live; **a viewer cannot command the engine** (the host refuses and closes, not just the page); a viewer page shows the run read-only (controls for the run, edits and tools are disabled or hidden, a plain "Watching a run on the desktop (read-only)" line says so), builds its own history from what it receives and may scrub that. Limits: `--max-viewers` per session (default 8), per-viewer flow control that **never blocks the owner or the engine** (a slow viewer skips to the latest snapshot and the page says it skipped), the owner ending the session closes viewers with a sentence, the share code is never in a URL path or log. Q may deliver a reduced viewer (fewer disabled controls) only if it says exactly what a viewer can still do wrongly and why.

Protocol: `protocol: 3` (the page and host refuse a mismatch with 0.9.0's `RemoteVersionError`). Tests: pure codec/registry tests, an in-process host with a fake socket for reconnect (the link cut at every step of the handshake and mid-snapshot), a real-host e2e for reconnect after a killed socket and for a viewer. The security review is part of the lane: a resume token, a share code and a viewer's refusal each get a test that shows what they refuse.

Ports: previews H2 4411, Q 4412; real hosts in tests H2 4511 to 4513, Q 4514 to 4516.
