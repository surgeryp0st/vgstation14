using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Preferences;

public sealed partial class VgInhalerSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgInhalerComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<VgInhalerComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnUse(Entity<VgInhalerComponent> ent, ref UseInHandEvent args)
    {
        if (!args.Handled)
            args.Handled = Puff(ent, args.User, args.User);
    }

    private void OnAfterInteract(Entity<VgInhalerComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Handled && args.CanReach && args.Target is { } target)
            args.Handled = Puff(ent, target, args.User);
    }

    public bool Puff(Entity<VgInhalerComponent> ent, EntityUid target, EntityUid user)
    {
        if (!TryComp<BloodstreamComponent>(target, out var bloodstream) || _timing.CurTime < ent.Comp.NextPuff)
            return false;

        foreach (var slot in new[] { "mask", "head" })
        {
            if (_inventory.TryGetSlotEntity(target, slot, out var cover) &&
                TryComp<Content.Shared.Nutrition.Components.IngestionBlockerComponent>(cover, out var blocker) &&
                blocker.Enabled)
            {
                _popup.PopupEntity(Loc.GetString("vg-inhaler-covered", ("mask", cover.Value)), target, user);
                return true;
            }
        }

        var self = target == user;
        _popup.PopupEntity(Loc.GetString(self ? "vg-inhaler-self" : "vg-inhaler-help-self", ("target", target), ("inhaler", ent.Owner)), target, user);
        _popup.PopupEntity(
            Loc.GetString(self ? "vg-inhaler-others" : "vg-inhaler-help-others", ("user", user), ("target", target), ("inhaler", ent.Owner)),
            target,
            Robust.Shared.Player.Filter.PvsExcept(user),
            true);
        _audio.PlayPvs(ent.Comp.Sound, target);
        _bloodstream.TryAddToBloodstream((target, bloodstream), new Solution("albuterol", 5));
        ent.Comp.NextPuff = _timing.CurTime + ent.Comp.Cooldown;
        return true;
    }
}
