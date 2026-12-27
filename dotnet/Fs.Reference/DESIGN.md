# The reference simulation: design

Lane R, contract section 5. **Purpose:** a slow, very accurate calculation of the same fire, to measure how much of the application's answer comes from its shortcuts (big cells, big steps, simple air). It does not say whether the fire formulas are true.

State: the air core, the fire front, and the coupled run with its inner box, three levels, restart and result file ([RESULT.md](RESULT.md)) are built. Section 9 gives what the checks measured, the failures too. Not built: embers (section 5), reading a real scenario of the application, and the bridge to its comparison view.

## 1. What is shared, what is not

| Shared with the application | Own code here |
|---|---|
| Published spread formulas (Vesta Mk 2, grass, heath, pine), the combination of wind and slope, length to breadth | Front tracking, its time steps |
| Fuel tables, dead fuel moisture, terrain, weather input | Air: equations, grid, schemes, time steps, turbulence, boundary treatment |
| The meaning of "wind for the fire" (10 m wind in the open) | How that wind is taken from the air, heat into the air, ember flight |

Reason: shared code cannot check itself. The shared part is the part whose truth is **not** the question. Until lanes P1 and P3 are merged, the formulas and the terrain come through an interface with simple analytic inputs.

| | Application | Reference |
|---|---|---|
| Air equations | incompressible (projection), Boussinesq buoyancy | fully compressible, dry |
| Advection | semi-Lagrangian, linear interpolation | finite volume, 5th order horizontal, 3rd order vertical |
| Pressure | multigrid, once each 3 to 12 s | sound waves followed with small steps |
| Numbers | mostly 32 bit | 64 bit |
| Air cells | 100 to 270 m | 100 to 12.5 m, three levels |
| Front | 1st order upwind plus a viscosity, 10 to 30 m | WENO 5th order, 10 to 2.5 m |
| Steps | fixed limits | measured error |

## 2. Air

### 2.1 Equations
Dry compressible flow in flux form (Ooyama 1990; Klemp, Skamarock and Dudhia 2007, "KSD07"), on a height-based terrain-following grid `z = ζ + h(x,y)·B(ζ)`, `J = ∂z/∂ζ`, `B(0) = 1`, `B(top) = 0`:

```
∂(Jρ)/∂t  = -∇·(Jρ v)                               mass
∂(Jρu)/∂t = -∇·(Jρ v u) - J ∂p'/∂x|z + turbulence + f        (v alike)
∂(Jρw)/∂t = -∇·(Jρ v w) - ∂p'/∂ζ - J g ρ' + turbulence
∂(Jρθ)/∂t = -∇·(Jρ v θ) + turbulence + J q / (cp π)          q = fire and ground heat (W/m³)
p = p0 (R ρθ / p0)^(cp/cv),   p' = p - p̄(z),  ρ' = ρ - ρ̄(z)
```
`Jρ, Jρu, Jρv, Jρw, Jρθ` are stored, so mass and heat are conserved to rounding. No Boussinesq or anelastic approximation: air over a fire is several hundred kelvin warmer, where those are poor.

### 2.2 Grid
Arakawa C, Lorenz levels. Horizontal cells are square. Levels are stretched smoothly from the ground. `B` is linear (Gal-Chen and Somerville 1975) for the published tests, or a cubic that reaches 0 with zero slope at a chosen height for real sites, so that the grid is flat above the ridges (the idea of Schär et al. 2002 and Klemp 2011).

### 2.3 Schemes

| Term | Scheme | Order | Source |
|---|---|---|---|
| Time, slow terms | three-stage Runge-Kutta | 3 linear, 2 otherwise | Wicker and Skamarock 2002 |
| Time, sound and gravity waves | small steps: horizontal forward-backward, vertical implicit (tridiagonal), all stages use the same small step | 2 (filters: 2.4) | KSD07 |
| Advection horizontal, vertical | upwind-biased fluxes | 5, 3 in smooth flow; 2 for the finite volume means | Wicker and Skamarock 2002 |
| Pressure force, metric terms, turbulence | centred | 2 | |

So the core is second order. It is **measured**, not assumed (section 7).

### 2.4 Filters
Two filters act on sound, as in KSD07 and in WRF (Skamarock et al. 2008), but not with their constant strength of 0.1: that is first order in time and removed the sound waves of check A5 (error of `w` 29 % at 1000 m, order 0.8).

- Off-centring of the implicit solve: `0.01 s⁻¹ · small step`, at most 0.1. It vanishes with the step.
- Forward weighting of the pressure (divergence damping), 0.1, on the change of pressure less its mean over the neighbours. Waves of two cells are damped fully, long waves almost not (the idea of the fourth order divergence damping of Zängl et al. 2015). Without it the hill of check A8 blew up at a step of 4 s.

The command `filters` measures both choices. A layer below the top damps `w` (Klemp, Dudhia and Hassiotis 2008). There is no other smoothing.

