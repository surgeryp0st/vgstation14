using Content.Shared._VG.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Movement;

/// <summary>
///     BYOND-style network timing. SS14's defaults hold server states back (to ease transforms between them, plus a
///     jitter buffer) and run the client ahead of the server, all so that prediction can hide the delay. Nothing spatial
///     is predicted here (docs/_VG/port-decisions.md), so all of it showed as input lag: 215 ms from a key press to the
///     step on a local server. vg13 slides do the smoothing (<see cref="VgGlideSystem"/>), so each state is drawn as
///     soon as it arrives, as BYOND does: 85 ms.
/// </summary>
/// <remarks>
///     Measured: the server applies movement input on the tick it arrives (the client's run-ahead matches the trip),
///     so the engine's input scheduling needs no change. SS14's own physics-moved things (projectiles, thrown items,
///     shuttles) are drawn at the tick rate without easing.
/// </remarks>
public sealed class VgNetTimingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>
    ///     Bump to move every client over to changed values once more.
    /// </summary>
    private const int Version = 2;

    // No easing between states (engine default on), no jitter buffer (default 2; a late state only delays a vg13 slide
    // a little), no Windows lag bias (default 16 ms, a whole extra tick even on a local server). The engine's one tick of
    // run-ahead stays: without it about half of all input reached the server a tick late, so predicted clicks (a punch,
    // its tick-seeded roll) ran on another tick than the server's and showed a different outcome than the server's.
    private const bool Interp = false;
    private const int BufferSize = 0;
    private const int TickBias = 1;
    private const float LagBias = 0f;

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OverrideDefault(CVars.NetInterp, Interp);
        _cfg.OverrideDefault(CVars.NetBufferSize, BufferSize);
        _cfg.OverrideDefault(CVars.NetPredictTickBias, TickBias);
        _cfg.OverrideDefault(CVars.NetPredictLagBias, LagBias);

        // These are archived, so a config saved with SS14's values keeps them over a new default: move it over once,
        // and leave any change the player makes after that.
        if (_cfg.GetCVar(VgCCVars.NetTimingVersion) >= Version)
            return;

        _cfg.SetCVar(CVars.NetInterp, Interp);
        _cfg.SetCVar(CVars.NetBufferSize, BufferSize);
        _cfg.SetCVar(CVars.NetPredictTickBias, TickBias);
        _cfg.SetCVar(CVars.NetPredictLagBias, LagBias);
        _cfg.SetCVar(VgCCVars.NetTimingVersion, Version);
    }
}
