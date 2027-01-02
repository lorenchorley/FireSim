# Derived fields: falling ash and leaves that dry

Two fields for the looks of the map: H13 (falling ash) and H15 (leaves that dry before the fire). They read the
simulation after each step and write to nothing in it. A run gives the same numbers with and without them; the recorded
runs prove it (`Fs.Solver.Tests/Derived/WholeRunDerivedTests.cs`).

They are off. `SimulationOptions.Derived = new DerivedOptions { Ash = true, LeafDrying = true }` turns them on.

| Field | Layer in `SimSnapshot.Layers` | Unit | Memory |
|---|---|---|---|
| Ash on the ground | `ash` | g/m² | one float per cell |
| Share of the leaf water that is gone, also taken as the brown share of the green | `leafBrown` | 0 to 1 | one float per cell |

The layers exist only when the fields are on. A checkpoint holds a copy of each field, outside the byte count of the ring
(at most 9 copies).

The app turns them on only for a run that starts with the look H13 or H15 on (`Fs.App/LookNeeds.cs`).

Extra time of both fields together, in % of the rest of the calculation (commit 261140e4, eight readings each, settled code,
other work on the computer; single readings from 0.5 to 5.0 %):

| Run | Extra time |
|---|---|
| Katoomba 3 km, fast, 30 minutes | 3.0 % |
| Katoomba 6 km, fast, 2 hours | 3.0 % |
| Warrumbungles 6 km, fast, 2 hours | 4.3 % |
| Katoomba 3 km, standard, 2 hours | 0.7 % |

The goal was 3 %. The Warrumbungles run is over it, so the fields stay off unless a look needs them.

"Chosen" below means: no published source was found, the value is a judgement. "Not read" means: the number comes from a
summary, a search result or another paper that quotes the source, not from the source itself.

## H13, falling ash

1. Burnt fuel: heat release of the step (kW/m²) × step ÷ 18,600 kJ/kg, the same heat yield as the fire model.
2. A share of it goes up as flakes, in parcels that follow the heat of the cells.
3. A parcel starts at a random height below the height where the plume rises as fast as the flake falls. The plume is the
   one of the embers (`Embers/Params.cs`: 1.5 F^(1/3), 200 m), moved downwind by the lean of the plume.
4. It falls with the settling speed of its size, carried by the simulated wind. In the standard and high tiers that wind
   has the updraught of the fire; in the fast tier it has not.
5. It comes down as a round spot. The spot grows with the distance travelled.

| Coefficient | Value | Published range | Source |
|---|---|---|---|
| Share of the burnt fuel that leaves as charred flakes | 0.02 | 0.02; 0.05 to 0.07 in Scordo's terms | Lynch, Clark and Stocks 2004 (not read); Scordo et al. 2026, abstract EGU26-5840 |
| Density of a flake | 300 kg/m³ | 150 to 300 | Scordo et al. 2026. Petersen and Banerjee 2024 measured 360 for embers |
| Size of the flakes | 0.1 to 2 mm | 0.01 to 2 mm | Scordo et al. 2026; the lower limit is chosen |
| Mass over the sizes | equal per step of the logarithm | none found | chosen |
| Settling speed | 0.1 to 3 m/s, from the size | | drag of a sphere, Schiller and Naumann 1933 (not read) |
| Spread of a spot | 0.08 x (1 + 0.0001 x)^(-1/2) | x from 100 m to 10 km | Briggs 1973, open country, class D (not read; two secondary sources agree) |
| Reach of the spread, parcels per minute, step of a parcel | 2.5 σ, 24, 20 s | | chosen (cost) |

Order of size, for comparison only: Scordo et al. 2026 measured 0.35 to 11.1 g/m² in 16 days, 4 to 40 km from the
Caldor fire. Nothing here was fitted to it.

Not modelled: ash that the wind lifts again, rain, flakes that break, the ash that stays where the fuel burnt.

## H15, leaves that dry before the front

Each cell ahead of the front (the band of the fire model, 8 cells) has one kind of leaf. The leaf is held at 100 °C. What
the flame and the hot gas bring, less what the leaf gives back, boils its water off. When the balance is negative nothing
happens. The heat to warm the leaf is counted together with the heat to boil its water.

