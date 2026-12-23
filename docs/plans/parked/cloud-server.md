# A public cloud server (parked)

**Parked on 2026-12-23 (decision D41)** until someone wants to run one. Written on 2026-11-08 as lane C of 0.10.0 and kept as it was. Ports: preview 4413, real hosts in tests 4517 to 4519.

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **C** cloud host | TLS, hardening for the open internet, a container recipe | new `desktop/tls.ts`, `desktop/cloud/*` (Dockerfile, compose file, reverse-proxy example), small hooks in `desktop/cli.ts` and `server.ts`, `desktop/README.md` section, tests | the session code H2 owns beyond a documented hook |

### 4.2 Lane C: a cloud server

The host on a machine on the open internet, behind TLS, for people who want a shared compute server. **It cannot be deployed or tested from this machine beyond a local self-signed certificate: say so.** Build: `--tls-cert FILE --tls-key FILE` (https and wss, Node's `https` and `ws`, tested with a throwaway self-signed certificate made by `openssl` in the test), `--allow-host NAME` (repeatable, for the public name in the `Host` allowlist), `--public` as the one switch that sets what an open-internet run needs and refuses to start without the rest (a code of at least 20 characters from `--code` or `--code-file`, TLS or an explicit `--behind-tls-proxy`, a stated `--max-sessions`, an idle limit `--idle-minutes` that ends sessions nobody has used), per-address connection limits, the existing wrong-code rate limit made global as well as per-address, a session CPU and wall-time cap option, a Dockerfile and a compose file (non-root user, a read-only root file system where Node allows, no new privileges, the build of `dist/` inside the image), a reverse-proxy example (Caddy or nginx with WebSocket upgrade), and a threat-model section in `desktop/README.md`: what an attacker can do with the endpoint (compute, memory, a scenario as hostile input to the solver), what the flags bound, what they do not. Also run the existing fuzzers against the scenario decoder on the host (random and truncated frames) and report. **The container recipe and the proxy examples are untested here: label them so in the README.**
