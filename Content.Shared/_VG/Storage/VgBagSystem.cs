using Content.Shared._VG.Movement;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13 bags (code/game/objects/items/weapons/storage/bags.dm): used in hand they empty onto your tile (storage.dm
///     attack_self() and quick_empty()), and a plant bag's colour can be changed (its "Change Bag Colour" verb).
/// </summary>
public sealed class VgBagSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private VgStorageSystem _storage = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;

    private static readonly VerbCategory ColourCategory = new("vg-plantbag-verb-colour", null);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StorageComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgPlantBagComponent, GetVerbsEvent<Verb>>(OnColourVerbs);
    }

    private void OnUseInHand(Entity<StorageComponent> bag, ref UseInHandEvent args)
    {
        if (args.Handled || !_storage.Enabled || !_storage.Get(bag).QuickEmpty || bag.Comp.Container.ContainedEntities.Count == 0)
            return;
        args.Handled = true;

        // Things land on the map: done on the server (docs/_VG/port-decisions.md).
        if (_tile.ServerOnly(args.User) || _net.IsClient || !_blocker.CanInteract(args.User, bag))
            return;

        _ui.CloseUi(bag.Owner, StorageComponent.StorageUiKey.Key, args.User);
        var where = Transform(args.User).Coordinates;
        foreach (var contained in new List<EntityUid>(bag.Comp.Container.ContainedEntities))
        {
            _container.Remove(contained, bag.Comp.Container, destination: where);
        }
    }

    private void OnColourVerbs(Entity<VgPlantBagComponent> bag, ref GetVerbsEvent<Verb> args)
    {
        // vg13: "set src in usr", the bag is on you.
        if (!args.CanAccess || !args.CanInteract || !OnMob(bag, args.User))
            return;

        var user = args.User;
        foreach (var colour in VgPlantBagComponent.Colours)
        {
            var chosen = colour;
            args.Verbs.Add(new Verb
            {
                Text = colour,
                Category = ColourCategory,
                Act = () => SetColour(bag, chosen),
            });
        }
    }

    private bool OnMob(EntityUid item, EntityUid user)
    {
        var parent = Transform(item).ParentUid;
        while (parent.IsValid())
        {
            if (parent == user)
                return true;
            parent = Transform(parent).ParentUid;
        }
        return false;
    }

    public void SetColour(Entity<VgPlantBagComponent> bag, string colour)
    {
        if (Array.IndexOf(VgPlantBagComponent.Colours, colour) < 0)
            return;
        _appearance.SetData(bag, VgPlantBagVisuals.State, colour);
    }
}