### 2.5 Steep ground
- The state that is subtracted (`p̄, ρ̄, θ̄`) is the day's own sounding, evaluated at each cell's **true height**. When the air is that sounding, `p'` and `ρ'` are exactly 0 and nothing moves, on any slope. What is left is the error of the *departure* from the sounding; check A2 measures it.
- **Pressure force across, over a slope.** Two neighbours of one level lie at different heights. The force has two parts. (1) The pressure difference of the two cells less the weight of the air between their heights, `δp' + g·δz·(mean of ρ' - δz·δ(∂ρ'/∂z)/12)`. This is the integral of the cubic through both ends, the idea of Shchepetkin and McWilliams 2003 (formula derived here; the paper was found but could not be opened). (2) The slope times the part that accelerates the air up, `∂p'/∂ζ + g·J·ρ'`, averaged with the mirror image of the weights of the slope flux. So the energy that one takes the other gives, and air in hydrostatic balance has no second part. The weight between two levels is the integral of the cubic through four levels.
- **Why the pairing matters.** The first version took `∂p'/∂z` from the columns. Its flux of heat along a tilted level and its force were not mirror images, and a disturbance of 0.01 K in resting air of 18 K/km over the hill of A2 grew by a factor of e in about 7 minutes, whatever the step, the damping or the closure. With the pairing it does not grow (check A12).
- The explicit part of the slope terms limits the slope to about 45° for equal cells. The ground used by the **air** is therefore smoothed until no slope is above 40°; the ground used by the **fire** is not smoothed. The report says how much the ground was changed. Cliffs steeper than that are not resolved by the air at any level, and the run says so.

### 2.6 Turbulence and the ground
- Smagorinsky-Lilly with the stability factor `(1 - Ri/Pr)^½` (Smagorinsky 1963; Lilly 1962), `Cs = 0.18`, `Pr = 1/3`, and the wall length `1/ℓ² = 1/(Cs Δ)² + 1/(κ (z + z0))²` (Mason and Thomson 1992).
- **The filter length Δ belongs to the case, not to the grid.** If it shrank with the cells, each level would solve other equations and the change between levels would not be a numerical error (Mason and Callen 1986). The three levels use the Δ of the coarsest. A second series with a smaller Δ shows the effect of the closure, and is reported apart.
- Ground: neutral logarithmic drag with the roughness of the vegetation; ground heat flux from the application's input.

### 2.7 Edges
Sides: relaxation to the sounding or the coarser box over a strip (Davies 1976). Tests use periodic sides. Ground and top: no flow through.

### 2.8 Steps from measured error
Every few steps the last step is done again as two half steps. The difference divided by 3 (order 2) is the measured error of the step; the next step is `dt · 0.9 · (tolerance/error)^(1/3)`, bounded to a factor 0.5 to 1.5 (Hairer, Nørsett and Wanner 1993, II.4). It may not pass the stability limits: advective Courant number 1.0 in 3-D for these schemes (Wicker and Skamarock 2002), diffusion number, and small step `c·δt·√2/Δx ≤ 0.7`. A step above the tolerance is thrown away and done again.

### 2.9 Boxes around the fire
One inner box with cells half as big and the same levels, around the whole site. It does not move. For each step of the outer box the inner one makes at least two, with its strip going from the outer state before to the outer state after, and then gives its cell means back. The means are taken for each true volume because the ground of the two boxes differs, so mass is conserved in each box alone, not across their border.

## 3. Fire front

- Level set `φ_t + S(x, t, ∇φ) = 0`, front at `φ = 0` (Osher and Sethian 1988). For the fire ellipse `S(p) = c·p + √(pᵀ M p)`: three numbers of `M` and two of `c` for each cell. This form is exact for an ellipse on a slope too: the ellipse lies on the ground surface and is projected on the map, `c → Pc`, `M → PMPᵀ`.
- Space: 5th order WENO for Hamilton-Jacobi equations (Jiang and Peng 2000) with a local Lax-Friedrichs flux (Osher and Shu 1991). Time: SSPRK(4,3) with the embedded 2nd order result `b̂ = (¼, ¼, ¼, ¼)` (Conde, Fekete and Shadid 2018) as the measured error of each step.
- **One lattice, only a narrow band is calculated.** Cells of 2.5 m are used within 12 cells of the front (8 left an error from the edge of the band) (Peng et al. 1999); elsewhere only the arrival time is stored. This gives small cells at the front with no change of cell size next to it. A 6 km site at 2.5 m is 5.8 million cells, 46 MB for each stored field.
- When the front has moved 2 cells, `φ` is made a true distance again by finding the closest point of the front on a bicubic surface with Newton's method (Chopp 2001; Saye 2014).
- Arrival time in a cell: root of the cubic Hermite polynomial in time through `φ` and `φ_t`.
- From level 2 on, arrival is also recorded at the corners between cells, so that all levels are compared at the same places. Making the distance again keeps the side of every cell but can move a corner through 0; such a corner gets the time of that moment.
- Where the speed jumps (fuel edges) or two fronts meet, every such method falls to about first order. Checks F5 and F6 measure it.
- An ignition is at least 3 cells in radius. On a coarser lattice the same radius is used, set by the coarsest level.

## 4. Coupling (step 4)

The front stands half a step ahead of the air. It crosses each step with the wind of the middle of that step, and the air crosses each step with the heat of its middle. This is second order in time and nothing is done twice. (The first design moved the front twice in each step for the same order.)

- **Heat into the air:** the application's heat release with time since arrival, summed over the fire cells of each air column. Each fire cell gives in each step exactly what it releases until the end of the step, less what it gave before, so no heat is lost to the step. The heat is spread upward with an e-folding depth of 50 m (the application's value, from WRF-Fire; Mandel, Beezley and Kochanski 2011). This depth is a model constant, so it does not shrink with the cells.
- **Wind for the fire:** air speed at a fixed height above the canopy (the same at all levels of detail), read between two levels along the logarithm of the height (a straight line gave an error that depended on where the levels lie: 2.4 %, 0.3 % and 0.2 % at 50 m on the three grids of the made-up cases), brought to 10 m in the open with the logarithmic law, as the application does.
- **The formulas already contain the fire's own draught**, because they were fitted to real fires. The application therefore removes the fire-made wind along the front's normal at the head. The reference runs the air twice, with and without fire, so the fire-made wind is known exactly, and offers three rules: `none`, `as the application` (default), `all`. The spread between them is a doubt about the model, reported apart from the numerical error.

