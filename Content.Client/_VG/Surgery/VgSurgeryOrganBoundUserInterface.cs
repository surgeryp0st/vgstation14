using Content.Shared._VG.Surgery;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Surgery;

/// <summary>
///     The surgeon picks the organ for the step they started; the choices come from their own pending step.
/// </summary>
public sealed partial class VgSurgeryOrganBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IClyde _clyde = default!;

    private VgSurgeryOrganMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<VgSurgeryOrganMenu>();
        if (_player.LocalEntity is { } user)
            _menu.SetOrgans(EntMan.System<VgSurgerySystem>().PendingOrganChoices(user));

        _menu.OnOrganChosen += organ => SendPredictedMessage(new VgSurgeryOrganMessage(organ));
        // Over the patient you clicked, as SS14's other radial menus open.
        _menu.OpenCenteredAt(_input.MouseScreenPosition.Position / _clyde.ScreenSize);
    }
}
