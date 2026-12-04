using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Silicons.Laws.Components;

namespace Content.Server._VG.Machines;

/// <summary>vg13 fluff computer attack_hand(): see <see cref="VgFluffComputerComponent"/>.</summary>
public sealed class VgFluffComputerSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFluffComputerComponent, ActivateInWorldEvent>(OnActivate);
    }

    /// <summary>What using this computer tells the user (vg13 to_chat, which also works without power).</summary>
    public string DenyMessage(Entity<VgFluffComputerComponent> ent, EntityUid user)
    {
        if (!ent.Comp.TooOld)
            return Loc.GetString("vg-fluff-computer-access-denied");
        return Loc.GetString(HasComp<SiliconLawBoundComponent>(user)
            ? "vg-fluff-computer-unknown-interface"
            : "vg-fluff-computer-buttons");
    }

    private void OnActivate(Entity<VgFluffComputerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        _popup.PopupEntity(DenyMessage(ent, args.User), ent.Owner, args.User, PopupType.SmallCaution);
    }
}
