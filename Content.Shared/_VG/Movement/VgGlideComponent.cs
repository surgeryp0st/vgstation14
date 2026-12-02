using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     BYOND glide: the thing is already on its new tile, but is drawn sliding there from where it was. The server sets
///     the slide when it moves the thing; the client (<c>VgGlideSystem</c>) draws it, and only it: where the slide says
///     the thing is, whatever the engine's own position interpolation is doing.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgGlideComponent : Component
{
    /// <summary>
    ///     Where the slide ends: the position the thing was moved to, in <see cref="Parent"/>'s coordinates.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 To;

    /// <summary>
    ///     What <see cref="To"/> is relative to. A thing that has since been moved to another parent isn't on this slide.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Parent;

    /// <summary>
    ///     Where it is drawn when the slide starts, from <see cref="To"/>, in the parent's coordinates.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 Offset;

    /// <summary>
    ///     Server time the slide started (the tick the thing moved).
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    /// <summary>
    ///     vg13 glide_size, as the time the slide takes: the mover's step delay.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration;

    /// <summary>
    ///     Client: <see cref="Start"/> in the client's real time, on the steady server-to-client clock mapping, so
    ///     back-to-back slides join up exactly however the states that carry them arrive.
    /// </summary>
    [ViewVariables]
    public TimeSpan ClientStartReal;

    /// <summary>
    ///     Client: the <see cref="Start"/> that <see cref="ClientStartReal"/> was worked out for.
    /// </summary>
    [ViewVariables]
    public TimeSpan MappedStart = TimeSpan.MinValue;

    /// <summary>
    ///     Client: the slide before this one (its end, start offset, real start and length). A slide whose state arrives
    ///     before it's due to start leaves the one before it to finish first.
    /// </summary>
    [ViewVariables]
    public Vector2 PrevTo;

    [ViewVariables]
    public Vector2 PrevOffset;

    [ViewVariables]
    public TimeSpan PrevStartReal;

    [ViewVariables]
    public TimeSpan PrevDuration;

    /// <summary>
    ///     Client: the current slide as mapped (copies of the networked fields, kept to become the previous slide).
    /// </summary>
    [ViewVariables]
    public Vector2 SlideTo;

    [ViewVariables]
    public Vector2 SlideOffset;

    [ViewVariables]
    public TimeSpan SlideDuration;

    /// <summary>
    ///     Client: the sprite offset as other code left it, and as the slide last set it, so the slide adds to it.
    /// </summary>
    [ViewVariables]
    public Vector2 SpriteBase;

    [ViewVariables]
    public Vector2 SpriteWritten;

    [ViewVariables]
    public bool Drawn;

    /// <summary>
    ///     Client: how far the local player's view is shifted along with their slide, in world coordinates.
    /// </summary>
    [ViewVariables]
    public Vector2 EyeOffset;

    /// <summary>
    ///     Client: how far from where it really is the thing is drawn this frame, in world coordinates, for what
    ///     follows the sprite (speech bubbles, status icons).
    /// </summary>
    [ViewVariables]
    public Vector2 WorldOffset;
}
