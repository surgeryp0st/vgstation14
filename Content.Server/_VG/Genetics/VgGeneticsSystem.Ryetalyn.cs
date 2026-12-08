using System.Linq;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Preferences;

namespace Content.Server._VG.Genetics;

public sealed partial class VgGeneticsSystem
{
    /// <summary>
    ///     vg13 ryetalyn on_mob_life(): every active gene that can be turned off is (not those natural to the species,
    ///     and a monkey stays a monkey), the disabilities and muteness go, the blindness and deafness of damage stay.
    ///     As in vg13 the SE blocks are left as they are, so the next mutation check can wake the genes again.
    /// </summary>
    public void CureGenes(Entity<VgDnaComponent> ent)
    {
        var changed = false;
        foreach (var id in ent.Comp.ActiveGenes.ToArray())
        {
            if (!_prototypes.TryIndex(id, out var gene) || (gene.Flags & VgGeneFlags.Natural) != 0 || GetBlock(gene) == VgDna.MonkeyBlock)
                continue;

            Deactivate(ent, gene);
            ent.Comp.ActiveGenes.Remove(id);
            changed = true;
        }

        _handicaps.Remove(ent, ~(VgDisability.Obese | VgDisability.Deaf | VgDisability.Blind));
        if (!changed)
            return;

        Dirty(ent);
        var ev = new VgGenesChangedEvent();
        RaiseLocalEvent(ent, ref ev);
        UpdateAppearance(ent);
    }
}