## 5. Embers (step 4)
Same source strengths and fuel data as the application, own flight code (drag, terminal speed, turbulent velocity from the closure, step from an embedded error). N repeats, each with a seed derived from the run seed and the repeat number. Result: chance of arrival per cell, and percentiles of area and arrival. The front and air without spot fires is always reported too.

## 6. Error, levels, cost

Three levels, everything halved each time: air (outer, inner), first level height, fire cell.

| Level | Outer air | Inner air | Levels, lowest | Fire | Step |
|---|---|---|---|---|---|
| 1 | 200 m | 100 m | 16, 60 m | 5 m | 2 s |
| 2 | 100 m | 50 m | 32, 30 m | 2.5 m | 1 s |
| 3 | 50 m | 25 m | 64, 15 m | 1.25 m | 0.5 s |

These are the levels of the made-up cases, small enough for a shared machine. A real site can start at any level. Fire cells cost little and are small from the first level, because with 20 m they set the error of the arrival times (section 9). A step is cut into parts when advection or turbulence needs it.

For each output: observed order `p = log2((f1-f2)/(f2-f3))` and error `1.25·|f3-f2|/(2^p-1)` (Roache 1994). If the three values do not converge evenly, the run says so and gives the spread of the three as the error instead. A turbulent plume does not converge point by point, so the outputs are burnt area, arrival times, and winds averaged over minutes.

**Cost, estimated before the code exists** (assumptions: 360 bytes a cell, 1.2 µs for one cell and one step on one core, 70 % efficiency on 8 cores and 50 % on 16, air box 3 km wider than the site, inner box 2 km (3 km site) or 3 km (6 km site), steps of 2, 1 and 0.5 s outside and half of that inside; the twin run without fire doubles the memory and time of the outer box only).

**These estimates are too low.** As built, the twin has both boxes. Measured on 64³ cells in a shared, busy container (an indication only): 2.7 to 3.5 µs for one cell and step on 1 thread and 1.2 to 2.0 µs on 4 threads, 320 bytes a cell.

| Site | Level | Air cells | Memory | One hour of fire, 8 cores | 16 cores |
|---|---|---|---|---|---|
| 3 km | 1 | 0.17 M | 0.1 GB | 2 min | 1.5 min |
| 3 km | 2 | 1.3 M | 0.8 GB | 34 min | 24 min |
| 3 km | 3 | 11 M | 6.5 GB | 9 h | 6.4 h |
| 6 km | 1 | 0.37 M | 0.2 GB | 5 min | 3.4 min |
| 6 km | 2 | 3.0 M | 1.8 GB | 77 min | 54 min |
| 6 km | 3 | 24 M | 15 GB | 21 h | 14 h |

**Threads:** work is split by rows; each cell is written by one thread from values nobody changes; sums are made row by row and then in order. The result has the same bits on any number of threads.

**Restart files (step 4):** a header (format version, case hash, level, time), then every stored field in 64-bit binary, written to a temporary name and renamed. A run continued from a file gives the same bits as one that was not stopped.

## 7. Checks and pass marks

Written before the first run. A mark is not changed to make a run pass; a miss is reported.

| # | Check | Compared with | Pass mark |
|---|---|---|---|
| A1 | Rest, 45° hill, air equal to the sounding, 1 h | exactly 0 | `max abs(w)` < 1e-8 m/s |
| A2 | Rest, 300 m hill (21°), with a 3 K inversion the subtracted state does not contain, 1 h | exactly 0 | `max abs(w)` < 0.05 m/s at 50 m cells; at least 3 times smaller at 25 m |
| A2b | The same with a smooth inversion (hyperbolic tangent, scale 100 m). Added after A2 missed, before its own run | exactly 0 | the marks of A2 |
| A3 | Mass, warm bubble over a hill, 1000 steps | exactly constant | relative change < 1e-12 |
| A4 | Uniform wind through a bent grid over flat ground | exactly uniform | error < 1 % of the wind; order ≥ 1.8 |
| A5 | Sound and gravity waves in a channel (setting of Baldauf and Brdar 2013: 300 km by 10 km, 250 K, 0.01 K, 20 m/s, 30 min) | exact linear solution, computed here by Fourier series | order ≥ 1.8 for `w` and `θ'` |
| A6 | Warm bubble 0.5 K, 5 m cells, 600 s | Restelli and Giraldo 2009: `u` ±2.161, `w` -1.967 to 2.758 m/s, `θ'` max 0.526 K | each within 5 % |
| A7 | Cold bubble with 75 m²/s (Straka et al. 1993), 50 m cells, 900 s | front at 14 409 to 15 027 m in seven published models at 50 m (table in Reddy et al. 2021) | inside that range |
| A7b | The same with the 15 K in potential temperature. Added after A7 missed its mark and before its own run: A7 starts with 15 K of temperature, about 16.5 K of potential temperature, and later papers use 15 K of potential temperature | front at 14 629 to 14 885 m at 50 m with 75 m²/s: the lowest is Giraldo and Restelli in the table of Reddy et al. 2021, the others Clinco et al. 2024, table 2 | inside that range |
| A8 | Wind 20 m/s over a 1 m hill, half width 1 km, 250 K | exact linear steady solution of the compressible equations | relative error of `w` ≤ 10 % with 4 cells in the half width, ≤ 5 % with 8 |
| A9 | Same case along x and along y | the same | relative difference < 1e-9 |
| A10 | 1 and 6 threads | the same | same bits |
| A11 | Steps only: dt, dt/2, dt/4 on the same grid | itself | order ≥ 1.8 |
| A12 | A disturbance of 0.01 K in exact rest over the hill of A2, 50 m cells. Added after its cause was found and **after** the runs that showed it, so it guards the correction and proves nothing more | must not grow | size of the winds after 1 h < 2 times that after 5 min, with 18 K/km and with the sharp inversion of A2 |
| F1 | Circle, constant speed, 10, 5, 2.5 m | exact | area error < 0.1 % at 10 m; order of the arrival time ≥ 2.5 |
| F2 | Ellipse (length to breadth 3) on a 20° slope, head 30° off the slope | exact | area error < 0.5 % at 5 m; order ≥ 2 |
| F3 | Wind turns by 90° half way | exact (sum of the two ellipses) | area error < 0.5 % at 5 m |
| F4 | Speed grows evenly with x | exact (circles with a moving centre) | order ≥ 2 |
| F5 | Two circles merge | exact | area error < 0.5 % at 5 m; order ≥ 0.9 |
| F6 | Fast fuel beside slow fuel | exact (refraction) | arrival error, mean, < 1 % at 5 m; order ≥ 0.8 |
| F7 | 1 and 6 threads | the same | same bits |
| C1 | Rest with open sides, a hill and the inner box, 10 min | exactly 0 | `max abs(w)` < 1e-8 m/s in both boxes |
| C2 | Even wind on flat ground with open sides and the inner box, no drag, 10 min | exactly even | error < 1e-8 of the wind |
| C3 | Warm bubble in the middle of the inner box, 2-D | the same bubble with small cells everywhere | difference of `w` in the inner box at most half of that of a run with big cells everywhere |
| C4 | Heat of a burning circle | power that the formulas give; load times area over the whole burn | what enters each box: relative difference < 1e-12; over time < 1 % |
| C5 | Run stopped, saved, loaded and continued | the run that was not stopped | same bits |
| C6 | Steps of the coupling only: 4, 2, 1 s on the grid of level 1 | itself | order of the arrival time ≥ 1.5 |
| C6b | The same with 2, 1, 0.5 s, the first step of the runs since the command `arrival` showed what matters. Added after C6 failed, before its own run on the present fire cells | itself | the mark of C6 |

