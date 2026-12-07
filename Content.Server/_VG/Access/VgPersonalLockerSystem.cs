// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Interaction;
using Content.Shared.Lock;

namespace Content.Server._VG.Access;

/// <summary>
///     vg13's personal closet (closets/secure/personal.dm): the first ID card swiped on it owns it. A card locks and
///     unlocks it if nobody owns it yet, if it is the owner's, or if its holder has Personal Lockers access.
/// </summary>
public sealed class VgPersonalLockerSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _reader = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPersonalLockerComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(LockSystem) });
    }

    private void OnInteractUsing(Entity<VgPersonalLockerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<IdCardComponent>(args.Used, out var card) || !TryComp<LockComponent>(ent, out var lockComp))
            return;

        args.Handled = true;
        if (string.IsNullOrEmpty(card.FullName))
            return;

        // vg13 togglelock(): they can open all lockers, or nobody owns this, or they own this locker.
        if (ent.Comp.RegisteredName != null && ent.Comp.RegisteredName != card.FullName && !_reader.IsAllowed(args.User, ent))
        {
            _popup.Self(args.User, Loc.GetString("vg-personal-locker-denied"), null);
            return;
        }

        _lock.ToggleLock(ent, args.User, lockComp);
        if (ent.Comp.RegisteredName != null)
            return;

        ent.Comp.RegisteredName = card.FullName;
        _meta.SetEntityDescription(ent, Loc.GetString("vg-personal-locker-owned", ("name", card.FullName)));
    }
}
