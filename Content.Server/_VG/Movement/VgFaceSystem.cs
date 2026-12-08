using Content.Shared._VG.Input;
using Content.Shared._VG.Movement;
using Robust.Shared.Input.Binding;

namespace Content.Server._VG.Movement;

/// <summary>
///     vg13's northface, southface, eastface and westface verbs (Ctrl + an arrow key): turns the mob that way, or the
///     chair it sits in (<see cref="VgTileMovementSystem.DirectionFace"/>). Facing is the server's, like every move.
/// </summary>
public sealed partial class VgFaceSystem : EntitySystem
{
    [Dependency] private VgTileMovementSystem _tile = default!;

    public override void Initialize()
    {
        base.Initialize();

        var binds = CommandBinds.Builder;
        foreach (var (function, dir) in VgKeyFunctions.Faces)
        {
            binds.Bind(function, InputCmdHandler.FromDelegate(session =>
            {
                if (session?.AttachedEntity is { } uid)
                    _tile.DirectionFace(uid, dir);
            }, handle: false, outsidePrediction: false));
        }

        binds.Register<VgFaceSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        CommandBinds.Unregister<VgFaceSystem>();
    }
}
