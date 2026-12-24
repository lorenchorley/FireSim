# Result file of the reference simulation

`run CASE --out FILE` writes one JSON file (UTF-8, `format` = `firesim-reference-result/1`). `SeriesResult.Read` reads it back. A number that does not exist is `null`: a cell that was not reached, an order that could not be measured.

Units: metres, seconds after the ignition, hectares where the name says so. The origin is the south-west corner of the site. x goes east, y goes north.

| Field | Content |
|---|---|
| `case`, `windRule`, `width`, `height`, `duration` | what was run |
| `warnings` | sentences that a reader must see before the numbers |
| `area[]` | `time` and `hectares`: the value at the three levels (`coarse`, `middle`, `fine`), the observed `order`, the `error` of the finest value, and `even` (false: the three values do not come closer evenly, and `error` is their spread) |
| `arrival` | mean change of the arrival time from level to level, its order, the mean error of the finest level, and the cells that only one of two levels reached |
| `nx`, `ny`, `cell`, `arrivalS`, `arrivalErrorS` | raster of the arrival time at the finest level and of its error, row by row from the south-west corner. The cells are the fire cells of the coarsest level |
| `levels[]` | for each level: cell sizes, step, its own `arrival` raster, `history` (each minute: burnt area, heat in MW, strongest updraught in m/s), mean wind of the fire at 10 m on the inner air columns, largest change of the ground by the smoothing, and the time of calculation |

The errors are errors of calculation: cells, levels and steps. They do not say how true the fire formulas are.
