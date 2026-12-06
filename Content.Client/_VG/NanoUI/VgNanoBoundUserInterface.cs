using Content.Shared._VG.NanoUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// The client end of a machine's NanoUI (<c>enum.VgNanoUiKey.Key</c>): asks for the data when it
/// opens, applies each update, and sends the window's actions.
/// </summary>
[UsedImplicitly]
public sealed class VgNanoBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgNanoWindow? _window;

    public VgNanoWindow? Window => _window;
    private VgNanoValue _data = VgNanoValue.Map(new Dictionary<string, VgNanoValue>());

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgNanoWindow>();
        _window.View.OnAction += (action, args) => SendMessage(new VgNanoActionMessage(action, args));
        SendMessage(new VgNanoRequestMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not VgNanoUpdateMessage update || _window == null)
            return;

        if (update.Full != null)
            _data = update.Full;
        else if (update.Patches != null)
            _data = VgNanoDiff.Apply(_data, update.Patches);

        _window.Apply(update, _data);
    }
}
