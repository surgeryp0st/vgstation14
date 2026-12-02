using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     BYOND glide: the thing is already on its new tile, but is drawn sliding there from where it was. The client draws
///     the slide (<c>VgGlideSystem</c>); this is the slide in progress.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgGlideComponent : Component
{
    /// <summary>
    ///     Where it is drawn when the slide starts, from where it really is, in its parent's (the grid's) coordinates.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 Offset;

    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    /// <summary>
    ///     vg13 glide_size, as the time the slide takes: a tile at 32 / glide_size world ticks.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration;

    /// <summary>
    ///     When the client saw this slide start. Slides of things the client doesn't predict start when their state
    ///     arrives, not when the server started them, or a laggy client would see them already half done.
    /// </summary>
    [ViewVariables]
    public TimeSpan ClientStart;

    /// <summary>
    ///     Client: <see cref="ClientStart"/> in real time. The slide is drawn against the real clock from when it
    ///     was first seen, so game time shifting as server states are applied and re-predicted doesn't move it.
    /// </summary>
    [ViewVariables]
    public TimeSpan ClientStartReal;

    /// <summary>
    ///     Client: the newest <see cref="Start"/> the client has drawn. Older starts in server states are the server
    ///     catching up with what was predicted, not new slides.
    /// </summary>
    [ViewVariables]
    public TimeSpan SeenStart;

    /// <summary>
    ///     Client: a slide came in a server state and starts on the next frame drawn.
    /// </summary>
    [ViewVariables]
    public bool Pending;

    /// <summary>
    ///     Client: the tick the newest slide's state arrived on. A transform lerp the engine started after it is a move
    ///     whose slide hasn't arrived yet.
    /// </summary>
    [ViewVariables]
    public Robust.Shared.Timing.GameTick ReceivedTick;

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
