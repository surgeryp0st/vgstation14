using Content.Shared._VG.Popups;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash;
using Content.Shared.Foldable;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Popups;

namespace Content.Shared._VG.Clothing;

/// <summary>vg13 welding goggles' toggle(). The goggles are folded while up.</summary>
public sealed partial class VgWeldingGogglesSystem : EntitySystem
{
    [Dependency] private FoldableSystem _foldable = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWeldingGogglesComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgWeldingGogglesComponent, FoldedEvent>(OnFolded);
        Subs.SubscribeWithRelay<VgWeldingGogglesComponent, FlashAttemptEvent>(OnFlashAttempt, held: false);
    }

    private void OnUseInHand(Entity<VgWeldingGogglesComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<FoldableComponent>(ent, out var foldable))
            return;
        args.Handled = true;
        if (!_foldable.TryToggleFold(ent, foldable, args.User))
            return;
        var message = foldable.IsFolded ? "vg-welding-goggles-up" : "vg-welding-goggles-down";
        _vgPopup.Self(args.User, Loc.GetString(message, ("goggles", ent)), args.User, PopupType.Small);
    }

    private void OnFolded(Entity<VgWeldingGogglesComponent> ent, ref FoldedEvent args)
    {
        if (TryComp<EyeProtectionComponent>(ent, out var eye))
            eye.ProtectionTime = args.IsFolded ? TimeSpan.Zero : ent.Comp.ProtectionTime;
    }

    /// <summary>Down, they keep flashes out as a welding mask does.</summary>
    private void OnFlashAttempt(Entity<VgWeldingGogglesComponent> ent, ref FlashAttemptEvent args)
    {
        if (!TryComp<FoldableComponent>(ent, out var foldable) || !foldable.IsFolded)
            args.Cancelled = true;
    }
}
