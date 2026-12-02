using Content.Server.Atmos.EntitySystems;
using Content.Server.Movement.Systems;
using Content.Shared._VG.Movement;
using Content.Shared.Atmos.Components;
using Content.Shared.Movement.Components;

namespace Content.Server._VG.Movement;

/// <summary>
///     vg13 allow_thrust(): a thrust takes its gas from the jetpack's tank; with less than that left (or what comes out
///     is under 0.005 mol) there's no thrust, and an empty jetpack switches off. Jetpacks that use no gas in SS14
///     (the xenoborg's) don't run out.
/// </summary>
public sealed class VgJetpackFuelSystem : EntitySystem
{
    [Dependency] private GasTankSystem _gasTank = default!;
    [Dependency] private JetpackSystem _jetpack = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgJetpackComponent, VgJetpackThrustEvent>(OnThrust);
    }

    private void OnThrust(Entity<VgJetpackComponent> ent, ref VgJetpackThrustEvent args)
    {
        if (!TryComp<JetpackComponent>(ent, out var jetpack) || !HasComp<ActiveJetpackComponent>(ent))
            return;

        if (jetpack.MoleUsage <= 0)
        {
            args.Allowed = true;
            return;
        }

        if (!TryComp<GasTankComponent>(ent, out var tank) || tank.Air.TotalMoles < args.Moles)
        {
            _jetpack.SetEnabled((ent, jetpack), false);
            return;
        }

        var used = _gasTank.RemoveAir((ent, tank), args.Moles);
        _gasTank.UpdateUserInterface((ent, tank));
        args.Allowed = used.TotalMoles >= 0.005f;
    }
}
