using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Shared._VG.Breathing;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Life;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Preferences;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Radio.Components;
using Content.Shared.Speech.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Tag;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Preferences;

/// <summary>
///     vg13's character setup handicaps (new_player.dm, handle_disabilities.dm).
/// </summary>
public sealed partial class VgHandicapSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly EntProtoId Glasses = "ClothingEyesGlasses";
    private static readonly EntProtoId Muted = "TraitStatusEffectMuted";
    private static readonly ProtoId<DamageTypePrototype> Oxygen = "Asphyxiation";
    private static readonly ProtoId<TagPrototype> Meat = "Meat";
    private static readonly ProtoId<TagPrototype> Egg = "Egg";
    private const string Mucus = "mucus";
    private const string Albuterol = "albuterol";
    private static readonly string[] Dairy = { "Milk", "MilkGoat", "MilkSpoiled", "Cream", "Butter" };

    /// <summary>vg13 view(2): the machines and electronics that set off hypersensitivity.</summary>
    private const float ElectrosenseRange = 2f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgHandicapsComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<VgHandicapsComponent, IngestingEvent>(OnIngesting);
        SubscribeLocalEvent<VgHandicapsComponent, VgAsthmaMucusEvent>(OnMucus);
    }

    /// <summary>
    ///     Character setup's handicaps that aren't genes: obesity (vg13 gives M_FAT directly) and the glasses
    ///     nearsighted characters start with. The rest come from their DNA blocks (VgGeneticsSystem).
    /// </summary>
    public void Apply(EntityUid mob, VgDisability disabilities)
    {
        if ((disabilities & VgDisability.Obese) != 0)
            Add(mob, VgDisability.Obese);

        // vg13 pre_equip_disabilities(): glasses if the job gave nothing else for the eyes.
        if ((disabilities & VgDisability.NeedsGlasses) != 0 && !_inventory.TryGetSlotEntity(mob, "eyes", out _))
        {
            var glasses = Spawn(Glasses, Transform(mob).Coordinates);
            if (!_inventory.TryEquip(mob, glasses, "eyes", silent: true, force: true))
                QueueDel(glasses);
        }
    }

    /// <summary>vg13 disabilities |= / sdisabilities |=, with what each one does at once.</summary>
    public void Add(EntityUid mob, VgDisability disabilities)
    {
        if (disabilities == VgDisability.None)
            return;

        var comp = EnsureComp<VgHandicapsComponent>(mob);
        var added = disabilities & ~comp.Disabilities;
        comp.Disabilities |= disabilities;

        if ((added & (VgDisability.Blind | VgDisability.NeedsGlasses)) != 0)
            UpdateEyes(mob, comp);

        if ((added & VgDisability.Mute) != 0)
            _statusEffects.TrySetStatusEffectDuration(mob, Muted);

        // vg13: M_FAT and overeatduration = 600.
        if ((added & VgDisability.Obese) != 0 && TryComp<VgNutritionComponent>(mob, out var nutrition))
        {
            nutrition.Fat = true;
            nutrition.OverEatDuration = Math.Max(nutrition.OverEatDuration, 600);
            Dirty(mob, nutrition);
            _speed.RefreshMovementSpeedModifiers(mob);
        }
    }

    /// <summary>vg13 disabilities &amp;= ~: a gene turned off.</summary>
    public void Remove(EntityUid mob, VgDisability disabilities)
    {
        if (!TryComp<VgHandicapsComponent>(mob, out var comp))
            return;

        var removed = disabilities & comp.Disabilities;
        comp.Disabilities &= ~disabilities;

        if ((removed & (VgDisability.Blind | VgDisability.NeedsGlasses)) != 0)
            UpdateEyes(mob, comp);

        if ((removed & VgDisability.Mute) != 0)
            _statusEffects.TryRemoveStatusEffect(mob, Muted);
    }

    /// <summary>Blind is blind; nearsighted sees a blur without glasses.</summary>
    private void UpdateEyes(EntityUid mob, VgHandicapsComponent comp)
    {
        if (comp.Has(VgDisability.Blind))
        {
            var blind = EnsureComp<PermanentBlindnessComponent>(mob);
            blind.Blindness = 0;
            Dirty(mob, blind);
        }
        else if (comp.Has(VgDisability.NeedsGlasses))
        {
            var blindness = EnsureComp<PermanentBlindnessComponent>(mob);
            blindness.Blindness = 4;
            Dirty(mob, blindness);
        }
        else
        {
            RemComp<PermanentBlindnessComponent>(mob);
        }
    }

    /// <summary>
    ///     Whether a listener can hear what someone says. vg13's deaf don't hear speech, their own included.
    /// </summary>
    public bool Hears(ICommonSession session)
    {
        return session.AttachedEntity is not { } listener || !IsDeaf(listener);
    }

    public bool IsDeaf(EntityUid uid)
    {
        return TryComp<VgHandicapsComponent>(uid, out var comp) && comp.Has(VgDisability.Deaf);
    }

    private void OnLifeTick(Entity<VgHandicapsComponent> ent, ref VgLifeTickEvent args)
    {
        if (_mobState.IsDead(ent))
            return;

        var comp = ent.Comp;
        if (comp.Has(VgDisability.ElectromagneticHypersensitivity) && _random.Prob(0.3f) && NearElectronics(ent))
        {
            _popup.Self(ent, Loc.GetString("vg-handicap-electronics"), null, PopupType.MediumCaution);
            _status.Jitter(ent, 20);
            _status.Blur(ent, 10);
            if (_status.GetHalloss(ent) < 40)
                _status.AddHalloss(ent, 20);
        }

        // vg13 avoids stunlocks: nothing below while paralysed (paralysis > 1; sleeping doesn't count).
        if (_status.ParalysisTicks(ent) > 1)
            return;

        if (comp.Has(VgDisability.Asthma) && _random.Prob(0.002f))
            AsthmaAttack(ent);

        if (comp.Has(VgDisability.Seizures) && _random.Prob(0.01f))
            Seizure(ent);
    }

    public void Seizure(EntityUid uid)
    {
        _popup.Visible(uid,
            Loc.GetString("vg-handicap-seizure-others", ("target", uid)),
            Loc.GetString("vg-handicap-seizure-self"),
            null,
            PopupType.LargeCaution);
        _status.Paralyse(uid, 10);
        _status.Jitter(uid, 1000);
    }

    /// <summary>
    ///     vg13 asthma_attack(): mucus, unless the mob doesn't breathe or has albuterol in its blood.
    /// </summary>
    public void AsthmaAttack(EntityUid uid)
    {
        if (!HasComp<VgBreathingComponent>(uid) || !TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return;

        // vg13: not without the need to breathe (M_NO_BREATH).
        if (Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, uid, Content.Shared._VG.Genetics.VgMutations.NoBreath))
            return;

        if (_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood) &&
            blood.GetTotalPrototypeQuantity(Albuterol) > FixedPoint2.Zero)
        {
            return;
        }

        _popup.Visible(uid,
            Loc.GetString("vg-handicap-asthma-others", ("target", uid)),
            Loc.GetString("vg-handicap-asthma-self"),
            null,
            PopupType.MediumCaution);
        _bloodstream.TryAddToBloodstream((uid, bloodstream), new Solution(Mucus, 10));
    }

    private void OnMucus(Entity<VgHandicapsComponent> ent, ref VgAsthmaMucusEvent args)
    {
        if (!ent.Comp.Has(VgDisability.Asthma))
            return;

        _damageable.TryChangeDamage(ent.Owner, new DamageSpecifier(_prototypes.Index(Oxygen), 2), true, interruptsDoAfters: false);
        if (_random.Prob(0.3f))
            _chat.TryEmoteWithChat(ent, "Gasp", ignoreActionBlocker: true);
    }

    private void OnIngesting(Entity<VgHandicapsComponent> ent, ref IngestingEvent args)
    {
        var dairy = ContainsDairy(args.Food, args.Split);
        var animal = dairy || _tags.HasTag(args.Food, Meat) || _tags.HasTag(args.Food, Egg);

        if (ent.Comp.Has(VgDisability.Vegan) && animal)
            Reject(ent, args.Food, "vg-handicap-vegan");

        if (ent.Comp.Has(VgDisability.LactoseIntolerant) && dairy)
            Reject(ent, args.Food, "vg-handicap-lactose");
    }

    /// <summary>
    ///     vg13 FOOD_LACTOSE. SS14 food has no such flag, so it's milk in what was swallowed, or cheese.
    /// </summary>
    private bool ContainsDairy(EntityUid food, Solution split)
    {
        foreach (var reagent in split.Contents)
        {
            if (Dairy.Contains(reagent.Reagent.Prototype))
                return true;
        }

        return MetaData(food).EntityPrototype?.ID.Contains("Cheese") == true;
    }

    private void Reject(EntityUid uid, EntityUid food, string message)
    {
        _popup.Self(uid, Loc.GetString(message, ("food", food)), null, PopupType.MediumCaution);
        var vomit = new VgVomitEvent();
        RaiseLocalEvent(uid, ref vomit);
    }

    private bool NearElectronics(EntityUid uid)
    {
        foreach (var nearby in _lookup.GetEntitiesInRange(uid, ElectrosenseRange))
        {
            if (HasComp<ApcPowerReceiverComponent>(nearby) && Transform(nearby).Anchored)
                return true;

            if (HasComp<BatteryComponent>(nearby) || HasComp<RadioMicrophoneComponent>(nearby))
                return true;
        }

        return false;
    }
}
