// What the looks of the map need from the simulation. Ash on the ground (H13) and the drying of the leaves (H15) are computed
// only for a run that starts while their look is on; without it a run does no work for them. No TypeScript behind it.
using Fs.Solver.Derived;

namespace Fs.App;

public sealed class LookNeeds
{
    /// <summary>The looks that the map draws: the simulation screen sets them before it starts a run.</summary>
    public IReadOnlyList<string> Looks { get; set; } = [];

    /// <summary>The fields to compute for these looks; null: none.</summary>
    public DerivedOptions? Derived => For(Looks);

    public static DerivedOptions? For(IReadOnlyList<string> looks)
    {
        var o = new DerivedOptions { Ash = looks.Contains("h13"), LeafDrying = looks.Contains("h15") };
        return o.Ash || o.LeafDrying ? o : null;
    }
}
