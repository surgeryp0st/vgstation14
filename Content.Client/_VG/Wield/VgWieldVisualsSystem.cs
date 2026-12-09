using Content.Client.Items.Systems;
using Content.Shared._VG.Wield;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.Client._VG.Wield;

/// <summary>
///     vg13 update_wield() swapping an item's in-hand sheet: the wielded Hecate is drawn from the 64x64 in-hands.
/// </summary>
public sealed class VgWieldVisualsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgWieldComponent, GetInhandVisualsEvent>(OnGetVisuals, after: [typeof(ItemSystem)]);
    }

    private void OnGetVisuals(Entity<VgWieldComponent> ent, ref GetInhandVisualsEvent args)
    {
        // Goes by the held prefix rather than Wielded: the item's state (and this event) can come in before the
        // wieldable's, and the wielded prefix has no state in the item's own in-hand sheet.
        if (ent.Comp.WieldedSprite is not { } sprite || !TryComp<WieldableComponent>(ent, out var wieldable) ||
            !TryComp<ItemComponent>(ent, out var item) || item.HeldPrefix == null ||
            item.HeldPrefix != wieldable.WieldedInhandPrefix)
        {
            return;
        }

        var state = $"{item.HeldPrefix}-inhand-{args.Location.ToString().ToLowerInvariant()}";
        args.Layers.Clear();
        args.Layers.Add((state, new PrototypeLayerData { RsiPath = sprite.ToString(), State = state }));
    }
}