## 8. Sources
Baldauf and Brdar 2013, QJRMS 139, 1977. Chopp 2001, SIAM J. Sci. Comput. 23, 230. Clinco et al. 2024, arXiv 2404.19559. Conde, Fekete and Shadid 2018, arXiv 1806.08693. Davies 1976, QJRMS 102, 405. Gal-Chen and Somerville 1975, J. Comput. Phys. 17, 209. Hairer, Nørsett and Wanner 1993, Solving ODEs I. Jiang and Peng 2000, SIAM J. Sci. Comput. 21, 2126. Klemp 2011, MWR 139, 2163. Klemp, Dudhia and Hassiotis 2008, MWR 136, 3987. Klemp, Skamarock and Dudhia 2007, MWR 135, 2897. Lilly 1962, Tellus 14, 148. Mandel, Beezley and Kochanski 2011, GMD 4, 591. Mason and Callen 1986, JFM 162, 439. Mason and Thomson 1992, JFM 242, 51. Ooyama 1990, JAS 47, 2580. Osher and Sethian 1988, J. Comput. Phys. 79, 12. Osher and Shu 1991, SIAM J. Numer. Anal. 28, 907. Peng et al. 1999, J. Comput. Phys. 155, 410. Reddy et al. 2021, arXiv 2204.03160 (table of fronts). Restelli and Giraldo 2009, SIAM J. Sci. Comput. 31, 2231. Roache 1994, J. Fluids Eng. 116, 405. Saye 2014, Commun. Appl. Math. Comput. Sci. 9, 107. Schär et al. 2002, MWR 130, 2459. Shchepetkin and McWilliams 2003, J. Geophys. Res. 108(C3), 3090. Skamarock et al. 2008, NCAR/TN-475+STR. Smagorinsky 1963, MWR 91, 99. Straka et al. 1993, Int. J. Numer. Meth. Fluids 17, 1. Wicker and Skamarock 2002, MWR 130, 2088. Zängl et al. 2015, QJRMS 141, 563.

Read for this design: Restelli and Giraldo 2009, Reddy et al., Clinco et al., Conde et al. (the numbers quoted above). The others are cited from knowledge of the method, not re-read.

## 9. What the checks measured

Marks are in section 7. No mark was changed after a run. A2b, A7b and C6b were added after A2, A7 and C6 missed, each before its own first run. A12 was added after the runs that showed what it guards.

All A checks in one run on commit 2cc3c74 (open sides, ground drag, the paired slope force of 2.5 and the limit of the turbulence on the step). The same values were measured on 65ad804. "Before" is the pressure force of the first version.

| # | Result | Measured | Before |
|---|---|---|---|
| A1 | pass | 0 | 0 |
| **A2** | **fail** | 0.134 m/s at 50 m (mark 0.05), ratio 2.00 (mark 3) | 1.28, 2.17 |
| A2b | pass | 0.0052 m/s at 50 m, ratio 9.3 | 0.76, 2.14: fail |
| A3 | pass | 2.2e-20 | 1.1e-21 |
| A4 | pass | 0.44 %, order 1.98 | 0.43 % |
| A5 | pass | order 2.00 (`w`), 2.02 (`θ'`) | the same |
| **A6** | **fail, one of four** | at 5 m: `u` -4.4 %, lowest `w` -6.5 % (mark 5 %), highest `w` -0.8 %, `θ'` -3.0 % | -4.5, -6.6, -0.8, -3.1 % |
| **A7** | **fail** | front at 15 462 m (mark 14 409 to 15 027) | 15 461 m |
| A7b | pass | 14 771 m (mark 14 629 to 14 885) | 14 770 m |
| A8 | pass | 5.1 % and 3.9 % | 5.5 and 4.0 % |
| A9 | pass | 2.1e-13, 1.1e-13 | the same |
| A10 | pass | 0 values differ | 0 |
| **A11** | **fail** | order 1.77 for `w` (mark 1.8), 2.14 for `θ`; from half the step 1.86 and 2.01 | 1.77 |
| A12 | pass | 1.17 (18 K/km), 1.71 (sharp inversion); the first version: 132 and 85 | |

