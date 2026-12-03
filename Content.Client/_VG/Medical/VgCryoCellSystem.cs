using System.Numerics;
using Content.Shared._VG.Medical;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13 cryo cell visuals: the pod, its glass lid drawn over the occupant (a client-side entity, since one sprite
///     has one draw depth), the health monitor and "no mix" light, and the occupant floating 20 pixels up, bobbing.
/// </summary>
public sealed class VgCryoCellSystem : SharedVgCryoCellSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private const string LidPrototype = "VgCryoCellLid";

    /// <summary>
    ///     vg13 handle_update_icon(): <c>occupant.pixel_y = 20</c>.
    /// </summary>
    private const float FloatHeight = 20f / 32f;

    private readonly Dictionary<EntityUid, EntityUid> _lids = new();
    private readonly Dictionary<EntityUid, Vector2> _previousOffsets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCryoCellComponent, ComponentShutdown>(OnCellShutdown);
        SubscribeLocalEvent<VgCryoCellComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<VgInsideCryoCellComponent, ComponentStartup>(OnInsideStartup);
        SubscribeLocalEvent<VgInsideCryoCellComponent, ComponentShutdown>(OnInsideShutdown);
    }

    private void OnCellShutdown(Entity<VgCryoCellComponent> ent, ref ComponentShutdown args)
    {
        if (_lids.Remove(ent, out var lid))
            QueueDel(lid);
    }

    private void OnAppearanceChange(Entity<VgCryoCellComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        var sprite = (ent.Owner, args.Sprite);
        _appearance.TryGetData<bool>(ent, VgCryoCellVisuals.On, out var on, args.Component);
        _sprite.LayerSetRsiState(sprite, VgCryoCellLayers.Base, on ? "pod1" : "pod0");

        _appearance.TryGetData<bool>(ent, VgCryoCellVisuals.NoMix, out var noMix, args.Component);
        _sprite.LayerSetVisible(sprite, VgCryoCellLayers.NoMix, noMix);

        _appearance.TryGetData<string>(ent, VgCryoCellVisuals.Monitor, out var monitor, args.Component);
        if (string.IsNullOrEmpty(monitor))
        {
            _sprite.LayerSetVisible(sprite, VgCryoCellLayers.Monitor, false);
        }
        else
        {
            _sprite.LayerSetRsiState(sprite, VgCryoCellLayers.Monitor, monitor);
            _sprite.LayerSetVisible(sprite, VgCryoCellLayers.Monitor, true);
        }

        UpdateLid(ent);
    }

    /// <summary>
    ///     vg13 <c>glass.icon_state = "lid[on]"</c>.
    /// </summary>
    private void UpdateLid(EntityUid cell)
    {
        if (!_lids.TryGetValue(cell, out var lid) || !TryComp<SpriteComponent>(lid, out var sprite))
            return;

        _appearance.TryGetData<bool>(cell, VgCryoCellVisuals.On, out var on);
        _sprite.LayerSetRsiState((lid, sprite), 0, on ? "lid1" : "lid0");
    }

    private void OnInsideStartup(Entity<VgInsideCryoCellComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _previousOffsets[ent] = sprite.Offset;
    }

    private void OnInsideShutdown(Entity<VgInsideCryoCellComponent> ent, ref ComponentShutdown args)
    {
        if (_previousOffsets.Remove(ent, out var offset) && TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetOffset((ent, sprite), offset);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var cells = EntityQueryEnumerator<VgCryoCellComponent>();
        while (cells.MoveNext(out var cell, out _))
        {
            if (_lids.ContainsKey(cell))
                continue;

            _lids[cell] = Spawn(LidPrototype, new EntityCoordinates(cell, Vector2.Zero));
            UpdateLid(cell);
        }

        var time = (float) _timing.RealTime.TotalSeconds;
        var query = EntityQueryEnumerator<VgInsideCryoCellComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
        {
            _sprite.SetOffset((uid, sprite), new Vector2(0, FloatHeight + Bob(time) / 32f));
        }
    }

    /// <summary>
    ///     vg13 submerge_anim(): up 2 pixels over 0.7 s, hold, back down over 0.7 s, hold; every 2.8 seconds.
    /// </summary>
    private static float Bob(float time)
    {
        var t = time % 2.8f;
        return t switch
        {
            < 0.7f => 2 * t / 0.7f,
            < 1.4f => 2,
            < 2.1f => 2 - 2 * (t - 1.4f) / 0.7f,
            _ => 0,
        };
    }
}
