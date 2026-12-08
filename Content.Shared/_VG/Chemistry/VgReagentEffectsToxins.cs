using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared.Emp;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 <c>M.death(0)</c> (chef's special overdose): the mob just dies.
/// </summary>
public sealed partial class VgDie : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        args.System<MobStateSystem>().ChangeMobState(args.Target, MobState.Dead);
    }
}

/// <summary>
///     vg13 liquid PCP: <c>M.a_intent = I_HURT</c>, the intent selector included.
/// </summary>
public sealed partial class VgHarmIntent : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        args.System<VgCombatSystem>().SetIntent(args.Target, VgIntent.Harm);
    }
}

/// <summary>
///     vg13 honk serum overdose: the mob is clumsy for good (vg13 M_CLUMSY, here a clown's clumsiness), with a message
///     the first time.
/// </summary>
public sealed partial class VgMakeClumsy : VgReagentEffect
{
    [DataField]
    public EntProtoId Status = "StatusEffectClumsyClown";

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<StatusEffectsSystem>();
        if (status.TryGetStatusEffect(args.Target, Status, out _))
            return;

        status.TrySetStatusEffectDuration(args.Target, Status);
        args.System<VgPopupSystem>().Visible(args.Target,
            Loc.GetString("vg-honk-serum-clumsy-others", ("target", args.Target)),
            Loc.GetString("vg-honk-serum-clumsy-self"), null);
    }
}

/// <summary>
///     vg13 <c>M.say(pick(...))</c> from a reagent, with a sound (honk serum's bike horn). Spoken by the server's chat.
/// </summary>
public sealed partial class VgSay : VgReagentEffect
{
    [DataField(required: true)]
    public List<LocId> Lines = new();

    [DataField]
    public SoundSpecifier? Sound;

    public override void Apply(VgReagentArgs args)
    {
        var line = Loc.GetString(IoCManager.Resolve<IRobustRandom>().Pick(Lines));
        var ev = new VgReagentSayEvent(line);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
        if (Sound != null)
            args.System<SharedAudioSystem>().PlayPvs(Sound, args.Target);
    }
}

[ByRefEvent]
public record struct VgReagentSayEvent(string Line);

/// <summary>
///     vg13 metastable mutagen: <c>rad_tick += x * REM</c>, bringing radiation sickness on sooner.
/// </summary>
public sealed partial class VgAdvanceRadTick : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgRadiationComponent? rad))
            return;

        args.System<VgRadiationSystem>().SetDose((args.Target, rad), rad.Radiation,
            Math.Max(0, rad.RadTick + (int) MathF.Round(Amount * VgChemistry.Rem)));
    }
}

/// <summary>
///     vg13 ham serum reaction_mob(): splashed or swallowed, it lets off an EMP (<c>empulse(turf, 1, 2)</c>).
/// </summary>
public sealed partial class VgEmpTouch : EntityEffectBase<VgEmpTouch>
{
    [DataField]
    public float Range = 2;

    [DataField]
    public float EnergyConsumption = 50000;

    [DataField]
    public float Seconds = 30;

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

public sealed class VgEmpTouchSystem : EntityEffectSystem<TransformComponent, VgEmpTouch>
{
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgEmpTouch> args)
    {
        _emp.EmpPulse(_transform.GetMapCoordinates(entity.Owner, entity.Comp), args.Effect.Range,
            args.Effect.EnergyConsumption, TimeSpan.FromSeconds(args.Effect.Seconds));
    }
}

/// <summary>
///     vg13 /datum/reagent/hyperzine/on_overdose(): a toxin a tick (the parent's); a human with a heart who isn't a
///     diona has a 15% chance, while conscious, of "You feel a sharp pain in your chest!" and a point of heart damage;
///     a diona, or a human without a heart, takes a burn a tick.
/// </summary>
public sealed partial class VgHyperzineOverdose : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        new VgAdjustDamage { Type = "Toxin", Amount = 1, Flat = true }.Apply(args);

        var body = args.System<SharedVgBodySystem>();
        if (!args.EntityManager.TryGetComponent<VgBodyComponent>(args.Target, out var comp))
            return;

        var diona = args.System<Content.Shared._VG.Species.VgSpeciesSystem>().Get(args.Target)?.ID == "Diona";
        if (diona || !body.TryGetOrgan((args.Target, comp), VgOrgans.Heart, out var heart))
        {
            new VgAdjustDamage { Type = "Burn", Amount = 1, Flat = true }.Apply(args);
            return;
        }

        if (!IsConscious(args) || !IoCManager.Resolve<Robust.Shared.Random.IRobustRandom>().Prob(0.15f))
            return;

        args.System<Content.Shared._VG.Popups.VgPopupSystem>().Self(args.Target, Loc.GetString("vg-hyperzine-chest"), null,
            Content.Shared.Popups.PopupType.MediumCaution);
        body.TakeOrganDamage((args.Target, comp), heart, 1, silent: true);
    }

    /// <summary>vg13 <c>M.stat == CONSCIOUS</c>.</summary>
    public static bool IsConscious(VgReagentArgs args)
    {
        return args.System<MobStateSystem>().IsAlive(args.Target) &&
               !args.EntityManager.HasComponent<Content.Shared.Bed.Sleep.SleepingComponent>(args.Target);
    }
}
