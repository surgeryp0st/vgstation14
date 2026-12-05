using Content.Server._VG.Body;
using Content.Server.Ghost;
using Content.Server.EUI;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Ghost.Components;
using Content.Shared.Clumsy.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Electrocution;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 defibrillator (defib.dm) and its wall recharger (defibcharger.dm).
/// </summary>
public sealed class VgDefibrillatorSystem : SharedVgDefibrillatorSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgBodySystem _vgBody = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSleeperSystem _sleeper = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;

    private const float MinHealth = -100;
    private const string Sparks = "EffectSparks";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDefibrillatorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDefibrillatorComponent, EntInsertedIntoContainerMessage>(OnCellChanged);
        SubscribeLocalEvent<VgDefibrillatorComponent, EntRemovedFromContainerMessage>(OnCellChanged);
        SubscribeLocalEvent<VgDefibRechargerComponent, EntInsertedIntoContainerMessage>(OnRechargerChanged);
        SubscribeLocalEvent<VgDefibRechargerComponent, EntRemovedFromContainerMessage>(OnRechargerChanged);
    }

    private void OnMapInit(Entity<VgDefibrillatorComponent> ent, ref MapInitEvent args)
    {
        UpdateIcon(ent);
    }

    private void OnCellChanged<T>(Entity<VgDefibrillatorComponent> ent, ref T args)
    {
        if (ent.Comp.CellCost != null)
            UpdateIcon(ent);
    }

    #region Defibrillator

    /// <summary>
    ///     vg13 update_icon(): paddles in or out, and the charge as full, half, low or empty.
    /// </summary>
    public void UpdateIcon(Entity<VgDefibrillatorComponent> ent)
    {
        if (ent.Comp.CellCost != null)
        {
            // vg13 improvised update_icon(): wired up or not.
            _appearance.SetData(ent, VgDefibVisuals.State, _cells.HasBattery(ent.Owner) ? "defib_impro_ready" : "defib_impro");
            _appearance.SetData(ent, VgDefibVisuals.Emagged, false);
            return;
        }

        var state = ent.Comp.StatePrefix + (ent.Comp.Ready ? "paddleout" : "paddlein");
        var fraction = ent.Comp.MaxCharges > 0 ? (float) ent.Comp.Charges / ent.Comp.MaxCharges : 0;
        state += fraction switch
        {
            >= 0.7f => "_full",
            >= 0.4f and <= 0.6f => "_half",
            >= 0.01f and <= 0.3f => "_low",
            _ => "_empty",
        };

        _appearance.SetData(ent, VgDefibVisuals.State, state);
        _appearance.SetData(ent, VgDefibVisuals.Emagged, ent.Comp.Emagged);
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 attack_self(): the paddles in or out, unless a clown shorts it.
    /// </summary>
    protected override void AttackSelf(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
        if (ent.Comp.CellCost != null)
        {
            RemoveCell(ent, user);
            return;
        }

        if (ent.Comp.Charges <= 0 && !ent.Comp.Ready)
        {
            Chat(user, Loc.GetString("vg-defib-out-of-charges", ("defib", Name(ent))));
            return;
        }

        if (Clumsy(user) && _random.Prob(0.5f) && ent.Comp.Charges > 0)
        {
            Chat(user, Loc.GetString("vg-defib-short", ("tool", ToolOf(ent))));
            Spark(ent);
            _audio.PlayPvs(ent.Comp.ShockSound, ent);
            _status.Knockdown(user, 5);
            _status.Stun(user, 5);
            if (HasComp<VgBodyComponent>(user))
                Burn(user, 20, _body.RandomZone(user, null));
            ent.Comp.Charges--;
            UpdateIcon(ent);
            return;
        }

        ent.Comp.Ready = !ent.Comp.Ready;
        Chat(user, Loc.GetString(ent.Comp.Ready ? "vg-defib-on" : "vg-defib-off", ("defib", Name(ent)), ("tool", ToolOf(ent))));
        _audio.PlayPvs(ent.Comp.ToggleSound, ent);
        UpdateIcon(ent);
    }

    protected override void ToggleEmag(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
        ent.Comp.Emagged = !ent.Comp.Emagged;
        Chat(user, Loc.GetString(ent.Comp.Emagged ? "vg-defib-emag" : "vg-defib-unemag", ("defib", Name(ent))));
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 attack().
    /// </summary>
    protected override void Attack(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        if (ent.Comp.CellCost is { } cost)
        {
            ImprovisedAttack(ent, user, target, cost);
            return;
        }

        if (!HasComp<VgBodyComponent>(target))
        {
            Chat(user, Loc.GetString("vg-defib-cant", ("target", Who(target)), ("tool", ToolOf(ent))));
        }
        else if (ent.Comp.Charges <= 0)
        {
            Chat(user, Loc.GetString("vg-defib-out-of-charges", ("defib", Name(ent))));
        }
        else if (!ent.Comp.Ready)
        {
            Chat(user, Loc.GetString("vg-defib-take-out", ("tool", ToolOf(ent))));
        }
        else if (!_mobState.IsDead(target))
        {
            if (ent.Comp.Emagged)
                ShockAttack(ent, user, target);
            else
                Chat(user, Loc.GetString("vg-defib-vital-signs", ("defib", Name(ent))));
        }
        else
        {
            AttemptDefib(ent, user, target);
        }
    }

    /// <summary>
    ///     vg13 shockAttack(): an emagged defibrillator on the living, through electrocute_act().
    /// </summary>
    public void ShockAttack(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        var damage = _random.Next(30, 61);
        if (!Electrocute(ent, target, damage))
            return;

        if (TryComp<VgBodyComponent>(target, out var body) && body.Organs.TryGetValue(VgOrgans.Heart, out var heart))
            _body.TakeOrganDamage((target, body), heart, _random.Next(5, 61), silent: true);

        _vgBody.AudibleScream(target);
        _audio.PlayPvs(ent.Comp.ShockSound, ent);
        ent.Comp.Charges--;
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 carbon electrocute_act() on the chest with the default 20 seconds of incapacitation (10 Life() ticks).
    ///     Clothing's siemens coefficients aren't ported; the full shock lands.
    /// </summary>
    private bool Electrocute(EntityUid source, EntityUid target, float damage)
    {
        if (damage <= 0)
            return false;

        const int ticks = 10;
        Burn(target, damage, VgLimbs.Chest);
        _status.Jitter(target, ticks * 2);
        _status.Stun(target, ticks);
        _status.Knockdown(target, ticks);

        _vgPopup.Visible(target,
            VgHtml.ToMarkup(Loc.GetString("vg-defib-shocked", ("target", Who(target)), ("source", Name(source)))),
            VgHtml.ToMarkup(Loc.GetString("vg-defib-shocked-self")),
            null);
        return true;
    }

    /// <summary>
    ///     vg13 attemptDefib(), up to the do_after.
    /// </summary>
    private void AttemptDefib(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        _vgPopup.Visible(user,
            VgHtml.ToMarkup(Loc.GetString("vg-defib-setting-up", ("user", Who(user)), ("tool", ToolOf(ent)), ("target", Who(target)))),
            VgHtml.ToMarkup(Loc.GetString("vg-defib-setting-up-self", ("tool", ToolOf(ent)), ("target", Who(target)))),
            null);

        // The ghost is told someone's about to try, if the body could take them back.
        if (_minds.TryGetMind(target, out _, out var mind) && !HasComp<ActorComponent>(target) &&
            TryComp<VgBodyComponent>(target, out var body) && body.Organs.ContainsKey(VgOrgans.Heart) && HasHead(body) &&
            body.Organs.ContainsKey(VgOrgans.Brain) && !HasComp<UnrevivableComponent>(target) &&
            _sleeper.Health(target) + Oxygen(target) > MinHealth)
        {
            GhostReenterAlert(mind);
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgDefibDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    /// <summary>
    ///     The shock at the end of the do_after, for tests and callers that already waited.
    /// </summary>
    public void Defibrillate(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        FinishDefib(ent, user, target);
    }

    /// <summary>
    ///     vg13 attemptDefib() after the do_after: the shock, then whatever stops the revival, then the revival.
    /// </summary>
    protected override void FinishDefib(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        if (ent.Comp.CellCost is { } cost)
        {
            // vg13 improvised attack(): if attemptDefib() went through, the cell pays and the user and patient get shocked.
            if (!_cells.TryGetBatteryFromSlot(ent.Owner, out var cell) || !_battery.TryUseCharge(cell.Value.AsNullable(), cost))
                return;

            DefibShock(ent, user, target);
            ShockUser(ent, user);
            Burn(target, 5, _body.RandomZone(target, null));
            UpdateIcon(ent);
            return;
        }

        if (ent.Comp.Charges <= 0)
            return;

        ent.Comp.Charges--;
        DefibShock(ent, user, target);
    }

    /// <summary>vg13 attemptDefib() after the do_after: the shock, then whatever stops the revival, then the revival.</summary>
    private void DefibShock(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
        Spark(ent);
        _audio.PlayPvs(ent.Comp.ShockSound, ent);
        UpdateIcon(ent);
        Chat(user, Loc.GetString("vg-defib-shock", ("target", Who(target)), ("tool", ToolOf(ent))));

        if (!TryComp<VgBodyComponent>(target, out var body) || !body.Organs.ContainsKey(VgOrgans.Heart))
        {
            Fail(target, ent, "vg-defib-fail-heart");
            Burn(target, _random.Next(1, 6), VgLimbs.Chest);
            return;
        }

        if (!HasHead(body))
        {
            Fail(target, ent, "vg-defib-fail-head");
            return;
        }

        // vg13 M_HUSK and M_NOCLONE: a husk is both.
        if (body.Husk)
        {
            Fail(target, ent, "vg-defib-fail-husk");
            return;
        }

        if (!body.Organs.ContainsKey(VgOrgans.Brain))
        {
            Fail(target, ent, "vg-defib-fail-brain");
            return;
        }

        // vg13 suiciding; SS14 marks bodies that can't come back.
        if (HasComp<UnrevivableComponent>(target) ||
            _minds.TryGetMind(target, out var suicideMind, out _) && HasComp<Content.Shared._VG.Cloning.VgSuicidedComponent>(suicideMind))
        {
            Fail(target, ent, "vg-defib-fail-suicide");
            return;
        }

        if (!ent.Comp.IgnoresClothes && Clothed(target))
        {
            Fail(target, ent, "vg-defib-fail-clothes");
            Burn(target, _random.Next(1, 6), VgLimbs.Chest);
            return;
        }

        // Bodies with a player in them only: the ghost is called back.
        if (_minds.TryGetMind(target, out _, out var mind) && !HasComp<ActorComponent>(target))
        {
            Fail(target, ent, GhostReenterAlert(mind) ? "vg-defib-fail-weak" : "vg-defib-fail-brainwaves");
            return;
        }

        var heal = new DamageSpecifier();
        heal.DamageDict["Oxygen"] = -Oxygen(target);
        _damageable.TryChangeDamage(target, heal, true, false);
        _vgPopup.Visible(target, VgHtml.ToMarkup(Loc.GetString("vg-defib-convulses", ("target", Who(target)))), null, null);

        if (_sleeper.Health(target) > MinHealth)
        {
            Revive(target);
            _vgPopup.Visible(target, VgHtml.ToMarkup(Loc.GetString(ent.Comp.SuccessOverride ?? "vg-defib-success", ("defib", Name(ent)))), null, null);
            _status.Blur(target, 10);
            _status.Paralyse(target, 10);
            Chat(target, Loc.GetString("vg-defib-spark"));
        }
        else
        {
            Fail(target, ent, "vg-defib-fail-condition");
        }
    }

    /// <summary>
    ///     vg13 resurrect() and <c>stat = UNCONSCIOUS</c>: SS14's mob state goes to whatever the damage says.
    /// </summary>
    private void Revive(EntityUid target)
    {
        var total = _damageable.GetTotalDamage(target);
        var state = _thresholds.TryGetThresholdForState(target, MobState.Critical, out var crit) && total >= crit
            ? MobState.Critical
            : MobState.Alive;
        _mobState.ChangeMobState(target, state);
    }

    /// <summary>
    ///     vg13 ghost_reenter_alert(): a ghost that could go back is asked to.
    /// </summary>
    private bool GhostReenterAlert(MindComponent mind)
    {
        if (mind.VisitingEntity is not { } ghost || !TryComp<GhostComponent>(ghost, out var ghostComp) ||
            !ghostComp.CanReturnToBody || !_player.TryGetSessionById(mind.UserId, out var session))
        {
            return false;
        }

        _eui.OpenEui(new ReturnToBodyEui(mind, _minds, _player), session);
        return true;
    }

    /// <summary>
    ///     vg13: armor over the upper torso blocks the paddles 95% of the time, a jumpsuit over it 50%.
    /// </summary>
    private bool Clothed(EntityUid target)
    {
        if (_inventory.TryGetSlotEntity(target, "outerClothing", out var suit) && IsArmor(suit.Value) &&
            CoversUpperTorso(suit.Value, false) && _random.Prob(0.95f))
        {
            return true;
        }

        return _inventory.TryGetSlotEntity(target, "jumpsuit", out var uniform) && CoversUpperTorso(uniform.Value, true) &&
               _random.Prob(0.5f);
    }

    /// <summary>
    ///     vg13 /obj/item/clothing/suit/armor: SS14's armor suits and vests.
    /// </summary>
    private bool IsArmor(EntityUid item)
    {
        if (MetaData(item).EntityPrototype is not { } proto)
            return false;

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(proto, true))
        {
            if (parent.ID.StartsWith("ClothingOuterArmor") || parent.ID.StartsWith("ClothingOuterVest"))
                return true;
        }

        return false;
    }

    private bool CoversUpperTorso(EntityUid item, bool fallback)
    {
        if (_clothing.Get(item) is not { Coverage.Count: > 0 } clothing)
            return fallback;

        foreach (var part in clothing.Coverage)
        {
            if ((part & VgBodyParts.UpperTorso) != 0)
                return true;
        }

        return false;
    }

    private static bool HasHead(VgBodyComponent body)
    {
        return body.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting;
    }

    private string ToolOf(Entity<VgDefibrillatorComponent> ent)
    {
        return Loc.GetString(ent.Comp.Tool);
    }

    /// <summary>vg13 improvised attack(): a cell with enough in it, then the same nine-second set-up.</summary>
    private void ImprovisedAttack(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target, float cost)
    {
        if (!HasComp<VgBodyComponent>(target))
        {
            Chat(user, Loc.GetString("vg-defib-cant", ("target", Who(target)), ("tool", ToolOf(ent))));
            return;
        }

        if (!_cells.TryGetBatteryFromSlot(ent.Owner, out var cell))
        {
            Chat(user, Loc.GetString("vg-defib-no-cell", ("defib", Name(ent))));
            return;
        }

        if (_battery.GetCharge(cell.Value.AsNullable()) < cost)
        {
            Chat(user, Loc.GetString("vg-defib-fizzles", ("defib", Name(ent))));
            return;
        }

        // vg13 defibrillating: one at a time, which the do-after's duplicate check already does.
        Spark(ent);
        AttemptDefib(ent, user, target);
    }

    /// <summary>
    ///     vg13 electrocute_mob(user, power_supply): the cube root of the cell's charge (in vg13 units) times 1 to
    ///     1.25; insulated gloves stop it.
    /// </summary>
    private void ShockUser(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
        if (!_cells.TryGetBatteryFromSlot(ent.Owner, out var cell))
            return;

        if (_inventory.TryGetSlotEntity(user, "gloves", out var gloves) &&
            CompOrNull<InsulatedComponent>(gloves)?.Coefficient == 0)
        {
            return;
        }

        var charge = _battery.GetCharge(cell.Value.AsNullable()) / 0.72f;
        if (charge <= 0)
            return;

        Electrocute(ent, user, MathF.Round(MathF.Cbrt(charge) * _random.NextFloat(1f, 1.25f)));
    }

    /// <summary>
    ///     vg13 improvised attack_self()/remove_cell(): pulling the wires off the cell, with a one in two chance of
    ///     touching one.
    /// </summary>
    private void RemoveCell(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
        if (!_itemSlots.TryGetSlot(ent.Owner, "cell_slot", out var slot) || slot.Item == null)
            return;

        if (_random.Prob(0.5f))
        {
            Chat(user, Loc.GetString("vg-defib-touch-wire"));
            ShockUser(ent, user);
            return;
        }

        _itemSlots.TryEjectToHands(ent, slot, user);
        Chat(user, Loc.GetString("vg-defib-remove-cell"));
        UpdateIcon(ent);
    }

    private float Oxygen(EntityUid uid)
    {
        return _damageable.GetAllDamage(uid).DamageDict.GetValueOrDefault("Oxygen").Float();
    }

    private void Fail(EntityUid target, EntityUid defib, string key)
    {
        if (CompOrNull<VgDefibrillatorComponent>(defib)?.FailOverride is { } fail)
            key = fail;
        _vgPopup.Visible(target, VgHtml.ToMarkup(Loc.GetString(key, ("defib", Name(defib)))), null, null);
    }

    private void Burn(EntityUid target, float amount, string zone)
    {
        var burn = new DamageSpecifier();
        burn.DamageDict["Burn"] = amount;
        _damageable.TryChangeDamage(target, burn.WithVgZone(zone), true, false);
    }

    private void Spark(EntityUid uid)
    {
        Spawn(Sparks, Transform(uid).Coordinates);
    }

    private bool Clumsy(EntityUid user)
    {
        return _statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user);
    }

    #endregion

    #region Recharger

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        // vg13 advanced process(): a charge back every 20 seconds.
        var defibs = EntityQueryEnumerator<VgDefibrillatorComponent>();
        while (defibs.MoveNext(out var defibUid, out var defib))
        {
            if (defib.RechargeInterval is not { } interval || defib.Charges >= defib.MaxCharges)
                continue;

            if (defib.NextRecharge == TimeSpan.Zero)
                defib.NextRecharge = now + interval;
            if (now < defib.NextRecharge)
                continue;

            defib.NextRecharge = now + interval;
            defib.Charges++;
            UpdateIcon((defibUid, defib));
        }

        var query = EntityQueryEnumerator<VgDefibRechargerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;

            comp.NextProcess = now + comp.ProcessInterval;
            ProcessRecharger((uid, comp));
        }
    }

    /// <summary>
    ///     vg13 wallcharger process(): a charge every machine tick, then a beep when it's full.
    /// </summary>
    private void ProcessRecharger(Entity<VgDefibRechargerComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner) || !Transform(ent).Anchored)
            return;

        if (Charging(ent) is not { } item || !TryComp<VgDefibrillatorComponent>(item, out var defib))
            return;

        if (defib.Charges < defib.MaxCharges)
        {
            defib.Charges++;
            UpdateIcon((item, defib));
            _appearance.SetData(ent, VgDefibRechargerVisuals.State, 1);
        }
        else
        {
            _appearance.SetData(ent, VgDefibRechargerVisuals.State, 2);
            if (!ent.Comp.HasBeeped)
            {
                _audio.PlayPvs(ent.Comp.FinishSound, ent);
                ent.Comp.HasBeeped = true;
            }
        }
    }

    private void OnRechargerChanged(Entity<VgDefibRechargerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        _appearance.SetData(ent, VgDefibRechargerVisuals.State, Charging(ent) != null ? 1 : 0);
    }

    private void OnRechargerChanged(Entity<VgDefibRechargerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        _appearance.SetData(ent, VgDefibRechargerVisuals.State, 0);
    }

    /// <summary>
    ///     vg13 wallcharger attackby().
    /// </summary>
    protected override void RechargerInsert(Entity<VgDefibRechargerComponent> ent, EntityUid user, EntityUid used)
    {
        if (!TryComp<VgDefibrillatorComponent>(used, out var defib))
        {
            Chat(user, Loc.GetString("vg-defib-recharger-not-defib", ("item", Name(used))));
            return;
        }

        if (!_power.IsPowered(ent.Owner))
        {
            Chat(user, Loc.GetString("vg-defib-recharger-no-power", ("recharger", Name(ent))));
            return;
        }

        if (Charging(ent) is { } charging)
        {
            Chat(user, Loc.GetString("vg-defib-recharger-occupied", ("item", Name(charging))));
            return;
        }

        if (defib.Ready)
        {
            Chat(user, Loc.GetString("vg-defib-recharger-paddles", ("item", Name(used))));
            return;
        }

        if (_hands.TryDrop(user, used) && Containers.Insert(used, RechargerSlot(ent)))
            ent.Comp.HasBeeped = false;
    }

    protected override void RechargerTake(Entity<VgDefibRechargerComponent> ent, EntityUid user)
    {
        if (Charging(ent) is not { } item)
            return;

        Containers.Remove(item, RechargerSlot(ent));
        _hands.PickupOrDrop(user, item);
    }

    #endregion

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }

    private new string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }
}
