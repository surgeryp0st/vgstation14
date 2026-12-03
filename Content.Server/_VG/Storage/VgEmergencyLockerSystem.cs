using Content.Server.Popups;
using Content.Shared._VG.Storage;
using Content.Shared.Interaction;

namespace Content.Server._VG.Storage;

/// <summary>
///     vg13 emerglocker/attack_hand(): each click puts one set of the supplies on the locker's turf until it runs out.
///     Server-only, since spawning isn't predicted.
/// </summary>
public sealed class VgEmergencyLockerSystem : EntitySystem
{
    [Dependency] private readonly PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgEmergencyLockerComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnInteractHand(Entity<VgEmergencyLockerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.Amount <= 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-emergency-locker-empty"), ent, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("vg-emergency-locker-take", ("locker", ent.Owner)), ent, args.User);
        var coords = Transform(ent).Coordinates;
        foreach (var item in ent.Comp.Items)
        {
            SpawnAtPosition(item, coords);
        }
        ent.Comp.Amount--;
    }
}
