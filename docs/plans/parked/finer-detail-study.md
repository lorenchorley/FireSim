# Finer detail only where needed (closed)

**Closed on 2026-12-23 (decision D41) as a provisional "no"**: do not build it. The study was not finished; its work is `../wip-lanes/lane-X.mbox`. Written on 2026-11-08 as lane X of 0.10.0 and kept as it was.

| Lane | Works on | Owns | Does not touch |
|---|---|---|---|
| **X** adaptive quality analysis (15c) | does the complexity score predict where 30 m and finer results differ | `studies/adaptive-simulation-quality/*` and `studies/desktop-simulation/*` (new files), scripts | the app and the solver |

### 4.4 Lane X: does the complexity score predict where 30 m and finer results differ? (15c, next step)

Using `studies/adaptive-simulation-quality/` (the quality map) and `studies/desktop-simulation/01-cost-vs-detail/` (the convergence runs and scripts), run (Node, under the lock, seeded) the Katoomba 6 km standard scenario at 30 m and at 10 m (and 20 m) with the per-cell arrival time saved, on at least three bundled sites, and measure whether the complexity score of the quality map (and each of its five parts separately) predicts where the arrival time differs between the grids: rank correlation, the share of the difference that the top-20 % complex cells carry, and against random sets of equal size. **The score was a first definition, not tuned**: do not tune it on the same runs you score it on (hold one site out). Result: a study note with the figures, what it shows and does not (one realisation, NSW hill country, 10 m model derived from stereo imagery), and **a recommendation: build adaptive refinement, or not, and why**. If positive, add a design sketch (where the refined state lives so rewind and determinism hold: the checkpoints; where fine meets coarse); **do not change the solver**. The orchestrator tells the owner and decides what follows.
