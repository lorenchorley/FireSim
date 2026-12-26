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
| `src/fire/spread/FireSpreadModel.ts`, about line 1450, `computeCell` | For a cell that cannot burn, it returns before it sets the wind of the cell, so `prepareCell` stores the wind of another cell in `pFws` | Same as the TypeScript | Find out whether anything shows or uses `pFws` for such a cell, then set it to 0 |
| `FireSpreadModel.ts:1048`, `stateRegistry.ts` `unpack` | A checkpoint keeps the distance to the front for touched cells only. After going back in time, a few untouched cells can hold another distance (12 cells in one test, for example 248 m becomes 270 m) | Same as the TypeScript | Find out whether a run after going back can differ from a run without it |
| Fire spread on slopes | The spread rates hold along the ground, but the model uses them as distances on the map. On a slope of 20 degrees the fire then goes 6 % too fast up and down the slope. Reported by lane R, not checked against the sources of the rates | Same as the TypeScript | Check in the sources whether each rate is measured along the ground, then decide with the other accuracy changes |
| `src/ui/screens/setup.ts`, click on an area card, and `setupModel.ts` `buildRequest` | With "Historic fire", the day stays the first of the list, which is a Katoomba day. The run is built where the day was, so every area opens Katoomba, and so do the person's own coordinates | **Not** the same: the day follows the area; a place with no historic day is refused, with the reason (`SetupModel.WithSite`, `WithWeather`, `WithReplay`) | Done: the web app got the same correction in 0.9.1 (D56) |
| `src/ui/mockScene.ts`, `fit`, 2-D map without WebGL | The first zoom is calculated before the map is in the page, so with a size of 400 x 800: on a desktop the map starts about 3 times too small | **Not** the same: the real size is used | None |
| `src/ui/screens/desktopBar.ts:113` | If the link has closed before the bar listens, "Continue on this device" may not show. Found by reading, never seen | Same as the TypeScript | With the first change of the link, after the owner's phone check |
| `src/ui/session.ts:719`, `onSnapshot` | A card that comes back more severe is dropped when both arrive in one picture, which happens when the engine runs fast: the test for a milder card looks only at the cards already kept. A warning is lost, and with it the vibration and the pause for danger | **Not** the same: the milder card of the same picture counts too, so both are kept (`Session.cs`, tests in `SessionTimelineTests`) | None. The TypeScript is frozen and keeps the fault |

