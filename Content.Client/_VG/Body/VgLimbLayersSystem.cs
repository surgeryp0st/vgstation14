using Content.Shared._VG.Body;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;

namespace Content.Client._VG.Body;

/// <summary>
///     Lets the sprite layers of a severed limb actually hide. The server marks them hidden through SS14's hideable
///     humanoid layers, with <see cref="SlotFlags.PREVENTEQUIP"/> standing for "the limb is gone"
///     (<c>SharedVgBodySystem.UpdateLimbVisuals</c>), but the client only hides a layer that some handler allows to hide,
///     and SS14 only allows that for markings (hair and the like), never for limbs.
/// </summary>
public sealed class VgLimbLayersSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBodyComponent, HumanoidLayerVisibilityChangedEvent>(OnLayerVisibility);
    }

    private void OnLayerVisibility(Entity<VgBodyComponent> ent, ref HumanoidLayerVisibilityChangedEvent args)
    {
        if (args.Visible || !TryComp<HideableHumanoidLayersComponent>(ent, out var layers))
            return;

        // Read-only access to the component: copy the dictionary out before calling into it (RA0002).
        var hidden = layers.HiddenLayers;
        if (hidden.TryGetValue(args.Layer, out var slots) && (slots & SlotFlags.PREVENTEQUIP) != 0)
            args.ShouldHide = true;
    }
}
