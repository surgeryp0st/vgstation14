using Content.Shared.Physics;
using Content.Shared.Placeable;
using Robust.Shared.Physics.Events;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13 /datum/dna/gene/basic/midget: PASSTABLE, so a midget walks over (under) tables. Tables are the hard
///     placeable surfaces on SS14's table layer.
/// </summary>
public sealed class VgMidgetSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<VgDnaComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnPreventCollide(Entity<VgDnaComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled || !ent.Comp.Mutations.Contains(VgMutations.Dwarf))
            return;

        if (args.OtherFixture.CollisionLayer == (int) CollisionGroup.TableLayer && HasComp<PlaceableSurfaceComponent>(args.OtherEntity))
            args.Cancelled = true;
    }
}