| Coefficient | Value | Published range | Source |
|---|---|---|---|
| Flame temperature | 1090 K | 1090 to 1200 K | AS 3959 as quoted by Sharples 2017; Tan et al. 2005 |
| Flame emissivity | 0.95 | | Tan et al. 2005 |
| Shape of the flame | wide, upright, as high as the flame height of the nearest burning cell | | the view factor is geometry; upright is chosen |
| Radiation that passes the air | 0.8 | 0.79 to 0.83 at 20 to 60 m, from the formula of Fuss and Hamins 2002 in Tan et al. 2005 | chosen in that range |
| Leaves and trunks in between | none | | chosen: gives too much drying in dense forest |
| Leaf emissivity | 0.96 | 0.938 to 0.995 | Idso et al. 1969 (not read) |
| Projection of a leaf | 0.5 | | geometry, leaves turned at random |
| Gas temperature on the plume axis | 4.47 I^(2/3) / s (kW/m, m) | constant 11.6 in kcal units; 8.9 in his 1975 paper | Van Wagner 1973, as quoted in University of Idaho Bulletin 53 (1990) |
| Lean of the plume | sin² A = 0.0256 I / (0.0256 I + U³) | | Van Wagner 1973, same bulletin. Its text calls the wind part weak |
| Profile across the plume | exp(-41 r²/s²) | | Rouse, Yih and Humphreys 1952, as quoted in a lecture text |
| Highest gas temperature rise | 800 K | | chosen |
| Heat exchange of a leaf | 3.85 √(u/w) W/m²/K | | laminar flat plate, 0.664 Re^(1/2) Pr^(1/3); real leaves exchange more |
| Wind at the leaf | 10 m wind ÷ wind reduction factor, at least 0.5 m/s | | chosen |
| Leaf held at the boiling point | 100 °C | | Albini 1985; De Mestre et al. 1989 (not read) |
| Heat capacity of the dry leaf | 1500 J/kg/K | | chosen |
| Eucalypt leaf mass per area | 0.25 kg/m² | 0.17 to 0.5 | Schulze et al. 2006 (2 to 6 m²/kg) |
| Eucalypt leaf water per dry mass | 1.2 | 1.015 to 1.561 are the two thresholds | Nolan et al. 2016 |
| Heath, pine and grass: mass per area and water | 0.2, 0.25, 0.06 kg/m²; 1.0 | | chosen |
| Widths of the leaves | 20, 5, 2, 5 mm (eucalypt, heath, pine, grass) | | chosen |
| Height of the leaves | 0.7 of the trees, 0.5 of shrubs or grass | | chosen |
| Time between two updates; way of the front with one distance | 30 s; 10 m, at most 12 parts | | chosen (cost). A test compares with an update at each step: at most 0.10 apart on average |
| Brown share = water lost | equal | | chosen |

Steam: `LeafDrying.WaterLost(k)` gives kg/m² of water that the canopy of a cell has lost: canopy load × water × share. The
steam between two pictures is the difference. It is the only steam that follows from the calculation.

A cell that the front reaches between two updates gets the heat of the time before the front came, from its arrival time.
A cell that an ember or the first ignition lights gets this heat too, although no front came to it.
The leaf layer of a picture can be up to 30 s old.

Not modelled: leaves that die at 60 °C and turn brown hours later, drying by the sun or by the dry air, and what the fire
does to the leaves after it has reached the cell.

## What a look must say

* Ash: "Computed from the burnt fuel and the simulated wind. The amount is an estimate: the share that becomes ash comes
  from one study, the sizes of the flakes are chosen."
* Leaves: "Computed from the heat of the front. Water in the leaves, their size and the step from dry to brown are chosen."

## Can the simulation show a fire whirl (H2)?

No, at neither 30 m nor 10 m fire cells. Such a look would have to be marked as a picture without calculation, or stay out.

* Size. A fire whirl is metres to tens of metres wide. A grid shows a turning motion only when some 6 to 8 cells lie across
  it (a rule of thumb). The wind of the simulation lives on the cells of the **air**, 100 m or more, not on those of the
  fire. The smallest thing it can turn is some 600 to 800 m wide. Smaller fire cells change nothing: the wind on them is
  the wind of the air cells, laid over the terrain.
* Time. A whirl turns once in seconds. A step of the air is some seconds long and a picture comes each 60 s.
* The fast tier has no computed air motion, only a diagnosed wind. Nothing can turn in it by itself.
* What is there already: the fire model has a rule for lateral spread by turning air on lee slopes (the layer `vls`). It
  says where the spread occurs. It gives no whirl, no place of an axis and no speed.
* What could be read from the 3-D wind: the turning (vorticity) of the air over hundreds of metres, in the standard and
  high tiers. It would show where the air as a whole turns near the plume. That is a sign of favourable conditions, not a
  whirl.

What a computed whirl needs:

1. Air cells of 5 m or less around the front, with a time step under a second: a nested grid that moves with the fire.
   From 100 m to 5 m, each cubic metre costs 20³ = 8,000 times the cells and about 20 times the steps.
2. The heat of the flames given to the air at that scale, not spread over an air cell.
3. A model of the turbulence that does not damp the whirl, and friction at the ground, which feeds it.
4. Measurements of whirls to check against.

A cheaper way is a rule that says where whirls are likely (lee slope, strong heat, weak wind across), from a published
criterion. That gives a probability on the map, not a whirl that turns. No such criterion was looked for here.
