using Content.Server.Decals;
using Content.Server.Popups;
using Content.Shared.Interaction;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Botany;

/// <summary>
///     vg13 /obj/item/weapon/featherduster: dusting a floor next to you clears its light mess (vg13 iscleanaway()
///     effects; here SS14's cleanable decals), once every half second.
/// </summary>
[RegisterComponent]
public sealed partial class VgFeatherDusterComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/Fluids/slosh.ogg", AudioParams.Default.WithVolume(-8f));
}

public sealed class VgFeatherDusterSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private Content.Shared._VG.Combat.VgCombatSystem _combat = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFeatherDusterComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<VgFeatherDusterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        var coords = args.Target is { } target ? _transform.GetMoverCoordinates(target) : args.ClickLocation;
        if (_transform.GetGrid(coords) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        args.Handled = true;
        var tile = _map.TileIndicesFor(gridUid, grid, coords);
        var bounds = new Box2(tile * grid.TileSize, (tile + 1) * grid.TileSize);
        foreach (var decal in _decals.GetDecalsIntersecting(gridUid, bounds))
        {
            if (decal.Decal.Cleanable)
                _decals.RemoveDecal(gridUid, decal.Index);
        }

        _popup.PopupEntity(Loc.GetString("vg-feather-duster-dust-others", ("user", args.User)), args.User,
            Robust.Shared.Player.Filter.PvsExcept(args.User), true);
        _popup.PopupEntity(Loc.GetString("vg-feather-duster-dust"), args.User, args.User);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _combat.DelayNextAttack(args.User, TimeSpan.FromSeconds(0.5));
    }
}
