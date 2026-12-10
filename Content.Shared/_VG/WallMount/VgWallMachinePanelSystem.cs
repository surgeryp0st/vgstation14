// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Power;
using Content.Shared.UserInterface;
using Content.Shared.Wires;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     When vg13's wall machines let a screwdriver expose their wires, and when they show their interface. Predicted, so
///     SS14's panel doesn't open on the client first. The building itself is the server's (<c>VgApcBuildSystem</c>,
///     <c>VgWallBuildSystem</c>).
/// </summary>
public sealed class VgWallMachinePanelSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgApcBuildComponent, AttemptChangePanelEvent>(OnApcPanel);
        SubscribeLocalEvent<VgApcBuildComponent, ActivatableUIOpenAttemptEvent>(OnApcOpen);
        SubscribeLocalEvent<VgWallBuildComponent, AttemptChangePanelEvent>(OnBuildPanel);
        SubscribeLocalEvent<VgWallBuildComponent, ActivatableUIOpenAttemptEvent>(OnBuildOpen);
    }

    // vg13 APC attackby(): a screwdriver exposes the wires only with the cover shut and the board screwed in; with the
    // cover open it works the board instead.
    private void OnApcPanel(Entity<VgApcBuildComponent> ent, ref AttemptChangePanelEvent args)
    {
        if (ent.Comp.Cover != 0 || ent.Comp.Electronics != 2 || ent.Comp.Broken)
            args.Cancelled = true;
    }

    // vg13 attack_hand(): with the cover open a hand works the cell, and a loose board or a broken APC shows nothing.
    private void OnApcOpen(Entity<VgApcBuildComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (ent.Comp.Cover != 0 || ent.Comp.Electronics != 2 || ent.Comp.Broken)
            args.Cancel();
    }

    // vg13: the screwdriver toggles wiresexposed only at buildstage 2.
    private void OnBuildPanel(Entity<VgWallBuildComponent> ent, ref AttemptChangePanelEvent args)
    {
        if (ent.Comp.Stage != 2)
            args.Cancelled = true;
    }

    private void OnBuildOpen(Entity<VgWallBuildComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (ent.Comp.Stage != 2)
            args.Cancel();
    }
}
