using Content.Shared._VG.Security;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Security;

/// <summary>vg13 tape icons: a roll's "[icon_base]_start"/"_stop", a length's h, v or door state.</summary>
public sealed class VgTapeVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTapeRollComponent, ComponentStartup>((uid, comp, _) => Draw(uid, $"{comp.IconBase}_{(comp.Placing ? "stop" : "start")}"));
        SubscribeLocalEvent<VgTapeRollComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Draw(uid, $"{comp.IconBase}_{(comp.Placing ? "stop" : "start")}"));
        SubscribeLocalEvent<VgTapeComponent, ComponentStartup>((uid, comp, _) => DrawTape(uid, comp));
        SubscribeLocalEvent<VgTapeComponent, AfterAutoHandleStateEvent>((uid, comp, _) => DrawTape(uid, comp));
    }

    private void DrawTape(EntityUid uid, VgTapeComponent comp)
    {
        if (comp.IconState.Length > 0)
            Draw(uid, comp.IconState);
    }

    private void Draw(EntityUid uid, string state)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.LayerSetRsiState((uid, sprite), 0, state);
    }
}