**What the four misses mean for use**
- **A2.** The profile has two corners. A cell cannot know where in it a corner lies, so the error falls only with the first power of the cell. The day's own sounding may have corners without harm, because it is the subtracted state (A1). An inversion that the sounding does not know, for example one that the run itself makes, gives false winds of up to about 0.13 m/s at 50 m cells and 0.07 m/s at 25 m when it is sharp, and 0.005 m/s when it is smooth.
- **A6.** All four values come closer to the published ones when the cells are halved (lowest `w` -9.4 % at 10 m, -6.5 % at 5 m). So this looks like too few cells for the thin rolls, not like a fault, but a run with smaller cells was not finished. Meaning: with 50 cells in the radius of a bubble the strongest winds are up to 7 % too weak.
- **A7.** The published range mixes two starting states (15 K of temperature, 15 K of potential temperature). With the second one the front is inside its range (A7b).
- **A11.** The cause was not found. From half the step the order is above the mark, so the longest step of the check is just outside the range where the order shows. The turbulence, which A11 leaves out, is applied once a step and is first order in time.

| # | Result | Measured |
|---|---|---|
| F1 to F7 | pass | F1 area 1.8e-4 at 10 m; F2 3.0e-4, F3 6.1e-4, F5 2.2e-5 at 5 m; F4 order 2.9; F6 0.19 %, order 1.06; F7 0 differ |
| C1 | pass | 0 in both boxes |
| C2 | pass | 5e-14, 1.2e-13 |
| C3 | pass | 0.007 (mark 0.5) |
| C4 | pass | 1.3e-15 and 4.0e-14; over the whole burn -0.11 %, which is the heat still to come. The first run had 360 s and failed by 2.1 % |
| C5 | pass | 0 values differ |
| **C6** | **fail** | from 4 s: no order, mean changes 0.013 and 0.016 s |
| **C6b** | **fail** | from 2 s: no order, mean changes 0.016 and 0.018 s |

**C6 and C6b, the step of the coupling.** The wind rule of the application jumps: where the front runs at 0.8 of the head speed or more, the wind that the fire makes along the front's normal is left out. With this rule no order appears. With the two rules that do not jump it does (command `coupling`, arrival times of about 1,000 cells after 4 minutes, mean change; measured on commit a118e9e, before the wind was read along the logarithm):

| Rule | 4 to 2 s | 2 to 1 s | 1 to 0.5 s | Order from 2 s |
|---|---|---|---|---|
| without the fire's wind | 0.0023 s | 0.0029 s | 0.0006 s | 2.2 |
| all of the wind | 0.020 s | 0.025 s | 0.005 s | 2.2 |
| as the application (C6, C6b, on 2cc3c74) | 0.013 s | 0.016 s | 0.018 s | none |

So order appears from a step of **2 s**, and the runs start there. With the application's rule the coupling step still moves the arrival by about 0.02 s in the mean, a small part of what the air cells do (next table).

**What sets the error of the arrival times, one thing at a time** (command `arrival`: flat grass, 2 minutes of fire, refined from the first level, 490 places 5 m apart, mean change and largest):

| Refined | First halving | Second halving | Order |
|---|---|---|---|
| levels of the air, 16, 32, 64 | 0.76 s (6.5) | 0.38 s (1.5) | 1.0 |
| cells of the air, 200, 100, 50 m | 0.52 s (2.7) | 0.20 s (1.0) | 1.4 |
| fire cells, 5, 2.5, 1.25 m | 0.044 s (0.4) | 0.019 s (0.3) | 1.2 |
| step, 2, 1, 0.5 s | 0.011 s (0.1) | 0.017 s (0.1) | none |

The first small run did not converge. Four causes were found and corrected:
1. Fire cells of 20 m were too big for a first burning area of 60 m radius (changes of 1.1 and 0.9 s from this alone, also with a steady wind). The first level now has 5 m.
2. Only 16 places were compared.
3. The arrival between cells was the mean of four, which is wrong beside the first burning area. The front now records the arrival at the compared places itself.
4. The wind at 50 m was read along a straight line between two levels (section 4). This alone made most of the change at the head from level 1 to 2.

**All levels together do not converge yet** (1 minute of fire after 20 s of spin-up, flat grass, commands `run` and `explain`):

| Case | Area at 60 s (ha) | Mean change of the arrival, level 1 to 2, 2 to 3 |
|---|---|---|
| circle of 60 m radius, before point 4 | 1.692, 1.705, 1.715 | 0.89 s, 0.88 s |
| circle of 60 m radius | 1.705, 1.708, 1.716 | 0.37 s, 0.91 s |
| circle of 240 m radius | 19.336, 19.283, 19.304 | 1.51 s, 1.67 s |

