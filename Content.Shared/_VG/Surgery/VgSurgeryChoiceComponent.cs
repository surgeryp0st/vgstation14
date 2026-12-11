using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     A surgeon choosing which organ a step works on (vg13's input() in can_use()). Set when the tool is used, so the
///     surgeon's client can list the organs at once.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgSurgeryChoiceComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Patient;

    [DataField, AutoNetworkedField]
    public EntityUid Tool;

    [DataField, AutoNetworkedField]
    public string Step = string.Empty;

    [DataField, AutoNetworkedField]
    public string Zone = string.Empty;

    [DataField, AutoNetworkedField]
    public bool Doomed;
}

/// <summary>
///     Raised on the patient (server only) when the surgeon's step needs an organ picked: vg13's input() list.
/// </summary>
public sealed class VgSurgeryAskOrganEvent(EntityUid surgeon) : EntityEventArgs
{
    public readonly EntityUid Surgeon = surgeon;
}
