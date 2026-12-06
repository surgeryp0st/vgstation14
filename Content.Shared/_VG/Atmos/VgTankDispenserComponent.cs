using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/structure/dispenser (tank_dispenser.dm), the tank storage unit: up to ten oxygen tanks (oxygen, air and
///     anesthetic tanks go in that rack) and ten plasma tanks. Its window hands out the last one put in; a tank used on it
///     goes back in; a wrench unbolts it. The front shows how full each rack is.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgTankDispenserComponent : Component
{
    /// <summary>vg13 oxygentanks / plasmatanks: how many each rack starts with.</summary>
    [DataField]
    public int StartOxygen = 10;

    [DataField]
    public int StartPlasma = 10;

    [DataField]
    public int Capacity = 10;

    [DataField]
    public EntProtoId OxygenTank = "OxygenTankFilled";

    [DataField]
    public EntProtoId PlasmaTank = "PlasmaTankFilled";

    /// <summary>Tanks that go in the oxygen rack: these prototypes and their children.</summary>
    [DataField]
    public List<EntProtoId> OxygenTypes = new() { "OxygenTank", "AirTank", "NitrousOxideTank" };

    [DataField]
    public List<EntProtoId> PlasmaTypes = new() { "PlasmaTank" };

    [DataField]
    public string OxygenContainer = "vg_tank_dispenser_oxygen";

    [DataField]
    public string PlasmaContainer = "vg_tank_dispenser_plasma";
}

[Serializable, NetSerializable]
public enum VgTankDispenserVisuals : byte
{
    Oxygen,
    Plasma,
}

[Serializable, NetSerializable]
public enum VgTankDispenserUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgTankDispenserState(int oxygen, int plasma) : BoundUserInterfaceState
{
    public readonly int Oxygen = oxygen;
    public readonly int Plasma = plasma;
}

[Serializable, NetSerializable]
public sealed class VgTankDispenserTakeMessage(bool plasma) : BoundUserInterfaceMessage
{
    public readonly bool Plasma = plasma;
}
