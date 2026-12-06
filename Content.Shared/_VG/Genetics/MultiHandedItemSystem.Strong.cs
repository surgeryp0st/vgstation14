using Content.Shared._VG.Genetics;

namespace Content.Shared.Item;

public sealed partial class MultiHandedItemSystem
{
    /// <summary>
    ///     vg13 MUSTTWOHAND: M_STRONG picks it up and carries it in one hand.
    /// </summary>
    private bool VgStrong(EntityUid user)
    {
        return TryComp<VgDnaComponent>(user, out var dna) && dna.Mutations.Contains(VgMutations.Strong);
    }
}
