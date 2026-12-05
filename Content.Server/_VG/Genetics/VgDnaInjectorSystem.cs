using Content.Shared._VG.Chat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13 /obj/item/weapon/dnainjector (five seconds to inject a DNA record, or one block of it) and the data disk's
///     write-protect tab.
/// </summary>
public sealed class VgDnaInjectorSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private NamingSystem _naming = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDnaInjectorComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgDnaInjectorComponent, VgDnaInjectDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<VgDnaScramblerComponent, AfterInteractEvent>(OnScramblerInteract);
        SubscribeLocalEvent<VgDnaScramblerComponent, VgDnaScrambleDoAfterEvent>(OnScrambleDoAfter);
        SubscribeLocalEvent<VgDataDiskComponent, UseInHandEvent>(OnDiskUse);
        SubscribeLocalEvent<VgDataDiskComponent, ExaminedEvent>(OnDiskExamined);
    }

    /// <summary>vg13 attack(): five seconds of trying to inject them.</summary>
    private void OnAfterInteract(Entity<VgDnaInjectorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<VgDnaComponent>(target) &&
            !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(target))
        {
            return;
        }

        args.Handled = true;
        var user = args.User;
        if (!HasComp<HandsComponent>(user))
        {
            Chat(user, Loc.GetString("vg-dna-injector-no-dexterity"));
            return;
        }

        _vgPopup.Visible(user, VgHtml.ToMarkup(Loc.GetString("vg-dna-injector-trying", ("user", Who(user)),
            ("target", Who(target)), ("injector", VgHtml.Escape(Name(ent))))), null, null);

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgDnaInjectDoAfterEvent(),
            ent, target, ent) { BreakOnMove = true, NeedHand = true, BreakOnDropItem = true });
    }

    private void OnDoAfter(Entity<VgDnaInjectorComponent> ent, ref VgDnaInjectDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        var user = args.User;
        _vgPopup.Visible(target, VgHtml.ToMarkup(Loc.GetString("vg-dna-injector-injected", ("target", Who(target)),
            ("injector", VgHtml.Escape(Name(ent))), ("user", Who(user)))), null, null);

        if (!TryComp<VgDnaComponent>(target, out var dna))
        {
            Chat(user, Loc.GetString("vg-dna-injector-didnt-work"));
            return;
        }

        Inject(ent, (target, dna));
    }

    /// <summary>
    ///     vg13 inject(): a little radiation, then the record (or block) written onto them. A used-up injector is gone.
    /// </summary>
    public void Inject(Entity<VgDnaInjectorComponent> ent, Entity<VgDnaComponent> target)
    {
        _radiation.Add(target.Owner, _random.Next(1, 11));

        if (Resolve(ent) is { } record && !TerminatingOrDeleted(target))
        {
            _genetics.ApplyRecord(target, record.Record, record.Block, ent.Comp.NoFail);
            ent.Comp.Uses--;
        }

        if (ent.Comp.Uses <= 0)
            QueueDel(ent);
    }

    /// <summary>
    ///     The record and block to inject. A premade injector (vg13 /nofail/hulkmut and the like) finds its gene's
    ///     block for this round and sets it to its value.
    /// </summary>
    private (VgDnaRecord Record, int Block)? Resolve(Entity<VgDnaInjectorComponent> ent)
    {
        if (ent.Comp.Gene is { } gene && ent.Comp.Record == null)
        {
            var block = _proto.TryIndex(gene, out var proto) ? _genetics.GetBlock(proto) : 0;
            if (block <= 0)
                return null;

            var se = new List<int>(new int[VgDna.SeLength]);
            se[block - 1] = ent.Comp.Value;
            ent.Comp.Record = new VgDnaRecord { Types = VgDnaBuffer.SE, SE = se };
            ent.Comp.Block = block;
        }

        return ent.Comp.Record is { } record ? (record, ent.Comp.Block) : null;
    }

    /// <summary>vg13 dnascrambler attack(): yourself at once, a human in three seconds.</summary>
    private void OnScramblerInteract(Entity<VgDnaScramblerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<HumanoidProfileComponent>(target) ||
            !HasComp<VgDnaComponent>(target))
        {
            return;
        }

        args.Handled = true;
        var user = args.User;
        if (target == user)
        {
            _vgPopup.Visible(user, VgHtml.ToMarkup(Loc.GetString("vg-dna-scrambler-self", ("user", Who(user)),
                ("scrambler", VgHtml.Escape(Name(ent))))), null, null);
            Scramble(ent, target, user);
            return;
        }

        _vgPopup.Visible(user, VgHtml.ToMarkup(Loc.GetString("vg-dna-injector-trying", ("user", Who(user)),
            ("target", Who(target)), ("injector", VgHtml.Escape(Name(ent))))), null, null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgDnaScrambleDoAfterEvent(),
            ent, target, ent) { BreakOnMove = true, NeedHand = true, BreakOnDropItem = true });
    }

    private void OnScrambleDoAfter(Entity<VgDnaScramblerComponent> ent, ref VgDnaScrambleDoAfterEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (args.Cancelled)
        {
            Chat(args.User, Loc.GetString("vg-dna-scrambler-fail", ("target", Who(target))));
            return;
        }

        _vgPopup.Visible(args.User, VgHtml.ToMarkup(Loc.GetString("vg-dna-scrambler-injects", ("user", Who(args.User)),
            ("target", Who(target)), ("scrambler", VgHtml.Escape(Name(ent))))), null, null);
        Scramble(ent, target, args.User);
    }

    /// <summary>
    ///     vg13 injected(): generate_name(), scramble(UI, 100%), and an empty syringe in the user's hand instead.
    /// </summary>
    public void Scramble(Entity<VgDnaScramblerComponent> ent, EntityUid target, EntityUid user)
    {
        if (!TryComp<VgDnaComponent>(target, out var dna))
            return;

        Entity<VgDnaComponent> mob = (target, dna);
        var species = CompOrNull<HumanoidProfileComponent>(target)?.Species ?? dna.Species;
        var name = _naming.GetName(species, CompOrNull<HumanoidProfileComponent>(target)?.Gender);
        _genetics.SetRealName(mob, name);
        _meta.SetEntityName(target, name);
        _genetics.Scramble(mob, identity: true, 1f);
        _genetics.UpdateAppearance(mob);

        var coords = Transform(user).Coordinates;
        QueueDel(ent);
        var spent = Spawn(ent.Comp.Spent, coords);
        _hands.TryPickupAnyHand(user, spent);
    }

    /// <summary>vg13 disk attack_self(): flips the write-protect tab.</summary>
    private void OnDiskUse(Entity<VgDataDiskComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.ReadOnly = !ent.Comp.ReadOnly;
        Dirty(ent);
        Chat(args.User, Loc.GetString("vg-data-disk-flip", ("protected", ent.Comp.ReadOnly)));
    }

    private void OnDiskExamined(Entity<VgDataDiskComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-data-disk-examine", ("protected", ent.Comp.ReadOnly)));
    }

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }
}
