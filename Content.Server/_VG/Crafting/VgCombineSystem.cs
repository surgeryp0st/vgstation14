using Content.Shared._VG.Chat;
using Content.Shared._VG.Crafting;
using Content.Shared._VG.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Crafting;

/// <summary>vg13 create_in_hands(): see <see cref="VgCombineComponent"/>.</summary>
public sealed class VgCombineSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCombineComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<VgCombineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        foreach (var entry in ent.Comp.Entries)
        {
            if (!Matches(args.Used, entry))
                continue;

            args.Handled = true;
            Combine(ent, args.User, args.Used, entry);
            return;
        }
    }

    public bool Combine(EntityUid target, EntityUid user, EntityUid used, VgCombineEntry entry)
    {
        if (TryComp<StackComponent>(used, out var stack))
        {
            if (!_stacks.TryUse((used, stack), entry.Amount))
                return false;
        }
        else
        {
            UseUp(used);
        }

        var coords = Transform(target).Coordinates;
        UseUp(target);
        var result = Spawn(entry.Result, coords);
        _hands.PickupOrDrop(user, result);

        if (entry.Message is { } message)
            _vgPopup.Self(user, VgHtml.ToMarkup(Loc.GetString(message)), null);

        return true;
    }

    /// <summary>Out of the hand right away, so the result can go in it.</summary>
    private void UseUp(EntityUid uid)
    {
        _transform.DetachEntity(uid, Transform(uid));
        QueueDel(uid);
    }

    private bool Matches(EntityUid used, VgCombineEntry entry)
    {
        if (entry.Tag is { } tag && _tags.HasTag(used, tag))
            return true;

        if (entry.Used is not { } id || MetaData(used).EntityPrototype is not { } proto)
            return false;

        foreach (var (parent, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (parent == id.Id)
                return true;
        }

        return false;
    }
}
