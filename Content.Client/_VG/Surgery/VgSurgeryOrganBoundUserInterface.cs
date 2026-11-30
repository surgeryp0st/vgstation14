using Content.Shared._VG.Surgery;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Surgery;

/// <summary>
///     The surgeon picks the organ for the step they started; the choices come from their own pending step.
/// </summary>
public sealed class VgSurgeryOrganBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IPlayerManager _player = default!;

    private VgSurgeryOrganMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<VgSurgeryOrganMenu>();
        if (_player.LocalEntity is { } user)
            _menu.SetOrgans(EntMan.System<VgSurgerySystem>().PendingOrganChoices(user));

        _menu.OnOrganChosen += organ => SendPredictedMessage(new VgSurgeryOrganMessage(organ));
    }
}
