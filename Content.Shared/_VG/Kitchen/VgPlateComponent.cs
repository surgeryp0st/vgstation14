using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/trash/plate (customizables.dm): plates stack up to 10 (the ones on top are held in
///     <see cref="Container"/>), get cleaned with soap, smash 70% of the time when thrown, and keep the colour of what
///     was eaten off them. A snack put on one makes "something on a plate" (<see cref="VgCustomizableStarterComponent"/>);
///     on a stack, the dish takes the top plate and goes in your hands. Server-side; the client draws the stack.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPlateComponent : Component
{
    [DataField]
    public string Container = "vg_plates";

    [DataField, AutoNetworkedField]
    public bool Clean;

    /// <summary>vg13 trash_color: the filling colour of what was eaten off it, drawn as "plate-remains".</summary>
    [DataField, AutoNetworkedField]
    public Color? TrashColor;

    /// <summary>vg13 new_stack: plates mapped on top of it.</summary>
    [DataField]
    public int NewStack;

    /// <summary>vg13 plates: how the plates on top look, bottom first.</summary>
    [DataField, AutoNetworkedField]
    public List<VgPlateLayer> Stacked = new();

    /// <summary>vg13 caps a stack at 10 plates.</summary>
    [DataField]
    public int MaxStack = 10;
}

[Serializable, NetSerializable, DataDefinition]
public sealed partial class VgPlateLayer
{
    [DataField]
    public bool Clean;

    [DataField]
    public Color? TrashColor;
}
