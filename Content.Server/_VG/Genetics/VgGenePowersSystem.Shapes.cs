using Content.Server.Polymorph.Systems;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Species;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Gibbing;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13 melt, polymorph, morph and charge: the genetic powers that change your body or throw it around.
/// </summary>
public sealed partial class VgGenePowersSystem
{
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgHulkSystem _hulk = default!;

    private static readonly SoundSpecifier ChargeAction = new SoundPathSpecifier("/Audio/_VG/Effects/chargeaction.ogg");
    private static readonly SoundSpecifier ChargeImpact = new SoundPathSpecifier("/Audio/_VG/weapons/chargeimpact.ogg");
    private static readonly ProtoId<VgSpeciesPrototype> Skellington = "Skellington";
    private static readonly EntProtoId Skeleton = "MobSkeletonPerson";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    /// <summary>vg13 /spell/targeted/charge range.</summary>
    private const int ChargeSteps = 4;

    /// <summary>vg13 throw_at(landing, range, 2): two tiles a decisecond.</summary>
    private static readonly TimeSpan ChargeStep = TimeSpan.FromSeconds(0.05);

    private void InitializeShapes()
    {
        SubscribeLocalEvent<VgDnaComponent, VgMeltActionEvent>(OnMelt);
        SubscribeLocalEvent<VgDnaComponent, VgPolymorphActionEvent>(OnPolymorph);
        SubscribeLocalEvent<VgDnaComponent, VgMorphActionEvent>(OnMorph);
        SubscribeLocalEvent<VgDnaComponent, VgChargeActionEvent>(OnCharge);
        Subs.BuiEvents<VgDnaComponent>(HumanoidMarkingModifierKey.Key, subs => subs.Event<BoundUIClosedEvent>(OnMorphClosed));
    }

    #region Melt

    /// <summary>vg13 melt cast(): a human's flesh melts off, leaving a skeleton; anything else melts into viscera.</summary>
    private void OnMelt(Entity<VgDnaComponent> ent, ref VgMeltActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!HasComp<HumanoidProfileComponent>(ent))
        {
            _popup.Visible(ent, Loc.GetString("vg-gene-power-melt-gib", ("user", ent.Owner)), null, null, PopupType.LargeCaution);
            _adminLog.Add(LogType.Gib, LogImpact.High, $"{ToPrettyString(ent):user} melted into viscera");
            _gibbing.Gib(ent);
            return;
        }

        if (TryComp<VgSpeciesComponent>(ent, out var species) && species.Species == Skellington)
        {
            _popup.Self(ent, Loc.GetString("vg-gene-power-melt-no-flesh"), null);
            return;
        }

