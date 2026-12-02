using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Movement;

/// <summary>
///     BYOND-style network timing. SS14's defaults buffer server states and run the client ahead of the server so that
///     prediction can hide the delay; nothing spatial is predicted here (docs/_VG/port-decisions.md), so all of it
///     showed as input lag (about 7 ticks, 215 ms, from a key press to the step on a local server). These defaults
///     trim it: no extra state buffer beyond the engine's own interpolation, and no run-ahead bias, so input reaches
///     the server's next tick and its result is drawn as soon as it can be. A player can still set them in the
///     client config.
/// </summary>
public sealed class VgNetTimingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Engine default 2: states held back on top of interpolation's, against jitter. Late states only delay a
        // vg13 slide a little (VgGlideSystem), so none are held back.
        _cfg.OverrideDefault(CVars.NetBufferSize, 0);

        // Engine default 1: an extra tick of run-ahead for prediction.
        _cfg.OverrideDefault(CVars.NetPredictTickBias, 0);

        // Engine default 16 ms on Windows, which rounds up to a whole extra tick even on a local server.
        _cfg.OverrideDefault(CVars.NetPredictLagBias, 0f);
    }
}
