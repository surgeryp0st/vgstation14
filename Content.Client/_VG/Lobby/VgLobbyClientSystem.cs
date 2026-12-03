using Content.Shared._VG.Lobby;

namespace Content.Client._VG.Lobby;

/// <summary>
///     Holds the last <see cref="VgLobbyStateEvent"/> for the lobby screen.
/// </summary>
public sealed class VgLobbyClientSystem : EntitySystem
{
    public VgLobbyStateEvent? State { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VgLobbyStateEvent>(ev => State = ev);
        SubscribeNetworkEvent<VgJobTableEvent>(ev => JobTableReceived?.Invoke(ev));
    }

    public event Action<VgJobTableEvent>? JobTableReceived;

    public void RequestJobTable(bool prediction)
    {
        RaiseNetworkEvent(new VgJobTableRequestEvent(prediction));
    }

    public void Request()
    {
        RaiseNetworkEvent(new VgLobbyRequestEvent());
    }
}
