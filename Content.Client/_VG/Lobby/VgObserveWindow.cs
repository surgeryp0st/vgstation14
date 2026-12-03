using Robust.Client.Console;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Lobby;

/// <summary>
///     vg13's Yes/No alert before observing (new_player.dm Topic "observe").
/// </summary>
public sealed class VgObserveWindow : DefaultWindow
{
    public VgObserveWindow()
    {
        Title = Loc.GetString("vg-lobby-observe-title");

        var yes = new Button { Text = Loc.GetString("vg-lobby-yes"), MinWidth = 80 };
        var no = new Button { Text = Loc.GetString("vg-lobby-no"), MinWidth = 80 };
        yes.OnPressed += _ =>
        {
            IoCManager.Resolve<IClientConsoleHost>().ExecuteCommand("observe");
            Close();
        };
        no.OnPressed += _ => Close();

        var buttons = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            SeparationOverride = 10,
        };
        buttons.AddChild(yes);
        buttons.AddChild(no);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 10 };
        body.AddChild(new Label { Text = Loc.GetString("vg-lobby-observe-confirm"), Margin = new Thickness(10) });
        body.AddChild(buttons);
        ContentsContainer.AddChild(body);
    }
}
