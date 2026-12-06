namespace Content.Shared._VG.Telepathy;

/// <summary>
///     vg13 M_REMOTE_VIEW (/spell/targeted/remoteobserve): see through the eyes of anyone whose voice you've heard or
///     whom you've examined. Server-side state; added and removed by the remote viewing gene.
/// </summary>
[RegisterComponent]
public sealed partial class VgRemoteViewComponent : Component
{
    /// <summary>vg13 <c>mind.heard_before</c>, by the name they had then.</summary>
    [ViewVariables]
    public Dictionary<string, EntityUid> HeardBefore = new();

    /// <summary>vg13 remoteview_target: whose eyes we see through.</summary>
    [ViewVariables]
    public EntityUid? Viewing;
}
