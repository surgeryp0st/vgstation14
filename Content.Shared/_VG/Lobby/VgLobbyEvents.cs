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

/// <summary>
///     Asks for vg13's late join table (new_player.dm LateChoices()) or its Manifest Prediction (ViewPrediction()).
/// </summary>
[Serializable, NetSerializable]
public sealed class VgJobTableRequestEvent(bool prediction) : EntityEventArgs
{
    public readonly bool Prediction = prediction;
}

[Serializable, NetSerializable]
public sealed class VgJobTableEvent(bool prediction, List<VgJobCount> jobs) : EntityEventArgs
{
    public readonly bool Prediction = prediction;
    public readonly List<VgJobCount> Jobs = jobs;
}

/// <summary>
///     For the prediction, <see cref="Quantity"/> is the ready players with the job as their high preference; for late
///     joining, those who hold it, and <see cref="Active"/> those of them who aren't away.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct VgJobCount(string Job, int Quantity, int Active);
