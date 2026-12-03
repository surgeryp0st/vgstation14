using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chemistry.Machines;

[Serializable, NetSerializable]
public enum VgChemMasterUiKey : byte
{
    Key,
}

/// <summary>
///     vg13's chem_master window: the container, its 1000 unit buffer, the tanks and buckets beside it, and the pill,
///     bottle (and for the CondiMaster, packet) buttons.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgChemMasterState(
    ContainerInfo? container,
    NetEntity? containerEntity,
    List<ReagentQuantity> buffer,
    FixedPoint2 bufferVolume,
    FixedPoint2 bufferMax,
    bool toBeaker,
    bool slurpToContainer,
    List<VgChemMasterSlurpable> slurpables,
    int pillSprite,
    bool condi,
    string? pillBottle,
    int pillBottleCount,
    int pillBottleSlots,
    int maxPillCount,
    float maxPillSize,
    float maxBottleSize,
    string defaultName) : BoundUserInterfaceState
{
    public readonly ContainerInfo? Container = container;
    public readonly NetEntity? ContainerEntity = containerEntity;
    public readonly List<ReagentQuantity> Buffer = buffer;
    public readonly FixedPoint2 BufferVolume = bufferVolume;
    public readonly FixedPoint2 BufferMax = bufferMax;

    /// <summary>vg13 <c>mode</c>: the buffer goes back to the beaker, or to disposal.</summary>
    public readonly bool ToBeaker = toBeaker;

    /// <summary>vg13 <c>slurpmode</c>: what's drawn from a tank goes to the container, or to the buffer.</summary>
    public readonly bool SlurpToContainer = slurpToContainer;

    public readonly List<VgChemMasterSlurpable> Slurpables = slurpables;
    public readonly int PillSprite = pillSprite;
    public readonly bool Condi = condi;
    public readonly string? PillBottle = pillBottle;
    public readonly int PillBottleCount = pillBottleCount;
    public readonly int PillBottleSlots = pillBottleSlots;
    public readonly int MaxPillCount = maxPillCount;
    public readonly float MaxPillSize = maxPillSize;
    public readonly float MaxBottleSize = maxBottleSize;

    /// <summary>The buffer's main reagent, vg13's default pill and bottle name.</summary>
    public readonly string DefaultName = defaultName;
}

/// <summary>A tank, bucket or mop bucket next to the machine (vg13 <c>slurp_types</c>).</summary>
[Serializable, NetSerializable]
public sealed record VgChemMasterSlurpable(NetEntity Entity, string Name, FixedPoint2 Volume, Direction Direction);

/// <summary>
///     Move reagents. From the container to the buffer, or from the buffer to the beaker or disposal. A null reagent
///     moves some of every reagent (vg13 <c>addall</c>/<c>removeall</c>); a percent is of what's there.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgChemMasterTransferMessage(bool fromBuffer, ReagentId? reagent, float amount, bool percent) : BoundUserInterfaceMessage
{
    public readonly bool FromBuffer = fromBuffer;
    public readonly ReagentId? Reagent = reagent;
    public readonly float Amount = amount;
    public readonly bool Percent = percent;
}

/// <summary>Draw from a tank or bucket beside the machine (vg13 <c>slurpall</c>).</summary>
[Serializable, NetSerializable]
public sealed class VgChemMasterSlurpMessage(NetEntity source, float amount, bool percent) : BoundUserInterfaceMessage
{
    public readonly NetEntity Source = source;
    public readonly float Amount = amount;
    public readonly bool Percent = percent;
}

[Serializable, NetSerializable]
public sealed class VgChemMasterToggleModeMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgChemMasterToggleSlurpModeMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgChemMasterPillSpriteMessage(int sprite) : BoundUserInterfaceMessage
{
    public readonly int Sprite = sprite;
}

[Serializable, NetSerializable]
public enum VgChemMasterProduct : byte
{
    Pill,
    Bottle,
    Packet,
}

/// <summary>Make pills, bottles or packets out of the buffer. An empty name takes vg13's default.</summary>
[Serializable, NetSerializable]
public sealed class VgChemMasterCreateMessage(VgChemMasterProduct product, int count, string name) : BoundUserInterfaceMessage
{
    public readonly VgChemMasterProduct Product = product;
    public readonly int Count = count;
    public readonly string Name = name;
}

public static class VgChemMaster
{
    /// <summary>vg13 <c>MAX_PILL_SPRITE</c>.</summary>
    public const int PillSprites = 40;

    public const int NameMaxLength = 50;
}
