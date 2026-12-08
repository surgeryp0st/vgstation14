using Content.Server.Administration;
using Content.Shared._VG.Nutrition;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Smoking;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Temperature;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Smoking;

/// <summary>
///     vg13 cigarettes besides lighting them: a lit one is hot (is_hot()), one dipped in an open container soaks it up
///     (afterattack()), an unlit one lights off someone on fire (attack()), and a packet aimed at a mouth puts one in
///     it, or offers one to someone else (fancy.dm /cigarettes/attack() and pass()).
/// </summary>
public sealed partial class VgLighterSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> CigPack = "CigPack";
    private static readonly ProtoId<TagPrototype> CigaretteTag = "Cigarette";

    private void InitializeCigarettes()
    {
        SubscribeLocalEvent<VgSmokeTimeComponent, IsHotEvent>(OnSmokeIsHot);
        SubscribeLocalEvent<VgSmokeTimeComponent, AfterInteractEvent>(OnSmokeAfterInteract);
    }

    private void OnSmokeIsHot(Entity<VgSmokeTimeComponent> ent, ref IsHotEvent args)
    {
        args.IsHot |= TryComp<SmokableComponent>(ent, out var smokable) && smokable.State == SmokableState.Lit;
    }

    /// <summary>vg13 /cigarette/afterattack(): dipped into an open container.</summary>
    private void OnSmokeAfterInteract(Entity<VgSmokeTimeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target
            || !TryComp<SmokableComponent>(ent, out var smokable)
            || HasComp<Content.Shared.Chemistry.Components.ReagentTankComponent>(target) // not an open container in vg13
            || !_solutions.TryGetDrainableSolution(target, out var from, out var fromSolution)
            || _openable.IsClosed(target)
            || !_solutions.TryGetSolution(ent.Owner, smokable.Solution, out var to, out var toSolution))
            return;

        args.Handled = true;
        var user = args.User;
        var item = ("item", ent.Owner);
        var container = ("container", target);

        // "Dumping into acid, a dumb idea"; "Dumping a lit cigarette into water, the result is obvious".
        var acid = fromSolution.GetTotalPrototypeQuantity("SulfuricAcid") > 0
            || fromSolution.GetTotalPrototypeQuantity("PolytrinicAcid") > 0;
        var doused = smokable.State == SmokableState.Lit && fromSolution.GetTotalPrototypeQuantity("Water") > 0;
        if (acid || doused)
        {
            if (ent.Comp.Butt is { } butt)
                Spawn(butt, _transform.GetMapCoordinates(target));
            _vgPopup.Self(user, Loc.GetString(acid ? "vg-smoke-dip-acid" : "vg-smoke-dip-water", item, container), null);
            QueueDel(ent);
            return;
        }

        var moved = _solutions.SplitSolution(from.Value, toSolution.AvailableVolume);
        if (moved.Volume > 0)
        {
            _solutions.TryAddSolution(to.Value, moved);
            _vgPopup.Self(user, Loc.GetString("vg-smoke-dip", item, container), null);
        }
        else if (fromSolution.Volume <= 0)
        {
            // "you can't tell a cigarette is full".
            _vgPopup.Self(user, Loc.GetString("vg-smoke-dip-empty", container), null);
        }
    }

    /// <summary>
    ///     vg13 /cigarette/attack() and /cigarettes/attack(): an unlit cigarette lights off a burning mob, a lit one
    ///     aimed at a mouth lights the cigarette in it, a packet aimed at a mouth gives it a cigarette.
    /// </summary>
    private bool TryCigaretteOnMob(EntityUid used, EntityUid user, EntityUid target)
    {
        if (_tags.HasTag(used, CigPack))
            return TryPacketToMouth(used, user, target);

        if (!HasComp<VgSmokeTimeComponent>(used) || !TryComp<SmokableComponent>(used, out var smokable))
            return false;

        if (smokable.State == SmokableState.Unlit && TryComp<FlammableComponent>(target, out var flammable) && flammable.OnFire)
        {
            var key = target == user ? "vg-smoke-light-burning-self" : "vg-smoke-light-burning-other";
            Light((used, smokable), user, Loc.GetString(key, ("user", user), ("target", target), ("item", used)));
            return true;
        }

        return TryLightMouth(used, user, target);
    }

    /// <summary>vg13 /cigarettes/attack(): the packet's last cigarette into your mouth, or offered to someone else's.</summary>
    private bool TryPacketToMouth(EntityUid pack, EntityUid user, EntityUid target)
    {
        if (Zone(user) != Content.Shared._VG.Body.VgLimbs.Mouth || !TryComp<StorageComponent>(pack, out var storage))
            return false;

        EntityUid? cig = null;
        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (_tags.HasTag(contained, CigaretteTag))
                cig = contained;
        }

        if (cig == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-cigpack-empty"), null);
            return true;
        }

        if (_inventory.TryGetSlotEntity(target, "mask", out _))
        {
            _vgPopup.Self(user, Loc.GetString("vg-cigpack-no-space"), null);
            return true;
        }

        if (target == user)
        {
            if (_inventory.TryEquip(user, cig.Value, "mask", force: true))
                _vgPopup.Self(user, Loc.GetString("vg-cigpack-take"), null);
            return true;
        }

        _vgPopup.Self(user, Loc.GetString("vg-cigpack-try-pass", ("target", target)), null);
        if (_mobState.IsDead(target) || _mobState.IsDead(user) || !TryComp<ActorComponent>(target, out var actor))
        {
            _vgPopup.Self(user, Loc.GetString("vg-cigpack-not-gonna-work"), null);
            return true;
        }

        var offered = cig.Value;
        _dialog.OpenConfirm(actor.PlayerSession, Loc.GetString("vg-cigpack-pass-prompt", ("user", user), ("item", offered)),
            () => PassCigarette(pack, user, target, offered),
            () =>
            {
                var refused = Loc.GetString("vg-cigpack-refused", ("user", user), ("target", target), ("item", offered));
                _vgPopup.Visible(target, refused, refused, null);
            });
        return true;
    }

    /// <summary>vg13 /cigarettes/pass(), once they said yes: still next to them, packet still in hand, mouth still free.</summary>
    public void PassCigarette(EntityUid pack, EntityUid user, EntityUid target, EntityUid cig)
    {
        if (Deleted(pack) || Deleted(user) || Deleted(target) || Deleted(cig)
            || !_container.TryGetContainingContainer(cig, out var container) || container.Owner != pack)
            return;

        if (!_interaction.InRangeUnobstructed(user, target))
        {
            _vgPopup.Self(user, Loc.GetString("vg-cigpack-stay-still"), null);
            _vgPopup.Self(target, Loc.GetString("vg-cigpack-moved-away", ("user", user)), null);
            return;
        }

        if (_hands.GetActiveItem(user) != pack)
        {
            _vgPopup.Self(user, Loc.GetString("vg-cigpack-keep-in-hand", ("pack", pack)), null);
            _vgPopup.Self(target, Loc.GetString("vg-cigpack-put-away", ("user", user), ("pack", pack)), null);
            return;
        }

        if (!_inventory.TryEquip(target, cig, "mask", force: true))
            return;
        var passed = Loc.GetString("vg-cigpack-passed", ("user", user), ("target", target), ("item", cig));
        _vgPopup.Visible(user, passed, passed, null);
    }

    private string? Zone(EntityUid user)
    {
        return TryComp<Content.Shared._VG.Combat.VgIntentComponent>(user, out var intent) ? intent.Zone : null;
    }
}
