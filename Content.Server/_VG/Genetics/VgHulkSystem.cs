using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Life;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Chat;
using Content.Shared.Climbing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Tag;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13's hulk gene (vg_powers.dm): Hulk Out gives M_HULK for 30 seconds, every minute at most; it ends early at
///     25 health or less, leaving you weak on the floor. A hulk shouts (say.dm treat_speech()) and smashes walls, windows
///     and tables with a bare hand (their attack_hand()).
/// </summary>
public sealed class VgHulkSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    /// <summary>vg13 HULK_DURATION.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(30);

    /// <summary>vg13: hulking ends at this much health or less.</summary>
    public const float WeakHealth = 25;

    /// <summary>vg13 user.delayNextAttack(8) after a smash.</summary>
    private static readonly TimeSpan SmashDelay = TimeSpan.FromSeconds(0.8);

    private static readonly SoundSpecifier HeavySmash = new SoundPathSpecifier("/Audio/_VG/weapons/heavysmash.ogg");
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";
    private static readonly ProtoId<VgGenePrototype> HulkGene = "VgGeneHulk";

    private static readonly string[] Roars =
    {
        ";RAAAAAAAARGH!", ";HNNNNNNNNNGGGGGGH!", ";GWAAAAAAAARRRHHH!", "NNNNNNNNGGGGGGGGHH!", ";AAAAAAARRRGH!",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDnaComponent, VgHulkActionEvent>(OnHulkOut);
        SubscribeLocalEvent<VgDnaComponent, VgHulkSmashEvent>(OnSmash);
        SubscribeLocalEvent<VgHulkingComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<VgHulkingComponent, VgGenesChangedEvent>(OnGenesChanged);
    }

    public float Health(EntityUid uid) => 100 - _damageable.GetTotalDamage(uid).Float();

    private void OnHulkOut(Entity<VgDnaComponent> ent, ref VgHulkActionEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.Mutations.Contains(VgMutations.Hulk))
        {
            _vgPopup.Self(ent, Loc.GetString("vg-hulk-already"), null);
            return;
        }

        // vg13: not while inside someone.
        if (_container.TryGetContainingContainer(ent.Owner, out var container) && HasComp<VgDnaComponent>(container.Owner))
        {
            _vgPopup.Self(ent, Loc.GetString("vg-hulk-cant"), null);
            return;
        }

        args.Handled = true;
        StartHulk(ent, Duration);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent):user} has hulked out!");
    }

    /// <summary>Gives M_HULK for <paramref name="duration"/>, as the hulk gene's spell does.</summary>
    public void StartHulk(Entity<VgDnaComponent> ent, TimeSpan duration)
    {
        var hulking = EnsureComp<VgHulkingComponent>(ent);
        hulking.Until = _timing.CurTime + duration;
        ent.Comp.Mutations.Add(VgMutations.Hulk);
        Dirty(ent);
        _genetics.UpdateAppearance(ent);
    }

    /// <summary>vg13 hulk OnMobLife(): out of time, or too hurt to keep it up.</summary>
    private void OnLifeTick(Entity<VgHulkingComponent> ent, ref VgLifeTickEvent args)
    {
        if (_timing.CurTime < ent.Comp.Until && Health(ent) > WeakHealth)
            return;

        EndHulk(ent);
        _vgPopup.Self(ent, Loc.GetString("vg-hulk-weak"), null, Content.Shared.Popups.PopupType.MediumCaution);
        _status.Knockdown(ent, 3);
        _status.Stun(ent, 3);
        _chat.TrySendInGameICMessage(ent, Loc.GetString("vg-hulk-collapse"), InGameICChatType.Emote, ChatTransmitRange.Normal,
            ignoreActionBlocker: true);
    }

    /// <summary>vg13 hulk deactivate(): losing the gene ends it.</summary>
    private void OnGenesChanged(Entity<VgHulkingComponent> ent, ref VgGenesChangedEvent args)
    {
        if (!_genetics.HasGene(ent, HulkGene))
            EndHulk(ent);
    }

    private void EndHulk(EntityUid uid)
    {
        RemComp<VgHulkingComponent>(uid);
        if (TryComp<VgDnaComponent>(uid, out var dna) && dna.Mutations.Remove(VgMutations.Hulk))
        {
            Dirty(uid, dna);
            _genetics.UpdateAppearance((uid, dna));
        }
    }

    private void OnSmash(Entity<VgDnaComponent> ent, ref VgHulkSmashEvent args)
    {
        var target = args.Target;
        // SS14 walls have no tag of their own; they all replace each other when placed.
        if (TryComp<PlacementReplacementComponent>(target, out var placement) && placement.Key == "walls")
        {
            args.Handled = true;
            SmashWall(ent, target);
        }
        else if (_tags.HasTag(target, WindowTag))
        {
            args.Handled = true;
            Roar(ent);
            _vgPopup.Visible(ent, null, Loc.GetString("vg-hulk-smash-window", ("user", ent.Owner), ("target", target)), null);
            _damageable.TryChangeDamage(target, new DamageSpecifier(_prototypes.Index(Structural), 25), origin: ent);
        }
        else if (HasComp<BonkableComponent>(target))
        {
            // Tables.
            args.Handled = true;
            _vgPopup.Visible(ent, null, Loc.GetString("vg-hulk-smash-table", ("user", ent.Owner), ("target", target)), null);
            Roar(ent);
            Destroy(target, ent);
        }

        if (!args.Handled)
            return;

        _combat.DelayNextAttack(ent, SmashDelay);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):user} hulk-smashed {ToPrettyString(target):target}");
    }

    /// <summary>vg13 wall attack_hand(): smashes through with a chance of 100 - hardness.</summary>
    private void SmashWall(EntityUid user, EntityUid wall)
    {
        _audio.PlayPvs(HeavySmash, wall);
        if (!_random.Prob((100 - Hardness(wall)) / 100f))
        {
            _vgPopup.Visible(user, null, Loc.GetString("vg-hulk-punch-wall", ("user", user), ("target", wall)), null);
            return;
        }

        _vgPopup.Visible(user, null, Loc.GetString("vg-hulk-smash-wall", ("user", user), ("target", wall)), null);
        Roar(user);
        Destroy(wall, user);
    }

    /// <summary>vg13 wall hardness: 60, reinforced 90, wood 0, shuttle and invulnerable walls 100.</summary>
    public static int Hardness(string? prototype)
    {
        if (prototype == null)
            return 60;
        if (prototype.Contains("Shuttle") || prototype.Contains("Invulnerable") || prototype.Contains("Plastitanium") ||
            prototype.Contains("Necropolis"))
            return 100;
        if (prototype.Contains("Reinforced"))
            return 90;
        if (prototype.Contains("Wood"))
            return 0;
        return 60;
    }

    private int Hardness(EntityUid wall) => Hardness(MetaData(wall).EntityPrototype?.ID);

    /// <summary>Breaks it the way enough damage would, leaving what it leaves.</summary>
    public void Destroy(EntityUid target, EntityUid user)
    {
        _damageable.TryChangeDamage(target, new DamageSpecifier(_prototypes.Index(Structural), 10000), ignoreResistances: true,
            origin: user);
    }

    private void Roar(EntityUid user)
    {
        _chat.TrySendInGameICMessage(user, _random.Pick(Roars), InGameICChatType.Speak, false, ignoreActionBlocker: true);
    }
}

/// <summary>Someone hulking from the hulk gene's spell, until <see cref="Until"/>.</summary>
[RegisterComponent]
public sealed partial class VgHulkingComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
