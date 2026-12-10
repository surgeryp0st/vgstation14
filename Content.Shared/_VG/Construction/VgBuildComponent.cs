using Content.Shared.Stacks;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Construction;

/// <summary>
///     A thing being built in stages, as vg13's /datum/construction: first its <see cref="VgBuildPrototype.Parts"/>
///     in any order, then its <see cref="VgBuildPrototype.Stages"/> one at a time, each going forward with one tool or
///     item and back with another. The entity stays the same from the first part to the last stage; the last step
///     replaces it with the result. The rules are in the server's VgBuildSystem; this holds where it's up to.
/// </summary>
[RegisterComponent]
public sealed partial class VgBuildComponent : Component
{
    [DataField(required: true)]
    public ProtoId<VgBuildPrototype> Build;

    /// <summary>The parts put in so far, in the order they went in.</summary>
    [DataField]
    public List<EntProtoId> Parts = new();

    /// <summary>Which of the build's stages it is at, once its parts are all in.</summary>
    [DataField]
    public int Stage;

    /// <summary>How much of the current forward step's sheets, cable or items have gone in.</summary>
    [DataField]
    public int Progress;

    /// <summary>vg13 assembling: a timed step is under way.</summary>
    public bool Busy;
}

/// <summary>
///     What a staged build takes: vg13's construction datum steps, generated from the DM (for exosuits by
///     Tools/_VG/robotics/gen_mech_build.py).
/// </summary>
[Prototype("vgBuild")]
public sealed partial class VgBuildPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Parts that go in first, in any order (vg13 check_all_steps). Each one adds an overlay.</summary>
    [DataField]
    public List<VgBuildPart> Parts = new();

    /// <summary>The sprite once the parts are all in.</summary>
    [DataField]
    public ResPath? Sprite;

    [DataField]
    public List<VgBuildStage> Stages = new();

    /// <summary>What it becomes after the last stage's step forward.</summary>
    [DataField(required: true)]
    public EntProtoId Result;
}

[DataDefinition]
public sealed partial class VgBuildPart
{
    [DataField(required: true)]
    public EntProtoId Id;

    /// <summary>The overlay it adds (vg13 "[icon_state]+o").</summary>
    [DataField]
    public string? Overlay;
}

[DataDefinition]
public sealed partial class VgBuildStage
{
    /// <summary>The description while it is at this stage; says what it needs next.</summary>
    [DataField]
    public LocId? Desc;

    /// <summary>The sprite state while it is at this stage.</summary>
    [DataField]
    public string? State;

    /// <summary>Goes on to the next stage (or the result, from the last).</summary>
    [DataField]
    public VgBuildStep? Next;

    /// <summary>Goes back to the stage before, giving back what that stage's step forward took.</summary>
    [DataField]
    public VgBuildStep? Back;
}

/// <summary>
///     One step: a tool, a stack or an item, how much of it, and how long it takes. A welder uses fuel, a stack or an
///     item is used up (and given back when the step is undone), any other tool only does the job.
/// </summary>
[DataDefinition]
public sealed partial class VgBuildStep
{
    [DataField]
    public ProtoId<ToolQualityPrototype>? Tool;

    [DataField]
    public ProtoId<StackPrototype>? Stack;

    [DataField]
    public EntProtoId? Item;

    /// <summary>Sheets or cable for a stack, how many of the item, or vg13 welder fuel units for a welder.</summary>
    [DataField]
    public int Amount;

    /// <summary>Seconds.</summary>
    [DataField]
    public float Delay;

    /// <summary>Shown when it is done; the locale id with "-self" is what the user sees.</summary>
    [DataField]
    public LocId? Message;

    /// <summary>Shown when a timed step starts.</summary>
    [DataField]
    public LocId? StartMessage;

    /// <summary>Played when it is done, instead of the tool's own sound.</summary>
    [DataField]
    public SoundSpecifier? Sound;
}

[Serializable, NetSerializable]
public enum VgBuildVisuals : byte
{
    /// <summary>The RSI path, once it has changed from the prototype's.</summary>
    Sprite,
    State,
    /// <summary>Overlay states, comma-separated.</summary>
    Overlays,
}
