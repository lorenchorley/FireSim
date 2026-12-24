# Recorded samples of the TypeScript in tests

Reader of what `dotnet/ts-export/probes` recorded (format: `dotnet/reports/3-probes.md`), and an exact comparison that
names the first difference.

| file | what |
|---|---|
| `Samples.cs` | where things are: `FIX` (full recordings, `/work/fixtures`; snapshot frames in its `snaps/`, or in `FS_SNAPS` if set), the committed goldens |
| `ProbeSet.cs` | call records, raw frames, tapes, blobs, ember logs of one scenario |
| `Exact.cs` | `Exact.Same(recorded, actual, what)` and `Exact.Diff` |
| `make-frames.mjs`, `goldens/` | small frames made by the app's codec (codec tests) |

## Use

```csharp
var set = ProbeSet.Open("katoomba3-fast");           // FIX if set, else the committed goldens
var records = set.Calls("A5/headRosKernel");          // every window; Calls(probe, "w0") for one

foreach (CallRecord r in records)
{
    // Scalar arguments: the descriptors hold the exact numbers.
    double result = Maths.Function((double)r.Args[0]!, (double)r.Args[1]!);
    Exact.Same(r.Result, result, r.ToString());
}

foreach (RawFrame f in set.RawFrames("A2/buildTerrain"))     // empty without FIX
{
    var grid = Codec.Bind<GridSpec>(f.Args[0]);                // tree -> data class
    var z = (float[])f.Args[1]!;                               // typed arrays are CLR arrays
    Terrain terrain = TerrainBuilder.Build(grid, z);
    Exact.Same(f.Result, terrain, f.ToString());               // compares field by field
}
```

- **Goldens only** (no `FIX`): the first two records of each window, no raw frames, no tapes (only their hashes:
  `set.Golden("tapes")`, `set.Golden("draws")`, `ProbeSet.Generators()`). A test that needs raw frames ends with
  `Assert.Inconclusive` when `!set.Full`: never green without its samples.
- **Values in a record** are descriptors: numbers, strings, booleans, null, lists, objects; a typed array is
  `{"$ta":kind,"n":N,"h":hash}`. `Exact` compares a C# value with a descriptor (length and hash). Pass
  `new ExactOptions { Blobs = set }` to get the first differing element of a tape array.
- **Values in a raw frame** are full. `Codec.Bind<T>` types them; a function or `undefined` argument is null; a class
  instance carries `$class` and only its recorded fields are compared.
- `Exact` compares bits, with one exception: **any NaN equals any NaN**, in a number and in a typed array. JavaScript
  cannot tell NaNs apart, so a sign bit or a payload in a NaN is no difference. **-0 is not 0.**
- A recorded hash was taken over the TypeScript's own NaN bits. Against a hash alone, `Exact` also tries the array with
  all its NaNs positive, then all negative. An array whose recorded NaNs have mixed bits (or a typed array inside a list
  recorded as one hash) needs the blob or the raw frame.
- A C# field that the record does not have is a difference unless it is null, or `AllowExtra`, or in `Ignore`.
- A list of more than 32 objects is recorded as one hash of its JSON, which depends on the field order: it matches for
  decoded objects, and may not for objects built in C#. Compare those element by element against a raw frame.
