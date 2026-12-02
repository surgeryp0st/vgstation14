using Robust.Shared.Serialization;

namespace Content.Shared._VG.Lobby;

/// <summary>
///     Asks for what vg13's lobby shows: the title screen, the game mode and who's in the lobby.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgLobbyRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class VgLobbyStateEvent(string? splash, string mode, List<VgLobbyPlayer> players) : EntityEventArgs
{
    public readonly string? Splash = splash;
    public readonly string Mode = mode;

    /// <summary>
    ///     Everyone waiting for the round to start; empty once it has.
    /// </summary>
    public readonly List<VgLobbyPlayer> Players = players;
}

[Serializable, NetSerializable]
public readonly record struct VgLobbyPlayer(string Name, bool Ready);
