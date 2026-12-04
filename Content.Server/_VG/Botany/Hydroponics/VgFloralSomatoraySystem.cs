using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>vg13 floral_somatoray.dm.</summary>
public sealed class VgFloralSomatoraySystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private VgHydroTraySystem _tray = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly VgPlantGene[] Genes = Enum.GetValues<VgPlantGene>();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFloralSomatorayComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgFloralSomatorayComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgFloralSomatorayComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgFloralSomatorayComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgFloralSomatorayComponent, VgSomatorayDoAfterEvent>(OnFire);
    }

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, VgChatFormat.Wrap(key, args), null);
    }

    private string GeneName(VgPlantGene gene) => Loc.GetString($"vg-gene-{gene.ToString().ToLowerInvariant()}");

    /// <summary>vg13 attack_self(): the next gene group, or a random one when emagged.</summary>
    private void OnUseInHand(Entity<VgFloralSomatorayComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var comp = ent.Comp;
        if (comp.Emagged)
        {
            comp.Mode = _random.Pick(Genes);
            Self(args.User, "vg-somatoray-mode-emagged", ("ray", ent.Owner));
        }
        else
        {
            comp.Mode = Genes[((int) comp.Mode + 1) % Genes.Length];
            Self(args.User, "vg-somatoray-mode", ("ray", ent.Owner), ("gene", GeneName(comp.Mode)));
        }

        Dirty(ent);
        _audio.PlayPvs(comp.ModeSound, args.User);
    }

    private void OnExamined(Entity<VgFloralSomatorayComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-somatoray-examine", ("gene", GeneName(ent.Comp.Mode))));
        if (ent.Comp.Emagged)
            args.PushMarkup(Loc.GetString("vg-somatoray-examine-emagged"));
    }

    private void OnEmagged(Entity<VgFloralSomatorayComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Emagged)
            return;
        args.Handled = true;
        ent.Comp.Emagged = true;
        Dirty(ent);
    }

    /// <summary>vg13 afterattack(): in sight and range, it charges for a second while you stand still.</summary>
    private void OnAfterInteract(Entity<VgFloralSomatorayComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || target == ent.Owner)
            return;
        args.Handled = true;

        var user = args.User;
        if (!_interaction.InRangeUnobstructed(user, target, ent.Comp.Range))
        {
            Self(user, "vg-somatoray-cant-aim", ("target", target));
            return;
        }

        _audio.PlayPvs(ent.Comp.ChargeSound, user);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.ChargeTime, new VgSomatorayDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            BreakOnDropItem = true,
            NeedHand = true,
            DistanceThreshold = ent.Comp.Range,
        });
    }

    private void OnFire(Entity<VgFloralSomatorayComponent> ent, ref VgSomatorayDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;
        args.Handled = true;

        var user = args.User;
        var comp = ent.Comp;
        _audio.PlayPvs(comp.FireSound, user);

        if (TryComp<VgHydroTrayComponent>(target, out var tray))
        {
            if (comp.Emagged)
            {
                foreach (var gene in Genes)
                {
                    if (_random.Prob(0.5f) && tray.Seed != null)
                        _tray.Mutate((target, tray), gene);
                }
            }
            else if (_random.Prob(0.5f) && tray.Seed != null)
                _tray.Mutate((target, tray), comp.Mode);

            return;
        }

        if (!HasComp<VgSpeciesComponent>(target)) // vg13 ishuman()
            return;

        if (_species.Get(target) is { IsPlant: true })
        {
            if (comp.Emagged)
            {
                _radiation.Add(target, _random.Next(10, 31));
                _status.Knockdown(target, 5);
                _status.Stun(target, 5);
                Self(user, "vg-somatoray-plant-writhes", ("target", target));
            }
            else if (_nutrition.GetNutrition(target) < 500)
            {
                _nutrition.AddNutrition(target, 30);
                Self(target, "vg-somatoray-plant-nourished");
            }

            return;
        }

        if (!comp.Emagged)
        {
            Self(target, "vg-somatoray-harmless");
            return;
        }

        // vg13: 80% a bad genetic mutation, else 3-10 burn and a good one. Genetics isn't ported, so only the burn.
        Self(target, "vg-somatoray-singes");
        if (!_random.Prob(0.8f))
            _damageable.TryChangeDamage(target, new DamageSpecifier(_proto.Index<DamageTypePrototype>("Burn"), _random.Next(3, 11)));
    }
}
