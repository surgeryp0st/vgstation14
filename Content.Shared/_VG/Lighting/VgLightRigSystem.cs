// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Popups;
using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Prototypes;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Lighting;

/// <summary>
///     vg13 /obj/item/weapon/light/on_syringe_injection(): five units of pure plasma from a syringe rig a light to
///     explode when it lights. Predicted, like the syringe.
/// </summary>
public sealed class VgLightRigSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public const string Plasma = "Plasma";
    public const int PlasmaNeeded = 5;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLightItemComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<VgLightItemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || _timing.ApplyingState || !TryComp(args.Used, out InjectorComponent? injector))
            return;
        if (!_proto.TryIndex(injector.ActiveModeProtoId, out var mode) || !mode.Behavior.HasFlag(InjectorBehavior.Inject))
            return;
        if (!_solutions.TryGetSolution(args.Used, injector.SolutionName, out var soln, out var solution))
            return;
        args.Handled = true;

        if (ent.Comp.Rigged)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-light-rig-full", ("light", ent.Owner)), args.User);
            return;
        }
        if (solution.Contents.Count != 1 || solution.GetTotalPrototypeQuantity(Plasma) < PlasmaNeeded)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-light-rig-no-effect", ("light", ent.Owner)), args.User);
            return;
        }

        _solutions.RemoveReagent(soln.Value, Plasma, PlasmaNeeded);
        ent.Comp.Rigged = true;
        Dirty(ent);
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(args.User):user} injected {ToPrettyString(ent):light} with plasma, rigging it to explode");
    }
}
