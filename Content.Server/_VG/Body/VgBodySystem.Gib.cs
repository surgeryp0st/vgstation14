using Content.Server.Body.Components;
using Content.Server.Ghost.Components;
using Content.Shared._VG.Body;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Physics;
using Content.Shared.Sprite;
using Robust.Shared.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private Content.Shared.IdentityManagement.IdentitySystem _identity = default!;
    [Dependency] private Content.Server._VG.Genetics.VgGeneticsSystem _genetics = default!;

    /// <summary>
    ///     The <see cref="RandomSpriteComponent"/> layer of a gib that takes the blood colour; the flesh layer keeps its own.
    /// </summary>
    private const string GibBloodLayer = "blood";

    protected override Color BloodColor(EntityUid uid)
    {
        if (TryComp<BloodstreamComponent>(uid, out var bloodstream) &&
            Prototypes.TryIndex<ReagentPrototype>(bloodstream.BloodReferenceSolution.Contents[0].Reagent.Prototype, out var blood))
        {
            return blood.SubstanceColor;
        }

        return base.BloodColor(uid);
    }

    protected override void SpawnedGib(EntityUid gib, Color blood)
    {
        if (!TryComp<RandomSpriteComponent>(gib, out var sprite) || !sprite.Selected.TryGetValue(GibBloodLayer, out var layer))
            return;

        sprite.Selected[GibBloodLayer] = (layer.State, blood);
        Dirty(gib, sprite);
        if (TryComp<Content.Shared._VG.Cleaning.VgCleanableComponent>(gib, out var cleanable))
            cleanable.Color = blood;
    }

    protected override void StreakGib(EntityUid gib, Direction direction)
    {
        var xform = Transform(gib);
        var target = xform.Coordinates.Offset(direction.ToVec());
        if (!_turf.TryGetTileRef(target, out var tile) || _turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable))
            return;

        _transform.SetCoordinates(gib, xform, target);
    }

    /// <summary>
    ///     vg13 head transfer_identity(): the severed head is named for its owner and takes their mind with the brain.
    /// </summary>
    protected override void LimbDropped(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid item)
    {
        if ((limb.BodyPart & VgBodyParts.Head) == 0)
            return;

        _metaData.SetEntityName(item, limb.Disfigured || ent.Comp.Husk
            ? Loc.GetString("vg-limb-head-disfigured-name")
            : Loc.GetString("vg-limb-head-name", ("owner", ent.Owner)));
        if (TryComp<VgLimbItemComponent>(item, out var head))
        {
            head.OwnerName = Name(ent);
            Dirty(item, head);
        }

        // As SS14's brains: a head can't do anything, so moving ghosts you.
        MoveMind(ent, item);
    }

    /// <summary>
    ///     vg13 head attach end_step(): the head's mind goes back into the body.
    /// </summary>
    /// <summary>Names follow the face (IdentitySystem) and the look follows the DNA, now husked or not.</summary>
    protected override void FaceChanged(EntityUid uid)
    {
        _identity.QueueIdentityUpdate(uid);
        if (TryComp<Content.Shared._VG.Genetics.VgDnaComponent>(uid, out var dna))
            _genetics.UpdateAppearance((uid, dna));
    }

    protected override void LimbAttached(Entity<VgBodyComponent> ent, VgLimb limb, Entity<VgLimbItemComponent> item)
    {
        if ((limb.BodyPart & VgBodyParts.Head) != 0)
            MoveMind(item, ent);
    }
}
