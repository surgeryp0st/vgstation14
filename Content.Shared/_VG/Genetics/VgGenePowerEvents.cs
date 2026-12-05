using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Genetics;

/// <summary>vg13 /spell/targeted/immolate: set yourself alight.</summary>
public sealed partial class VgImmolateActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/cryokinesis: chill someone in sight.</summary>
public sealed partial class VgCryokinesisActionEvent : EntityTargetActionEvent;

/// <summary>vg13 /spell/targeted/eat: eat just about anything next to you.</summary>
public sealed partial class VgEatActionEvent : EntityTargetActionEvent;

/// <summary>vg13 /spell/targeted/leap: ten tiles the way you face.</summary>
public sealed partial class VgLeapActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/empath: read someone's mind.</summary>
public sealed partial class VgEmpathActionEvent : EntityTargetActionEvent;

/// <summary>vg13 /spell/targeted/farsight: see two tiles farther, toggled.</summary>
public sealed partial class VgFarsightActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/genetic/hulk: thirty seconds of hulk.</summary>
public sealed partial class VgHulkActionEvent : InstantActionEvent;

/// <summary>
///     Raised on a hulk who clicked <see cref="Target"/> with an empty hand, on the server: vg13's attack_hand() smashing
///     walls, windows and tables. Set <see cref="Handled"/> if something was smashed.
/// </summary>
[ByRefEvent]
public record struct VgHulkSmashEvent(EntityUid Target, bool Handled = false);

/// <summary>Eating someone's limb with the matter eater gene, 30 seconds of it.</summary>
[Serializable, NetSerializable]
public sealed partial class VgEatLimbDoAfterEvent : DoAfterEvent
{
    [DataField]
    public string Limb = string.Empty;

    public VgEatLimbDoAfterEvent(string limb)
    {
        Limb = limb;
    }

    public VgEatLimbDoAfterEvent()
    {
    }

    public override DoAfterEvent Clone() => this;
}
