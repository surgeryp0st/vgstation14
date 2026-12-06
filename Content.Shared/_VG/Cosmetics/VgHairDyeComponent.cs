using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cosmetics;

/// <summary>
///     vg13 /obj/item/weapon/hair_dye (cosmetics.dm): a can of dye in a random colour, set with its dial in hand. Used
///     on someone it colours their hair, or their facial hair when aimed at the mouth, unless something worn covers it;
///     doing someone else takes two seconds. See <see cref="VgHairDyeSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgHairDyeComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public enum VgHairDyeUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgHairDyeColorMessage(Color color) : BoundUserInterfaceMessage
{
    public readonly Color Color = color;
}

[Serializable, NetSerializable]
public sealed partial class VgHairDyeDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public bool Facial;
}
