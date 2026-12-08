// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Explosion;
using Content.Server.Administration.Logs;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Lighting;
using Content.Shared._VG.Popups;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Lighting;

/// <summary>
///     vg13 /obj/item/weapon/light: shatters when thrown, crushed in hand or whacked against something on harm intent;
///     "A replacement / burnt-out / broken [name]."; each switch-on may burn it out, and a rigged one explodes.
/// </summary>
public sealed class VgLightItemSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedLightBulbSystem _bulbs = default!;
    [Dependency] private SharedPoweredLightSystem _fixtures = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private VgLightFixtureSystem _fixtureSys = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLightItemComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgLightItemComponent, VgLightStateChangedEvent>(OnStateChanged);
        SubscribeLocalEvent<VgLightItemComponent, VgLightSwitchOnEvent>(OnSwitchOn);
        SubscribeLocalEvent<VgLightItemComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<VgLightItemComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgLightItemComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgLightItemComponent, MeleeHitEvent>(OnMeleeHit);
    }

    private void OnMapInit(Entity<VgLightItemComponent> ent, ref MapInitEvent args) => Describe(ent);

    private void OnStateChanged(Entity<VgLightItemComponent> ent, ref VgLightStateChangedEvent args)
    {
        Describe(ent);
        if (TryComp(ent, out LightBulbComponent? bulb) && bulb.State == LightBulbState.Broken)
            _fixtureSys.LightBroke(ent);
    }

    /// <summary>vg13 update(): the description says what state it's in.</summary>
    private void Describe(EntityUid uid)
    {
        if (!TryComp(uid, out LightBulbComponent? bulb))
            return;
        var key = bulb.State switch
        {
            LightBulbState.Burned => "vg-light-desc-burned",
            LightBulbState.Broken => "vg-light-desc-broken",
            _ => "vg-light-desc-ok",
        };
        _meta.SetEntityDescription(uid, Loc.GetString(key, ("name", Name(uid))));
    }

    /// <summary>vg13 /obj/machinery/light/update(): a switch-on counts, sets off a rigged light, or burns it out with
    /// prob(min(60, switchcount² × 0.01)).</summary>
    private void OnSwitchOn(Entity<VgLightItemComponent> ent, ref VgLightSwitchOnEvent args)
    {
        ent.Comp.SwitchCount++;
        Dirty(ent);

        // vg13 flicker() updates with trigger 0: the switch counts, nothing more.
        if (_fixtureSys.Flickering(args.Fixture))
            return;

        if (ent.Comp.Rigged)
        {
            Explode(args.Fixture, ent);
            return;
        }

        var chance = Math.Min(60f, ent.Comp.SwitchCount * ent.Comp.SwitchCount * 0.01f) / 100f;
        if (_random.Prob(chance))
            _bulbs.SetState(ent, LightBulbState.Burned);
    }

    /// <summary>vg13 explode(): the light breaks, then a small explosion takes the fixture with it.</summary>
    private void Explode(EntityUid fixture, Entity<VgLightItemComponent> bulb)
    {
        _bulbs.SetState(bulb, LightBulbState.Broken);
        _bulbs.PlayBreakSound(bulb);
        _adminLog.Add(LogType.Explosion, LogImpact.High, $"Rigged light {ToPrettyString(bulb):light} exploded in {ToPrettyString(fixture):fixture}");

        var coords = _transform.GetMapCoordinates(fixture);
        Timer.Spawn(TimeSpan.FromSeconds(0.2), () =>
        {
            _explosion.Explode(coords, 0, 0, 2, null);
            if (!TerminatingOrDeleted(fixture))
                QueueDel(fixture);
        });
    }


    /// <summary>vg13 throw_impact(): a thrown light shatters.</summary>
    private void OnLand(Entity<VgLightItemComponent> ent, ref LandEvent args) => Shatter(ent);

    /// <summary>vg13 attack_self(): on harm intent you crush it.</summary>
    private void OnUseInHand(Entity<VgLightItemComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || _combat.GetIntent(args.User) != VgIntent.Harm)
            return;
        args.Handled = true;
        _vgPopup.Self(args.User, Loc.GetString("vg-light-crush", ("light", ent.Owner)), null);
        Shatter(ent);
    }

    /// <summary>vg13 afterattack(): on harm intent it shatters against what it was used on, unless that's a fixture.</summary>
    private void OnAfterInteract(Entity<VgLightItemComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.CanReach || args.Target is not { } target || HasComp<PoweredLightComponent>(target))
            return;
        Whack(ent, args.User, target);
    }

    /// <summary>vg13 calls afterattack() after an attack too.</summary>
    private void OnMeleeHit(Entity<VgLightItemComponent> ent, ref MeleeHitEvent args)
    {
        foreach (var hit in args.HitEntities)
        {
            Whack(ent, args.User, hit);
            return;
        }
    }

    private void Whack(Entity<VgLightItemComponent> ent, EntityUid user, EntityUid target)
    {
        if (_combat.GetIntent(user) != VgIntent.Harm || !CanShatter(ent))
            return;
        _vgPopup.Self(user, Loc.GetString("vg-light-whack", ("light", ent.Owner), ("target", target)), null);
        Shatter(ent);
    }

    private bool CanShatter(EntityUid uid) =>
        TryComp(uid, out LightBulbComponent? bulb) && bulb.State != LightBulbState.Broken;

    /// <summary>vg13 shatter(): a working or burnt-out light breaks, with a message and a sound.</summary>
    public bool Shatter(Entity<VgLightItemComponent> ent, bool verbose = true)
    {
        if (!CanShatter(ent))
            return false;
        if (verbose)
            _vgPopup.Visible(ent, Loc.GetString("vg-light-shatters", ("light", ent.Owner)), null, null);
        _bulbs.SetState(ent, LightBulbState.Broken);
        _audio.PlayPvs(ent.Comp.ShatterSound, ent, AudioParams.Default.WithVariation(0.125f));
        return true;
    }
}
