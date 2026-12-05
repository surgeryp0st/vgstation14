namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13 /obj/structure/closet initialize(): a closet that starts closed takes everything loose on its tile when the
///     round starts (take_contents()), so mapped items lying under it end up inside. Closets built later don't.
/// </summary>
[RegisterComponent]
public sealed partial class VgTakeContentsComponent : Component;
