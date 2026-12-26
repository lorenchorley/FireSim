# The application against the reference simulation

Case `grass-flat`: flat ground, cured grass at 8 % moisture, wind about 4 m/s, a first burning circle of 60 m radius, 4 minutes. Preliminary: the reference has run its levels 1 and 2 only, level 3 is not done. The rule for the verdict was written before the first comparison ([DESIGN.md](DESIGN.md), section 10): a difference counts only when it is more than three times the change between the levels of the reference.

**For the owner**
1. When the slow start is off and the map cells are small (10 m), the application agrees with the reference: burnt area and distance of the head are the same within what the reference can tell (0.4 % and 0.7 % apart), but the arrival times differ by 5 % on average, which is more than the uncertainty of the reference.
2. With its normal cells of 30 m the application moves such a small fire too slowly (area 7 % less), but it also lights a circle of 60 m radius as one of 82.5 m, so what a user draws burns 34 % too much after 4 minutes with the slow start off, and 16 % too much with today's slow start.
3. The slow start of today makes the area 19 % smaller and the corrected one 4 % smaller; the reference has no slow start, so it cannot say which of the two is right: only measured fires can.

## The numbers at 4 minutes

Tier standard. The circle is given so that it really is 60 m. **Bold** = more than the limit, so it says something about the application. Plain = not decided.

| Quantity | Reference, level 1 / 2 | Limit (3 × change) | Slow start off, 10 m cells | Corrected slow start, 10 m | Today's slow start, 10 m | Slow start off, 30 m cells |
|---|---|---|---|---|---|---|
| Burnt area (ha) | 3.710 / 3.665 | 0.135 | 3.678 | **3.503** | **2.985** | **3.413** |
| Head, from the middle (m) | 217.9 / 216.9 | 3.0 | 215.3 | **204.8** | **172.5** | **210.0** |
| Width (m) | 162.1 / 161.6 | 1.5 | **163.9** | 163.0 | **159.8** | 162.1 |
| Arrival, mean difference | 0.80 s (0.8 %) | 2.4 s (2.4 %) | **4.6 s (5.0 %)** | **11.5 s (12.9 %)** | **35.8 s (45.5 %)** | **14.4 s (19.1 %)** |
| Arrival, 90 % value | 2.4 s (2.3 %) | 7.3 s (6.9 %) | **9.4 s (11.0 %)** | **20.5 s (20.4 %)** | **62.3 s (59.1 %)** | **21.3 s (42.3 %)** |
| Fire's wind, strongest (m/s) | 1.73 / 2.04 | 0.94 | 1.17 | 1.13 | **1.01** | **1.03** |
| idem, 400 m against the wind | 0.029 / 0.032 | 0.009 | 0.027 | 0.025 | **0.021** | 0.024 |
| idem, 400 m to the side | 0.033 / 0.035 | 0.006 | **0.042** | 0.040 | 0.033 | **0.042** |
| idem, 400 m down the wind | -0.749 / -0.725 | 0.07 | **-0.48** | **-0.45** | **-0.36** | **-0.39** |

The fire's wind is the part towards the fire; a minus sign is away from it. The application takes a part of it out at the head of the fire, so its strongest value may be higher than shown.

## What stands behind it

- **What level 3 can change.** In a run of one minute the arrival times changed more from level 2 to 3 (0.91 s) than from 1 to 2 (0.37 s). So the limits for the arrival times here are probably too small, and the verdict on the 4.6 s and 9.4 s with the slow start off may become "not decided". The large differences (today's slow start, cells of 30 m) are far above that.
- **Wind.** In the reference the wind without fire falls from 3.87 m/s (1 minute) to 3.77 m/s (4 minutes) by the drag of the ground. The application holds its wind. In the first comparison it had 4 m/s; the area with the slow start off was then 3.806 ha, 3.8 % above the reference and just over the limit, and the head was 5.6 m too far. The table gives it the mean of the reference, 3.83 m/s. This was decided after the first comparison.
- **Tiers.** `high` gives the same verdicts as `standard` with the slow start off and 10 m cells, except to the side of the fire (0.036 m/s, not decided). `fast` has no 3-D air model: 400 m from the fire its wind is 0.13 to 0.18 m/s towards the fire on all sides, down the wind with the wrong sign, and its strongest value is 0.58 m/s. Its area is still 3.660 ha.
- **Where the difference in arrival comes from.** Without any fire wind, against the front of the reference alone in the same steady wind, the application is already 3.7 s off with 10 m cells and 12.8 s with 30 m cells. So most of it is how the front moves over the map, not the air.
- **The fire's wind hardly matters here.** The front of the reference alone, in its mean wind, gives 3.740 ha and a head at 216.7 m; the full reference 3.665 ha and 216.9 m. This case is a weak test of how the wind of a fire drives its spread.
- **The bigger circle.** The application adds 0.75 cells around an area that is lit (`IgnitionRadiusCells`). It is a fixed width, so its share falls for a larger fire. As drawn with 30 m cells and tier standard: 4.896 ha with the slow start off, 4.692 with the corrected one, 4.257 with today's.
- **Cells of 30 m** are half the radius of this circle. The size is read from arrival times at cell centres; that reading is tested to 2 % of the size, so smaller differences at 30 m are not judged.
- **Shared, so not checked here:** the published spread formulas, the fuel tables, the heat of the fuel and the rule how the head feels the wind. **Independent:** the movement of the front, the air, the turbulence, the drag of the ground, and how heat and wind are exchanged.

## The margin around a drawn fire

The application adds 0.75 fire cells around an area that is lit. The same circle of 60 m radius, drawn as a user draws it, tier standard, slow start off, 4 minutes (command `margin`; without = `LevelSet.IgnitionRadiusCells` set to 0):

| Fire cells | Radius at the start, with / without | Area with | Area without | Head with / without | Width with / without |
|---|---|---|---|---|---|
| 10 m | 67.5 / 60 m | 4.220 ha (+15 %) | 3.678 ha (0 %) | 223.3 / 215.3 m | 178.3 / 163.9 m |
| 20 m | 75 / 60 m | 4.587 ha (+25 %) | 3.525 ha (-4 %) | 229.2 / 213.1 m | 194.9 / 164.0 m |
| 30 m | 82.5 / 60 m | 4.896 ha (+34 %) | 3.413 ha (-7 %) | 234.8 / 210.0 m | 209.9 / 162.1 m |
| Reference | 60 m | | 3.665 ha | 216.9 m | 161.6 m |

In brackets: against the reference, level 2. Without the margin the fire no longer depends on the cell size by more than 7 %; with it, by 16 %, and all sizes are too large.

Made by `run grass-flat --minutes 4.5 --level 1` and `2` with `--folder FOLDER`, then `compare FOLDER 2 own` and `compare FOLDER 2 same`.
