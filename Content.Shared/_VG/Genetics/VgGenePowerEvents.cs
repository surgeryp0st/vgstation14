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

/// <summary>vg13 /spell/targeted/melt: your flesh melts off, or you melt into a pile of viscera.</summary>
public sealed partial class VgMeltActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/polymorph: take on the look and name of the person next to you.</summary>
public sealed partial class VgPolymorphActionEvent : EntityTargetActionEvent;

/// <summary>vg13 /mob/living/carbon/human/proc/morph: change how you look.</summary>
public sealed partial class VgMorphActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/remoteobserve: see through the eyes of someone you've heard.</summary>
public sealed partial class VgRemoteViewActionEvent : InstantActionEvent;

/// <summary>vg13 /spell/targeted/charge: sprint four tiles, through windows, tables and people.</summary>
public sealed partial class VgChargeActionEvent : WorldTargetActionEvent;

[Serializable, NetSerializable]
public enum VgRemoteViewUiKey : byte
{
    Key,
}

/// <summary>The names of those whose eyes the user can see through (vg13 heard_before).</summary>
[Serializable, NetSerializable]
public sealed class VgRemoteViewBuiState(List<string> names) : BoundUserInterfaceState
{
    public readonly List<string> Names = names;
}

/// <summary>See through <see cref="Target"/>'s eyes, or your own again when it's null.</summary>
[Serializable, NetSerializable]
public sealed class VgRemoteViewSelectMessage(string? target) : BoundUserInterfaceMessage
{
    public readonly string? Target = target;
}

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
