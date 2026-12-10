using Content.Shared._VG.VGUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._VG.VGUI;

/// <summary>
/// The client end of a machine's VGUI window (<c>enum.VgUiKey.Key</c>): asks for the data when it
/// opens, applies each update, and sends the window's actions.
/// </summary>
[UsedImplicitly]
public sealed class VgUiBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgUiWindow? _window;

    public VgUiWindow? Window => _window;
    private VgUiValue _data = VgUiValue.Map(new Dictionary<string, VgUiValue>());

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgUiWindow>();
        _window.View.OnAction += (action, args) => SendMessage(new VgUiActionMessage(action, args));
        SendMessage(new VgUiRequestMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not VgUiUpdateMessage update || _window == null)
            return;

        if (update.Full != null)
            _data = update.Full;
        else if (update.Patches != null)
            _data = VgUiDiff.Apply(_data, update.Patches);

        _window.Apply(update, _data);
    }
}
