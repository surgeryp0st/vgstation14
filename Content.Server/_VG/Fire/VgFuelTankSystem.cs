using Content.Server.Administration.Logs;
using Content.Server.Damage.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Temperature;

namespace Content.Server._VG.Fire;

/// <summary>
///     vg13 /obj/structure/reagent_dispensers/attempt_heating(): anything hot used on a fuel tank (a lit welder, a
///     lighter, a match) blows it up at once, whatever the intent: "That was stupid of you." A welder that isn't lit
///     still refuels from it (SS14's welder).
/// </summary>
public sealed partial class VgFuelTankSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Before SS14's welding damage, which would otherwise take the click.
        SubscribeLocalEvent<ReagentTankComponent, InteractUsingEvent>(OnInteractUsing,
            before: new[] { typeof(DamageOnToolInteractSystem) });
    }

    private void OnInteractUsing(Entity<ReagentTankComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.TankType != ReagentTankType.Fuel)
            return;

        var hot = new IsHotEvent();
        RaiseLocalEvent(args.Used, hot);
        if (!hot.IsHot)
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Explosion, LogImpact.High,
            $"{ToPrettyString(args.User):user} triggered a fuel tank explosion at {ToPrettyString(ent):target} with {ToPrettyString(args.Used):used}");
        _popup.Self(args.User, VgChatFormat.Wrap("vg-fuel-tank-stupid"), null, PopupType.LargeCaution);
        // vg13 explode(): the fuel goes up with it (the fuel bomb's clear_reagents()), as big as what was in it; an
        // empty tank still pops. With nothing left in it, the tank's own blast damage doesn't set off a second one.
        var fill = 0.25f;
        if (_solutions.TryGetSolution(ent.Owner, "tank", out var soln, out var solution))
        {
            fill = MathF.Max(fill, solution.FillFraction);
            _solutions.RemoveAllSolution(soln.Value);
        }

        if (TryComp<Content.Shared.Explosion.Components.ExplosiveComponent>(ent, out var explosive))
            _explosion.TriggerExplosive(ent, explosive, totalIntensity: explosive.TotalIntensity * fill, user: args.User);
    }
}
