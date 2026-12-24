# Faults of the TypeScript found during the port

The port keeps the behaviour of the TypeScript, faults included, so that the comparison stays exact. Each fault is listed here and corrected afterwards, one by one.

| Where | Fault | In C# now | To do after the port |
|---|---|---|---|
| `desktop/server.ts`, `busy` event and heartbeat | While the engine is behind, the client is not read. After 60 s it is dropped as silent | Same as the TypeScript | Count a client as silent only when it was being read. Changes the desktop link, so not before the owner's phone check 12 (D42) |
| `desktop/security.ts:78`, `originAllowed` | Accepts an Origin with user information or a path. No browser sends one | Refused (stricter) | Nothing |
| `src/ui`, *Head fire* figure | Stays after the fire has stopped | Same as the TypeScript | Contract, section 8 |
| `src/ui/legends.ts:303`, `src/render/legends.ts:599` | Say that cliffs slow a fire down. In the model a cliff stops it | Same as the TypeScript | Contract, section 8 |
| `src/ui/screens/sim/sheet.ts:459` | Says that fire may be faster on steeper cliffs. In the model a steeper cliff is a wall | Same as the TypeScript | Contract, section 8 |
| `src/fuel/history.ts`, `parseFireHistoryWithMeta` | Said never to fail on a malformed fire history, but it does when the coordinates of a multiple polygon are not a list | Treated as empty, no failure | Nothing |
