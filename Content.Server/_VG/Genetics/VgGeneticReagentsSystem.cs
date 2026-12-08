using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Gibbing;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13's reagents that act on genes (reagents_medical.dm ryetalyn and comnanobots, reagents_drug.dm squash):
///     ryetalyn turns genes off, combat nanobots hulk you out for 45 s (or gib you at 15 units), squash turns a
///     non-dwarf into a dwarf after hurting their bones for 15 ticks.
/// </summary>
public sealed class VgGeneticReagentsSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private StatusEffectsSystem _oldStatus = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string CombatNanobots = "comnanobots";
    private const string Squash = "squash";
    private static readonly TimeSpan NanobotHulkTime = TimeSpan.FromSeconds(45);
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDnaComponent, VgGeneticReagentEvent>(OnReagent);
        SubscribeLocalEvent<VgDnaComponent, VgReagentLeftBodyEvent>(OnLeftBody);
    }

    private void OnReagent(Entity<VgDnaComponent> ent, ref VgGeneticReagentEvent args)
    {
        switch (args.Kind)
        {
            case VgGeneticReagentKind.Ryetalyn:
                Ryetalyn(ent);
                break;
            case VgGeneticReagentKind.CombatNanobots:
                Nanobots(ent, args.Volume);
                break;
            case VgGeneticReagentKind.Squash:
                SquashTick(ent, args.Tick);
                break;
        }
    }

    private void OnLeftBody(Entity<VgDnaComponent> ent, ref VgReagentLeftBodyEvent args)
    {
        // vg13 comnanobots/reagent_deleted(): a nanobot hulk ends with them.
        if (args.Reagent == CombatNanobots && TryComp<VgNanobotHulkComponent>(ent, out var hulk))
        {
            if (hulk.Armstronged)
                Dehulk(ent);
            RemComp<VgNanobotHulkComponent>(ent);
        }

        // vg13 squash/reagent_deleted(): the dwarf it made goes back to their size.
        if (args.Reagent == Squash && RemComp<VgSquashDwarfComponent>(ent))
        {
            var block = _genetics.GetBlock("SMALLSIZE");
            _genetics.SetSEState(ent, block, false);
            _genetics.GeneMutCheck(ent, block, forced: true);
        }
    }

    /// <summary>vg13 ryetalyn: hulk_time = 0, the genes off, and the shaking stopped to show it worked.</summary>
    private void Ryetalyn(Entity<VgDnaComponent> ent)
    {
        if (TryComp<VgHulkingComponent>(ent, out var hulking))
            hulking.Until = _timing.CurTime;
        if (TryComp<VgNanobotHulkComponent>(ent, out var nanobots))
            nanobots.Until = _timing.CurTime;

        _genetics.CureGenes(ent);
        _oldStatus.TryRemoveStatusEffect(ent, "Jitter");
    }

    /// <summary>vg13 comnanobots/on_mob_life(), by how many are in the body.</summary>
    private void Nanobots(Entity<VgDnaComponent> ent, float volume)
    {
        var hulk = EnsureComp<VgNanobotHulkComponent>(ent);
        if (volume < 4.6f)
        {
            _status.Jitter(ent, 5);
            if (_random.Prob(0.1f))
                _vgPopup.Self(ent, Loc.GetString("vg-comnanobots-energized"), null);
            // In case they metabolize below 5 units, so the hulk doesn't last forever.
            if (hulk.Armstronged)
                Dehulk(ent);
            return;
        }

        if (volume >= 15)
        {
            _vgPopup.Self(ent, Loc.GetString("vg-comnanobots-gib"), null);
            _gibbing.Gib(ent);
            return;
        }

        // Does nothing to non-humans; dionae are left out.
        if (!HasComp<Content.Shared._VG.Body.VgBodyComponent>(ent) || _species.Get(ent)?.ID == "Diona")
            return;

        if (hulk.Until >= _timing.CurTime)
            return;

        if (!hulk.Armstronged)
        {
            hulk.Until = _timing.CurTime + NanobotHulkTime;
            if (!ent.Comp.Mutations.Contains(VgMutations.Hulk))
            {
                hulk.Armstronged = true;
                ent.Comp.Mutations.Add(VgMutations.Hulk);
                Dirty(ent);
                _genetics.UpdateAppearance(ent);
                _vgPopup.Self(ent, Loc.GetString("vg-comnanobots-supercharge"), null);
            }
        }
        else
        {
            // Time's up.
            Dehulk(ent);
        }
    }

    /// <summary>vg13 comnanobots/dehulk(): the hulk ends and the nanobots burn themselves out.</summary>
    private void Dehulk(Entity<VgDnaComponent> ent)
    {
        if (TryComp<VgNanobotHulkComponent>(ent, out var hulk))
        {
            hulk.Armstronged = false;
            hulk.Until = TimeSpan.Zero;
        }

        if (ent.Comp.Mutations.Remove(VgMutations.Hulk))
        {
            Dirty(ent);
            _genetics.UpdateAppearance(ent);
        }

        if (TryComp<BloodstreamComponent>(ent, out var bloodstream)
            && _solutions.ResolveSolution(ent.Owner, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood))
        {
            _solutions.RemoveReagent(bloodstream.BloodSolution!.Value, CombatNanobots, blood.GetTotalPrototypeQuantity(CombatNanobots));
        }

        _vgPopup.Self(ent, Loc.GetString("vg-comnanobots-burn-out"), null);
    }

    /// <summary>vg13 squash/on_mob_life().</summary>
    private void SquashTick(Entity<VgDnaComponent> ent, int tick)
    {
        // A dwarf (by gene) skips the rest.
        var block = _genetics.GetBlock("SMALLSIZE");
        if (_genetics.GetSEState(ent.Comp, block))
            return;

        if (tick <= 15)
        {
            if (tick < 1)
                return;

            _damageable.TryChangeDamage(ent.Owner, new DamageSpecifier(_proto.Index(Blunt), _random.Next(2, 7)), ignoreResistances: true);
            _status.Jitter(ent, 5);
            if (_random.Prob(0.15f))
                _vgPopup.Self(ent, Loc.GetString("vg-squash-bones-itch-warning"), null);
            return;
        }

        if (HasComp<VgSquashDwarfComponent>(ent))
            return;

        AddComp<VgSquashDwarfComponent>(ent);
        _genetics.SetSEState(ent, block, true);
        _genetics.GeneMutCheck(ent, block, forced: true);
        _vgPopup.Self(ent, Loc.GetString("vg-squash-shrink"), null);
    }
}

/// <summary>vg13 comnanobots has_been_armstrong and hulk_time: a hulk the nanobots gave, and until when.</summary>
[RegisterComponent]
public sealed partial class VgNanobotHulkComponent : Component
{
    [ViewVariables]
    public bool Armstronged;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>vg13 squash keklookatthisdude: squash made this mob a dwarf, and it ends when the squash does.</summary>
[RegisterComponent]
public sealed partial class VgSquashDwarfComponent : Component;
