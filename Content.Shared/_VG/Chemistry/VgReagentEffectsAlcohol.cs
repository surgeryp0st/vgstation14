using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Gibbing;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 <c>M.halloss += x</c> (Bad Touch).
/// </summary>
public sealed partial class VgAdjustHalloss : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        args.System<VgStatusSystem>().AddHalloss(args.Target, Amount);
    }
}

/// <summary>
///     Something appears on the drinker's tile: Electric Sheep's sparks, the spiderlings of Spiders. With a
///     <see cref="Cost"/>, it only happens while that much of the reagent is in the body and uses it up (vg13
///     <c>if(holder.get_reagent_amount(X) &gt;= 4) ... holder.remove_reagent(X, 4)</c>). Spawning is the server's.
/// </summary>
public sealed partial class VgSpawnNear : VgReagentEffect
{
    [DataField(required: true)]
    public EntProtoId Entity;

    [DataField]
    public float Cost;

    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    ///     vg13 <c>visible_message()</c> seen by everyone, the drinker included.
    /// </summary>
    [DataField]
    public LocId? Message;

    [DataField]
    public bool Scream;

    public override void Apply(VgReagentArgs args)
    {
        if (Cost > 0 && args.Volume.Float() < Cost)
            return;
        if (!IoCManager.Resolve<INetManager>().IsServer)
            return;

        var coords = args.EntityManager.GetComponent<TransformComponent>(args.Target).Coordinates;
        args.EntityManager.SpawnEntity(Entity, coords);
        if (Cost > 0)
            args.RemoveReagent(args.Reagent, Cost);
        if (Sound != null)
            args.System<SharedAudioSystem>().PlayPvs(Sound, args.Target);
        if (Scream && args.EntityManager.HasComponent<Body.VgBodyComponent>(args.Target))
            args.System<Body.SharedVgBodySystem>().ScreamPredicted(args.Target, null);
        if (Message != null)
        {
            var text = Loc.GetString(Message.Value, ("target", args.Target));
            args.System<VgPopupSystem>().Visible(args.Target, text, text, null);
        }
    }
}

/// <summary>
///     vg13 Rags to Riches: a camera shutter and <c>dispense_cash(rand(5, 15))</c> at the drinker's feet.
/// </summary>
public sealed partial class VgDispenseCash : VgReagentEffect
{
    [DataField]
    public EntProtoId Cash = "SpaceCash";

    [DataField]
    public int Min = 5;

    [DataField]
    public int Max = 15;

    [DataField]
    public SoundSpecifier? Sound;

    public override void Apply(VgReagentArgs args)
    {
        if (!IoCManager.Resolve<INetManager>().IsServer)
            return;

        var coords = args.EntityManager.GetComponent<TransformComponent>(args.Target).Coordinates;
        var cash = args.EntityManager.SpawnEntity(Cash, coords);
        args.System<SharedStackSystem>().SetCount(cash, IoCManager.Resolve<IRobustRandom>().Next(Min, Max + 1));
        if (Sound != null)
            args.System<SharedAudioSystem>().PlayPvs(Sound, args.Target);
    }
}

/// <summary>
///     vg13 Beepsky Classic: security hears "Halt!"; anyone else is stunned and knocked down by a stun baton's
///     crackle.
/// </summary>
public sealed partial class VgBeepskyClassic : VgReagentEffect
{
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new() { "SecurityOfficer", "HeadOfSecurity", "Detective", "Warden" };

    [DataField]
    public SoundSpecifier Halt = new SoundPathSpecifier("/Audio/_VG/Voice/halt.ogg");

    [DataField]
    public SoundSpecifier Stun = new SoundPathSpecifier("/Audio/Weapons/egloves.ogg");

    [DataField]
    public float Ticks = 10;

    public override void Apply(VgReagentArgs args)
    {
        var security = false;
        if (args.System<SharedMindSystem>().TryGetMind(args.Target, out var mind, out _)
            && args.System<SharedJobSystem>().MindTryGetJobId(mind, out var job)
            && job != null)
        {
            security = Jobs.Contains(job.Value);
        }

        var audio = args.System<SharedAudioSystem>();
        var net = IoCManager.Resolve<INetManager>();
        if (security)
        {
            if (net.IsServer)
                audio.PlayPvs(Halt, args.Target);
            return;
        }

        var status = args.System<VgStatusSystem>();
        status.Knockdown(args.Target, Ticks);
        status.Stun(args.Target, Ticks);
        if (net.IsServer)
            audio.PlayPvs(Stun, args.Target);
    }
}

/// <summary>
///     The end of vg13's Gravitational Singulo and Singularitea: the drinker's mass collapses inwards and leaves a
///     singularity behind (a singularity toy and gibs if nobody's at home).
/// </summary>
public sealed partial class VgSingularityCollapse : VgReagentEffect
{
    [DataField]
    public EntProtoId Singularity = "Singularity";

    [DataField]
    public EntProtoId Toy = "SingularityToy";

    public override void Apply(VgReagentArgs args)
    {
        if (!IoCManager.Resolve<INetManager>().IsServer)
            return;

        args.System<VgPopupSystem>().Visible(args.Target,
            Loc.GetString("vg-gravsingulo-collapse-others", ("target", args.Target)),
            Loc.GetString("vg-gravsingulo-collapse-self"), null);

        var coords = args.EntityManager.GetComponent<TransformComponent>(args.Target).Coordinates;
        var minded = args.System<SharedMindSystem>().TryGetMind(args.Target, out _, out _);
        args.EntityManager.SpawnEntity(minded ? Singularity : Toy, coords);
        args.System<GibbingSystem>().Gib(args.Target);
    }
}

/// <summary>
///     vg13 real jungle juice: <c>toxloss = min(toxloss + up, target)</c> below the target, else
///     <c>max(toxloss - down, target)</c>. Toxin damage is drawn toward the target. Amounts are flat.
/// </summary>
public sealed partial class VgToxinTowards : VgReagentEffect
{
    [DataField(required: true)]
    public float Target;

    [DataField]
    public float Up;

    [DataField]
    public float Down;

    public override void Apply(VgReagentArgs args)
    {
        var damageable = args.System<DamageableSystem>();
        var tox = damageable.GetAllDamage(args.Target).DamageDict.GetValueOrDefault("Toxin").Float();
        var next = tox < Target ? MathF.Min(tox + Up, Target) : MathF.Max(tox - Down, Target);
        if (MathF.Abs(next - tox) < 0.001f)
            return;
        var spec = new DamageSpecifier();
        spec.DamageDict["Toxin"] = next - tox;
        damageable.TryChangeDamage(args.Target, spec, true, false);
    }
}
