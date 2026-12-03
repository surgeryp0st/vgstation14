using System.Numerics;
using Content.Shared._VG.Furniture;
using Content.Shared.Clothing;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._VG.Furniture;

/// <summary>
///     vg13 coatrack update_icon(): "coat-[icon_state]" for the coat, and the hat's worn sprite turned 90 degrees and
///     moved 9 px left and 6 px up, on the hook.
/// </summary>
public sealed class VgCoatRackVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string SuitLayer = "coatrack-suit";
    private const string HatLayer = "coatrack-hat";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCoatRackComponent, AppearanceChangeEvent>((uid, comp, _) => Draw(uid));
        SubscribeLocalEvent<VgCoatRackComponent, EntInsertedIntoContainerMessage>((uid, comp, _) => Draw(uid));
        SubscribeLocalEvent<VgCoatRackComponent, EntRemovedFromContainerMessage>((uid, comp, _) => Draw(uid));
    }

    private void Draw(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent?> ent = (uid, sprite);

        // The coat.
        _appearance.TryGetData<string>(uid, VgCoatRackVisuals.Suit, out var suit);
        if (_sprite.LayerMapTryGet(ent, SuitLayer, out var suitLayer, false))
        {
            _sprite.LayerSetVisible(ent, suitLayer, !string.IsNullOrEmpty(suit));
            if (!string.IsNullOrEmpty(suit))
                _sprite.LayerSetRsiState(ent, suitLayer, $"coat-{suit}");
        }

        // The hat: its worn layers, on their side.
        for (var i = 0; _sprite.RemoveLayer(ent, $"{HatLayer}-{i}", false); i++)
        {
        }
        if (!_container.TryGetContainer(uid, VgCoatRackComponent.HatContainer, out var container) ||
            container.ContainedEntities.Count == 0)
            return;

        var ev = new GetEquipmentVisualsEvent(uid, "head");
        RaiseLocalEvent(container.ContainedEntities[0], ev);
        var n = 0;
        foreach (var (_, data) in ev.Layers)
        {
            var index = _sprite.AddLayer(ent, data, null);
            _sprite.LayerMapSet(ent, $"{HatLayer}-{n++}", index);
            _sprite.LayerSetRotation(ent, index, Angle.FromDegrees(-90));
            _sprite.LayerSetOffset(ent, index, new Vector2(-9f, 6f) / 32f);
        }
    }
}