        _popup.Visible(ent, Loc.GetString("vg-gene-power-melt", ("user", ent.Owner)), null, null, PopupType.LargeCaution);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent):user} melted their flesh off");

        // vg13 set_species("Skellington", transfer_damage = TRUE) and drop_all().
        var config = new PolymorphConfiguration
        {
            Entity = Skeleton,
            Forced = true,
            TransferDamage = true,
            TransferName = true,
            Inventory = PolymorphInventoryChange.Drop,
            RevertOnCrit = false,
            RevertOnDeath = false,
            RevertOnDelete = false,
            AllowRepeatedMorphs = true,
            PolymorphPopup = null,
        };

        if (_polymorph.PolymorphEntity(ent, config) is not { } skeleton || !TryComp<VgDnaComponent>(skeleton, out var newDna))
            return;

        // The same person: the same DNA.
        newDna.UI = new(ent.Comp.UI);
        newDna.SE = new(ent.Comp.SE);
        newDna.UniqueEnzymes = ent.Comp.UniqueEnzymes;
        newDna.RealName = ent.Comp.RealName;
        newDna.BloodType = ent.Comp.BloodType;
        newDna.Ready = true;
        Dirty(skeleton, newDna);
        _genetics.DomutCheck((skeleton, newDna), forced: true);
    }

    #endregion

    #region Polymorph and morph

    /// <summary>vg13 polymorph cast(): a second of contortion, then their look and their name.</summary>
    private void OnPolymorph(Entity<VgDnaComponent> ent, ref VgPolymorphActionEvent args)
    {
        if (args.Handled || !TryComp<VgDnaComponent>(args.Target, out var targetDna) || !HasComp<HumanoidProfileComponent>(args.Target))
            return;

        args.Handled = true;
        var target = args.Target;
        _popup.Visible(ent, Loc.GetString("vg-gene-power-polymorph", ("user", ent.Owner)), null, null);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):user} polymorphed into {ToPrettyString(target):target}");

        Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1), () =>
        {
            if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(target) || !TryComp<VgDnaComponent>(target, out var dna))
                return;

            Polymorph(ent, (target, dna));
        });
    }

    /// <summary>vg13: UpdateAppearance(target.dna.UI), then their real name and name.</summary>
    public void Polymorph(Entity<VgDnaComponent> ent, Entity<VgDnaComponent> target)
    {
        ent.Comp.UI = new(target.Comp.UI);
        ent.Comp.RealName = target.Comp.RealName;
        Dirty(ent);
        _genetics.UpdateAppearance(ent);
        _meta.SetEntityName(ent, Name(target));
    }

    /// <summary>vg13 morph(): pick a new look. SS14's marking window stands in for vg13's chain of pickers.</summary>
    private void OnMorph(Entity<VgDnaComponent> ent, ref VgMorphActionEvent args)
    {
        if (args.Handled || !_ui.HasUi(ent.Owner, HumanoidMarkingModifierKey.Key))
            return;

        args.Handled = true;
        _ui.OpenUi(ent.Owner, HumanoidMarkingModifierKey.Key, ent.Owner);
    }

    /// <summary>vg13 morph(): update_dna_from_appearance(), and everyone sees it.</summary>
    private void OnMorphClosed(Entity<VgDnaComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.Actor != ent.Owner || !_genetics.HasMutation(ent, VgMutations.Morph))
            return;

        _genetics.UpdateDnaFromAppearance(ent);
        _popup.Visible(ent, Loc.GetString("vg-gene-power-morph", ("user", ent.Owner)), Loc.GetString("vg-gene-power-morph-self"), null);
    }

    #endregion

    #region Charge

    /// <summary>vg13 charge cast(): face the click and sprint four tiles.</summary>
    private void OnCharge(Entity<VgDnaComponent> ent, ref VgChargeActionEvent args)
    {
        if (args.Handled || HasComp<VgChargingComponent>(ent) || HasComp<VgLeapingComponent>(ent))
            return;

        var from = _transform.GetWorldPosition(ent);
        var to = _transform.ToMapCoordinates(args.Target).Position;
        if ((to - from).LengthSquared() < 0.01f)
            return;

        args.Handled = true;
        var dir = (to - from).ToWorldAngle().GetCardinalDir();
        _transform.SetLocalRotation(ent, dir.ToAngle());
        _audio.PlayPvs(ChargeAction, ent, AudioParams.Default.WithVolume(4));

        var charge = EnsureComp<VgChargingComponent>(ent);
        charge.Direction = dir;
        charge.StepsLeft = ChargeSteps;
        charge.NextStep = _timing.CurTime;
    }

    private void UpdateCharges(TimeSpan now)
    {
        var query = EntityQueryEnumerator<VgChargingComponent>();
        while (query.MoveNext(out var uid, out var charge))
        {
            if (charge.NextStep > now)
                continue;

            if (charge.StepsLeft <= 0)
            {
                RemCompDeferred<VgChargingComponent>(uid);
                continue;
            }

            charge.StepsLeft--;
            charge.NextStep = now + ChargeStep;
            if (_tiles.Step(uid, charge.Direction, ChargeStep))
                continue;

            // vg13 to_bump() while charging: break through, or stop.
            if (!Bump(uid, charge.Direction))
                RemCompDeferred<VgChargingComponent>(uid);
        }
    }

    /// <summary>vg13 charge to_bump(): what's in the way breaks, or is knocked down. Returns whether the charge goes on.</summary>
    private bool Bump(EntityUid user, Direction dir)
    {
        var next = Transform(user).Coordinates.Offset(dir.ToVec());
        var breakthrough = false;
        foreach (var other in _lookup.GetEntitiesInRange(next, 0.45f, LookupFlags.Uncontained))
        {
            if (other == user || Deleted(other))
                continue;

            if (_tags.HasTag(other, WindowTag) || HasComp<Content.Shared.Climbing.Components.BonkableComponent>(other))
            {
                // Windows, grilles, tables and racks on the tile all break.
                _hulk.Destroy(other, user);
                breakthrough = true;
            }
            else if (TryComp<PlacementReplacementComponent>(other, out var placement) && placement.Key == "walls")
            {
                if (VgHulkSystem.Hardness(MetaData(other).EntityPrototype?.ID) <= 60)
                {
                    _audio.PlayPvs(ChargeImpact, other);
                    _hulk.Destroy(other, user);
                    breakthrough = true;
                }
            }
            else if (HasComp<MobStateComponent>(other))
            {
                _damageable.TryChangeDamage(other, new DamageSpecifier(_prototypes.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Brute"), 5),
                    origin: user);
                if (VgMutations.Has(EntityManager, other, VgMutations.Hulk))
                    return false;

                _status.Stun(other, 2);
                _status.Knockdown(other, 2);
                _status.Stutter(other, 5);
                _audio.PlayPvs(ChargeImpact, user, AudioParams.Default.WithVolume(-2));
                breakthrough = true;
            }
        }

        return breakthrough;
    }

    #endregion
}

/// <summary>A vg13 genetic charge in progress.</summary>
[RegisterComponent]
public sealed partial class VgChargingComponent : Component
{
    [DataField]
    public Direction Direction;

    [DataField]
    public int StepsLeft;

    [DataField]
    public TimeSpan NextStep;
}
