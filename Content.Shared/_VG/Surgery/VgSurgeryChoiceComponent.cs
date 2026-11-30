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

[Serializable, NetSerializable]
public enum VgSurgeryUiKey : byte
{
    Organ,
}

/// <summary>
///     The organ the surgeon picked.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSurgeryOrganMessage(string organ) : BoundUserInterfaceMessage
{
    public readonly string Organ = organ;
}
