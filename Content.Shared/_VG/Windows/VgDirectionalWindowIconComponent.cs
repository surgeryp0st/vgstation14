using Robust.Shared.GameStates;

namespace Content.Shared._VG.Windows;

/// <summary>
///     vg13 directional window icons (window.dm relativewall()): the icon state is <see cref="Base"/> + the junction,
///     the dirs of windows facing the same way beside it along its edge, cut at the corners where another window
///     stands on its tile facing across it (vg13's cmask, pre-blended into "[base][junction]-c[mask]" states).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDirectionalWindowIconComponent : Component
{
    [DataField(required: true)]
    public string Base = "rwindow";

    /// <summary>Whether the icon has vg13's "-c[mask]" corner states (reinforced ones do; plain glass doesn't).</summary>
    [DataField]
    public bool Corners = true;
}
