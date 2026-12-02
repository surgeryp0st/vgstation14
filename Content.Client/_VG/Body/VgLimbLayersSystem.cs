using Content.Shared._VG.Body;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Body;

/// <summary>
///     Lets the sprite layers of a severed limb actually hide. The server marks them hidden through SS14's hideable
///     humanoid layers, with <see cref="SlotFlags.PREVENTEQUIP"/> standing for "the limb is gone"
///     (<c>SharedVgBodySystem.UpdateLimbVisuals</c>), but the client only hides a layer that some handler allows to hide,
///     and SS14 only allows that for markings (hair and the like), never for limbs.
///     <para>
///         The markings drawn on that limb go too (a lizard's frills and horns with its head, a tattoo with its arm):
///         SS14 only hides the few marking layers a hat may cover (hair, facial hair, snouts).
///     </para>
/// </summary>
public sealed class VgLimbLayersSystem : EntitySystem
{
    [Dependency] private MarkingManager _marking = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>
    ///     Layers whose markings this system hid, per body, so they come back when the limb does.
    /// </summary>
    private readonly Dictionary<EntityUid, HashSet<HumanoidVisualLayers>> _hiddenMarkings = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBodyComponent, HumanoidLayerVisibilityChangedEvent>(OnLayerVisibility);
        SubscribeLocalEvent<VgBodyComponent, ComponentShutdown>((uid, _, _) => _hiddenMarkings.Remove(uid));
    }

    private void OnLayerVisibility(Entity<VgBodyComponent> ent, ref HumanoidLayerVisibilityChangedEvent args)
    {
        if (args.Visible)
        {
            if (_hiddenMarkings.TryGetValue(ent, out var hiddenHere) && hiddenHere.Remove(args.Layer))
                SetMarkingsVisible(ent, args.Layer, true);
            return;
        }

        if (!TryComp<HideableHumanoidLayersComponent>(ent, out var layers))
            return;

        // Read-only access to the component: copy the dictionary out before calling into it (RA0002).
        var hidden = layers.HiddenLayers;
        if (!hidden.TryGetValue(args.Layer, out var slots) || (slots & SlotFlags.PREVENTEQUIP) == 0)
            return;

        args.ShouldHide = true;
        if (!_hiddenMarkings.TryGetValue(ent, out var set))
            _hiddenMarkings[ent] = set = new HashSet<HumanoidVisualLayers>();
        set.Add(args.Layer);
        SetMarkingsVisible(ent, args.Layer, false);
    }

    private void SetMarkingsVisible(EntityUid body, HumanoidVisualLayers layer, bool visible)
    {
        var query = AllEntityQuery<OrganComponent, VisualOrganMarkingsComponent>();
        while (query.MoveNext(out var organ, out var markingsComp))
        {
            if (organ.Body != body)
                continue;

            foreach (var markings in markingsComp.Markings.Values)
            {
                foreach (var marking in markings)
                {
                    if (!_marking.TryGetMarking(marking, out var proto) || proto.BodyPart != layer)
                        continue;

                    foreach (var sprite in proto.Sprites)
                    {
                        if (_sprite.LayerMapTryGet(body, sprite.GetLayerID(proto.ID), out var index, false))
                            _sprite.LayerSetVisible(body, index, visible);
                    }
                }
            }
        }
    }
}
