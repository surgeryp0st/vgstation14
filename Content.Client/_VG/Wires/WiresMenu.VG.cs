using System.Numerics;
using Content.Shared.Wires;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Wires.UI;

/// <summary>
///     vg13's "Attach Assembly" / "Detach Assembly" link (code/datums/wires/wires.dm), as a small button above each
///     wire showing the assembly on it.
/// </summary>
public sealed partial class WiresMenu
{
    private Control VgWithAssemblyButton(Control wireControl, ClientWire wire)
    {
        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Bottom,
            SeparationOverride = 2,
        };

        var button = new Button
        {
            MinSize = new Vector2(20, 20),
            SetSize = new Vector2(20, 20),
            HorizontalAlignment = HAlignment.Center,
            ToolTip = Loc.GetString(wire.VgAssembly == null ? "vg-wire-assembly-attach" : "vg-wire-assembly-detach"),
            StyleClasses = { "OpenBoth" },
        };
        if (wire.VgAssembly is { } proto)
        {
            var view = new EntityPrototypeView
            {
                SetSize = new Vector2(16, 16),
                Scale = new Vector2(0.5f, 0.5f),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };
            view.SetPrototype(proto);
            button.AddChild(view);
        }
        else
        {
            button.Text = "+";
        }

        var id = wire.Id;
        button.OnPressed += _ => OnVgAssembly?.Invoke(id);

        box.AddChild(button);
        box.AddChild(wireControl);
        return box;
    }
}