- The area is steady to 0.6 % and 0.3 % (spread of the three levels). The arrival times are not: the estimate of their error is the full change, 0.9 s and 1.7 s, after one minute of fire. No order may be claimed for them.
- In both cases level 3 reaches the flanks about 1.6 s earlier than level 2. The wind without the fire explains 0.1 to 0.2 s, with the other sign.
- Command `split` (level 2 with one thing of level 3, small circle), change at the flank: horizontal air cells -0.95 s, lowest layer of 15 m instead of 30 m -0.35 s, step 0.02 s, fire cells 0.01 s. With the rule `all` the lowest layer gives the same -0.35 s, so the jump in the application's rule is not its cause.
- A fire four times as wide does not converge better, so the size of the fire against the air cells is not the cause.
- What is left is the wind that the fire makes at the front itself. The front runs along the edge of the heated strip, which is narrower than an inner air cell on every level (100, 50, 25 m). This is the likely cause, not a proven one. A proof needs inner cells of 12.5 m.

**The last test of that cause, written before its run.** Command `narrow`, small site, 1 minute of fire. `cells`: only the horizontal air cells change (inner 50, 25, 12.5 m, 32 levels). `levels`: level 3 against a level 4 with everything halved. If the cells beside the heated strip are the cause, the change from 25 to 12.5 m must be smaller than from 50 to 25 m. No more causes are looked for after this, whatever it gives.

**Its result** (`cells`; `levels` was not run):

| Inner air cells | Area at 60 s | Mean change of the arrival | At the head | At the flanks |
|---|---|---|---|---|
| 50 m | 1.7080 ha | | | |
| 25 m | 1.7163 ha | 0.550 s | 0.412 s | 0.960 s |
| 12.5 m | 1.7192 ha | 0.269 s | 0.199 s | 0.479 s |

- The change halves with the cells, at the head and at the flanks. So the test did not disprove the cause; it fits a first order error of the air cells beside the heated strip. It does not prove that nothing else adds to it.
- Levels 1 and 2 have inner cells of 100 and 50 m. The change between them (0.37 s after one minute) was smaller than the next one (0.91 s), so **the uncertainty from levels 1 and 2 alone can be too small for arrival times**. It is settled for a case only when its level 3 has run.
- The first comparison with the application is in [COMPARISON.md](COMPARISON.md).

## 10. Rule for use against the application

Written before the first comparison. It is not changed after one.

**Uncertainty of the reference.** For each quantity: the largest change between two neighbouring levels of the same run, at the same time.
- Burnt area, distance of the head, width: the change, in per cent of the finest level.
- Arrival times: over all compared places, the mean and the 90 % value (nine of ten places change less) of the size of the change, in seconds and as a share of the arrival time at the place.
- Wind changed by the fire: the change, in m/s.

**Verdict.** A difference between the application and the finest level of the reference
- of more than **three times** that uncertainty says something about the application;
- otherwise it is **not decided**. "Not decided" does not mean that the application is right.

With levels 1 and 2 only, the uncertainty is the one change between them, and the verdict is marked as preliminary.

**How a quantity is measured, the same way in both programs.** The arrival times are read by straight lines between cell centres; a cell that burnt from the start gets a time before 0 from its depth inside the first circle, so that the map has no kink there (`ArrivalMap`). Area, head and width come from that map at 1, 2, 3 and 4 minutes, so both runs go on for longer than that. A size is read only when the cells on both sides of the front have an arrival time; a run goes on until that is so (for the reference its front alone, in its last wind), and later times are not used for anything else. (Added on 26 December, after the first comparison had read slow flanks and backs too small. The rule for the verdict did not change; [COMPARISON.md](COMPARISON.md) lists the figures that did.) The head is measured from the centre of the first burning area along the wind, the width is the greatest extent across it. Places for the arrival: 24 directions around the centre, every 10 m from 70 m on, where both programs have an arrival later than the start and before 4 minutes. The wind changed by the fire is read at 10 m, as the part towards the fire 400 m from its first middle: against the wind, to the side, down the wind; and the largest change anywhere.

**What is shared and what is independent**
- Shared, so an error in it cannot be seen here: the published spread formulas and fuel tables (both call the same code in Fs.Solver), the heat of the fuel and its time constant, the depth over which the heat is spread (50 m), the share of the heat that warms the air, the step from 50 m to 10 m wind, and the rule which part of the fire's own wind the head feels (0.8 of the head speed).
- Independent: how the front moves over the map, the time steps, the air model with its pressure, buoyancy, turbulence and ground drag, how heat and wind go between the two, and the reading of the results.
- Not in the reference: any slow start. Its fire has its full speed from the first second. So it can judge the application's numerics with the slow start off. It has no evidence on whether a slow start is right, or which one: that needs measured fires.

