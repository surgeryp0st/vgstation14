using Content.Shared._VG.Body;
using Content.Shared.DoAfter;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     A vg13 /datum/surgery_step. The numbers are data on the <see cref="VgSurgeryStepPrototype"/>; what the step checks
///     and does is the subclass.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class VgSurgeryStep
{
    /// <summary>
    ///     vg13 allowed_tools: entity prototype ids (an item matches through its parents) and how likely each is to
    ///     succeed, in percent.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, float> Tools = new();

    /// <summary>
    ///     vg13's "screwdriver", "wrench" and "wirecutter" tools: anything with that SS14 tool quality, and how well it
    ///     works. Checked after <see cref="Tools"/>.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ToolQualityPrototype>, float> Qualities = new();

    /// <summary>
    ///     vg13 duration, in seconds, before the tool's speed.
    /// </summary>
    [DataField(required: true)]
    public float Duration;

    /// <summary>
    ///     vg13 priority: higher priority steps are tried first.
    /// </summary>
    [DataField]
    public float Priority;

    /// <summary>
    ///     vg13 blood_level: 0 bloodless, 1 bloodies the hands, 2 sprays blood about too.
    /// </summary>
    [DataField]
    public int BloodLevel = 1;

    /// <summary>
    ///     vg13 digging: plays the hemostat digging sound instead of the tool's.
    /// </summary>
    [DataField]
    public bool Digging;

    /// <summary>
    ///     vg13 <c>allowed_tools = list(/obj/item = 100)</c>: any item will do.
    /// </summary>
    [DataField]
    public bool AnyItem;

    /// <summary>
    ///     vg13 steps that ask which organ (input() in can_use()): the surgeon picks one of
    ///     <see cref="OrganChoices"/> first.
    /// </summary>
    public virtual bool ChoosesOrgan => false;

    /// <summary>
    ///     The organs the surgeon can pick from, for <see cref="ChoosesOrgan"/> steps.
    /// </summary>
    public virtual IEnumerable<VgOrgan> OrganChoices(VgSurgeryArgs args) => Array.Empty<VgOrgan>();

    /// <summary>
    ///     Extra checks on the tool itself, like vg13's is_sharp() and is_hot().
    /// </summary>
    public virtual bool ToolWorks(VgSurgeryArgs args) => true;

    /// <summary>
    ///     vg13 can_use().
    /// </summary>
    public abstract VgSurgeryUse CanUse(VgSurgeryArgs args);

    /// <summary>
    ///     vg13 begin_step(), before the generic part (germs, blood and the tool's sound).
    /// </summary>
    public virtual void Begin(VgSurgeryArgs args)
    {
    }

    /// <summary>
    ///     vg13 end_step(): the step worked.
    /// </summary>
    public abstract void End(VgSurgeryArgs args);

    /// <summary>
    ///     vg13 fail_step(): malpractice.
    /// </summary>
    public virtual void Fail(VgSurgeryArgs args)
    {
    }
}

/// <summary>
///     vg13 can_use() results.
/// </summary>
public enum VgSurgeryUse : sbyte
{
    /// <summary>
    ///     The patient isn't asleep and squirms: the step can be tried but is harder.
    /// </summary>
    Squirming = -1,
    No = 0,
    Yes = 1,
}

[Prototype]
public sealed partial class VgSurgeryStepPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public VgSurgeryStep Step = default!;
}

/// <summary>
///     What a surgery step is working on.
/// </summary>
public sealed class VgSurgeryArgs
{
    public required IEntityManager EntityManager;
    public required VgSurgerySystem Surgery;
    public required EntityUid User;
    public required Entity<VgBodyComponent> Target;
    public required EntityUid Tool;

    /// <summary>
    ///     The vg13 target zone (eyes and mouth included), and the limb it is on, if it is there at all.
    /// </summary>
    public required string Zone;
    public required VgLimb? Limb;

    public required System.Random Random;

    /// <summary>
    ///     The internal organ the surgeon picked, for steps that work on one (<see cref="VgSurgeryStep.ChoosesOrgan"/>).
    /// </summary>
    public string? Organ;

    public VgOrgan? ChosenOrgan => Organ != null && Target.Comp.Organs.TryGetValue(Organ, out var organ) ? organ : null;

    public T System<T>() where T : EntitySystem => EntityManager.System<T>();

    /// <summary>
    ///     The limb, for steps whose can_use() made sure there is one.
    /// </summary>
    public VgLimb Affected => Limb!;
}

/// <summary>
///     Finishing the surgery step <see cref="Step"/> on the zone <see cref="Zone"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgSurgeryDoAfterEvent : DoAfterEvent
{
    [DataField]
    public string Step { get; private set; } = string.Empty;

    [DataField]
    public string Zone { get; private set; } = string.Empty;

    /// <summary>
    ///     vg13 SURGERY_SUCCESS_NEVER: an unsteady table or roller bed spoiled it.
    /// </summary>
    [DataField]
    public bool Doomed { get; private set; }

    /// <summary>
    ///     The patient was squirming when it started.
    /// </summary>
    [DataField]
    public bool Squirming { get; private set; }

    [DataField]
    public string? Organ { get; private set; }

    private VgSurgeryDoAfterEvent()
    {
    }

    public VgSurgeryDoAfterEvent(string step, string zone, bool doomed, bool squirming, string? organ)
    {
        Step = step;
        Zone = zone;
        Doomed = doomed;
        Squirming = squirming;
        Organ = organ;
    }

    public override DoAfterEvent Clone() => this;
}