**Checks that failed, and what each means for a comparison**
- **A2** (sharp inversion that the sounding does not contain): false wind up to 0.13 m/s over hills. On flat ground it is zero. Over hills no wind difference below 0.4 m/s is judged when there is such an inversion.
- **A6** (warm bubble): the strongest downward wind is 6.5 % too weak at 5 m cells. The strongest winds in a plume are not judged below 20 %.
- **A7** (cold bubble): published values with two starting states; no consequence for flat grass fires.
- **A11** (order of the steps 1.77 instead of 1.8): no consequence, the step is a small part of the uncertainty.
- **C6, C6b** (no order in the coupling step with the application's wind rule): 0.02 s in the arrival times, inside the uncertainty above.
- **Arrival times of all levels together have no order** (section 9). That is why the rule above uses the change itself and not a calculated error.


## 11. Second case for the application: heath in a weak wind

Written before its first run. The question: **is the wind that the fire makes in the application right enough, for each of its tiers?** The case `grass-flat` hardly tests it, because its front moves almost the same without that wind.

**The case `heath-calm`.** Heath of the application's table (20 t/ha, 1.3 m tall, 8 % moisture), 10 m wind of 2 m/s from the west, flat ground, a first burning circle of 60 m radius, 6 minutes (run to 6.5 so that minute 6 is measured like the others). Site of 800 m, air 3.2 km wide around it at the finer cells and 5.6 km at the coarser ones, 3 km high. The air is evenly mixed up to 1500 m and gets 3.3 K warmer for each km above: this is what the application takes by day when it has no sounding. First level: 20 levels in the air with the lowest 60 m thick, else as for grass. Levels 1 and 2 first.

**Expected strength of the coupling.** The convective number of Byram compares the power of the heat with the power of the wind: 2 g I / (density · cp · T · (wind - rate)³), with I the heat of a metre of head. From the command `strength`, with the 10 m wind:

| Case | Head rate | Heat of the fuel | Heat of a metre of head | Convective number |
|---|---|---|---|---|
| `grass-flat`, 4 m/s | 0.68 m/s | 9.5 MJ/m² | 6.5 MW | 10 |
| `heath-calm`, 2 m/s | 0.19 m/s | 37.2 MJ/m² | 7.1 MW | 67 |

So the plume should be nearly seven times stronger against the wind than in grass, and air should flow in from all sides.

**Why flat ground.** The reference can stand still over a slope (A1, C1), and this air has no inversion inside the lowest 1500 m. But from about 18 degrees on, the application adds rules that the reference does not have (gullies, attached flames, lee slopes), and the wind without fire over a hill is not the same in both programs. A difference could then not be given to the wind of the fire. A slope needs its own case, after this one.

**What is different in the inputs and stays so.** The wind without fire follows the logarithm of the height up to 500 m in the reference and a power of 0.14 in the application. Both have the same 10 m wind: the application gets the mean over 6 minutes of the wind that the reference has without its fire. The slow start is off. The circle is given so that it starts with 60 m.

**What is measured**
- The wind that the fire makes at 10 m, the part towards the middle of the first circle, as a mean from minute 3 to minute 6, because a plume in a weak wind pulses. At 200, 300, 400 and 600 m: against the wind, to the side, down the wind, and the mean of 24 directions (the inflow on all sides).
- Burnt area, head and width at 2, 4 and 6 minutes, and the arrival times up to 6 minutes, as in section 10.
- The effect of that wind on the spread: the area and the head with it against those without it. Without it is, in the reference, its front alone in its own wind without fire; in the application, the coupling set to 0.

**Marks.** They are choices, not values from a source. A number is judged only when the difference is more than three times the change between the levels (section 10). It is then "right enough" when
- W1: the inflow on all sides at 300 m and at 400 m is within one third of the reference;
- W2: against the wind, to the side and down the wind, at 300 m and at 400 m, the sign is that of the reference, where the reference itself is further from zero than its limit;
- W3: the change of the burnt area and of the head by the wind of the fire, at 6 minutes, is within 10 % of the area and of the head in the reference.

W3 is the one that matters for a user: where the fire is. W1 and W2 say whether it is right for the right reason, and they matter for smoke, embers and a second fire nearby.

**Limits known before the run.** Both programs spread the heat over the same depth of 50 m and use the same rule for what the head feels, so an error in these is not seen. A6 (section 9) says that the reference's strongest downward winds can be 6.5 % too weak. Whether the heath formula holds in a wind this weak is not asked here; both programs use the same one.

**Result** (levels 1 and 2): [COMPARISON.md](COMPARISON.md), "Heath in a weak wind".

## 12. Study: why the application draws in too much air in the heath case

Written before its runs. Section 11 found that the wind towards the fire in `standard` is 0.377 m/s on all sides at 400 m, against 0.192 in the reference (`fast` 0.311, `high` 0.282). The question: **which part of the application's air model makes it?** No product code changes. The study works on a copy of the source in the container, in which the constants of the air model are read from the environment (`Fs.Reference.Cli/Study/air.sh`). With nothing set, the copy must give the numbers of section 11 to every shown digit; otherwise nothing else counts.

**What differs, from reading both programs**

| | Application, `standard` | Reference |
|---|---|---|
| Air | constant density except for buoyancy (Boussinesq), heating at most 60 K | compressible |
| Cells of the air at the fire | 133 m, lowest level 30 m, time step 3 to 12 s | 100 and 50 m, lowest 60 and 30 m, step 2 and 1 s |
| Mixing length across / up at 50 m | 33 m / 0.25 of the level (7.5 m and more) | 18 m, near the ground 0.4 of the height: 13 m, the same in all directions |
| Limit of the mixing | 0.1 cell²/step | none (the step is made shorter) |
| Ground drag | logarithmic, from fuel height; the part of the wind without fire is given back | logarithmic, roughness 0.1 m |
| Sides, size | strip and weak pull towards the wind without fire, 6 km | strip, 5.6 km |
| Advection | semi-Lagrangian, up to 3 cells a step | fluxes of 5th and 3rd order |
| From 50 to 10 m | 0.80 | 0.74 |

**One change at a time**, tier `standard`, 10 m fire cells, the case of section 11:
- *Mixing*: constant 0.25 to 0.18, 0.10, 0 and 0.35; limit 0.1 to 0.05 and 0.2; the length of the reference (isotropic, Mason and Thomson 1992); heat mixed as fast as momentum instead of three times faster.
- *Ground drag*: none, twice.
- *Heat*: depth 50 m to 30 (the least the lowest level allows), 100 and 200 m.
- *Pressure solve*: tolerance 1e-3 to 1e-6 with up to 30 more rounds; only one round.
- *Sides and size*: strip off, pull off, domain 4.8 and 9 km with the same air cells.
- *Levels near the ground*: lowest 15 and 60 m; *top*: 5 km.
- *Air cells*: 100 m and 67 m. *Step*: at most 3 s.
- *Limit of the heating*: 60 K to 1000 K.
- `fast` has none of these. Its wind is the gradient of a potential, with the constant `PyroK` that the plan marks as not verified: 6e-4 to half and twice, and its smoothing over 300 s.
- **The other way round**, in the reference at level 1: mixing constant 0.25 and no wall length, both, 0.10, no ground drag, heat depth 100 m. A cause must move both programs the same way.

**Measured for each**: W1 and W2 of section 11 (mean of minutes 3 to 6); W3 (area and head at 6 minutes with and without the wind of the fire); the wind without a fire, from a run that is never lit, at 10 m over the place of the fire. The wind that the fire makes is given in two ways: as the application shows it, and as the run with fire less the run that was never lit, which is how the reference measures it.

**Marks** (choices, not values from a source). The excess is `standard` less the reference, level 2: 0.185 m/s on all sides at 400 m, and 0.260 to the side at 300 m, where the reference is settled best.
- S1: a change is **the cause** when it alone takes away at least half of the excess at both places; it **contributes** when it takes away at least a fifth at one of them; otherwise it is **not the cause**.
- S2: the size of the domain, the pressure solve, the step and the limits are numerics. If one of them moves the inflow at one of the two places by more than 10 %, the application's own result is not settled there, and that is said whatever its sign.
- S3: a proposal must keep W2; keep W3 within 10 %; move area and head at 6 minutes by less than the limits of section 11 (0.075 ha, 0.9 m); and move the wind without a fire by less than 2 %.
- S4: a proposal needs a published source for its form **and** its number. The reference may confirm it but does not choose the number. If there is no source, the proposal says so and is not recommended.

**Second round, chosen after 15 rows of the first were read** (as it is; constants 0, 0.18, 0.35; the reference's length; no drag; heat 30 and 100 m; solve; heat as momentum; limit of the heating; cells 100 m; step 3 s; limit 0.05 and 0.2). The marks stay as they are. So far the wind follows the limit of the mixing and the step, and a higher limit does what a shorter step does. The limit is 0.1 cell²/step, so the longer the step, the less the air may mix. The suspicion: with steps of up to 12 s the limit, not the turbulence, decides. The rows that can prove this wrong:
- *step of 3 s with the limits held at the values of a 12 s step* (`CapH`, `CapV` = 0.25): if the wind stays as it is, the limit acts and not the step;
- *no limit up* (that part is solved implicitly and is stable without one); *no limit across*, with that part of the step cut into pieces short enough to be stable (at most 0.2 cell² per piece; the bound for the scheme is 0.25); *neither*;
- the share of the cells in the plume (more than 1 K warmer) whose mixing is cut by the limit, and the mean step.

**Third round, chosen after the second was read** (without the limit across, W1 is met; the limit up, the pressure solve, the strip and the drag do nothing). Being near the reference is not enough: without the limit the plume in the application is also slower (3 m/s against 7) and ends lower. So two more questions, with a mark each:
- S5: *is the result without the limits settled?* With the limits off, a step of 3 s, air cells of 100 m and of 67 m must each leave the inflow within 10 % at both places. If so, the limit was the numerical fault and the equations of the application give this wind by themselves; if not, the agreement with the reference at 133 m is luck, and that is said.
- *The same turbulence in both programs*: the length of the reference with the limits off, in the application, at 133, 100 and 67 m. If the inflow then still differs by more than a third, something other than turbulence differs too.
- The limit across at 0.25 instead of 0.1 (the bound of the scheme, one piece) is tried as the cheapest form.
- The rest of the first list: domain (4.8 and 9.2 km, so that the cell stays 133 m), lowest level 15 and 60 m, top 5 km, cells 67 m, no pull, and `fast`.

**Fourth round, chosen after the third was read.** S5 is not met: without the limits the inflow at 400 m is 0.166 m/s, but 0.243 with a step of 3 s. The agreement at 133 m is luck. But the air cells stand out: at 67 m `standard` gives 0.219 as it is and 0.174 with the length of the reference, against 0.192. The question is now whether 67 m is settled. Marks as in S5: cells of 50 m and a step of 3 s must each leave the inflow at 67 m within 10 % at both places, for the application as it is and with the length of the reference. The rest of the changes in the reference (constant 0.10, no wall length, heat depth 100 m) are run too.

**Fifth round: the candidate for a proposal.** Cells of 67 m in `high`, which today has 100 m, by the same marks (W1, and S3 against `high` as it is). In the same job `standard` as it is and with 67 m, so that the times can be compared.

The results of all five rounds are in [COMPARISON.md](COMPARISON.md).

## 13. Study: what the pulses of heat do to the smoke and the wind

Written before its runs. In a slow fire with large cells, a whole row of cells lights at once, and the heat into the air jumps (section 11: 91 to 1865 MW with cells of 30 m). Case heath-calm, `standard`, 12 minutes, cells of 30 and 10 m: today, and with the heat of each cell starting evenly over the time that the front needs to cross the cell (cell size over the speed at which the cell was reached). The amount of heat stays the same and comes on average half a crossing later. Only in the copy of the source.

Minute by minute: heat, strongest wind up, amount of smoke in the air, its mean height, the height below which 95 % of it is, the wind of the fire to the side at 400 m. The run with 10 m cells and the even heat is taken as the truth, because its pulses are the smallest. Marks (choices), over minutes 3 to 12:
- H1: the pulses matter for the smoke if the height of 95 % or the mean height with 30 m cells is on average more than 10 % away from the truth; for the wind, the same with the wind to the side.
- H2: spreading the heat helps if it brings that mean distance down by at least half, and it must not move the burnt area at 12 minutes by more than 1 %.
