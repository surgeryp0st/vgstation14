using Content.Shared._VG.Cosmetics;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Cosmetics;

/// <summary>vg13 hair_dye attack_self(): "Choose the dye's color:".</summary>
public sealed class VgHairDyeBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("vg-hair-dye-color-select");
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, MinWidth = 300 };
        box.AddChild(new Label { Text = Loc.GetString("vg-hair-dye-choose") });
        var sliders = new ColorSelectorSliders { SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv };
        if (EntMan.TryGetComponent<VgHairDyeComponent>(Owner, out var dye))
            sliders.Color = dye.Color;
        box.AddChild(sliders);
        var ok = new Button { Text = Loc.GetString("vg-hair-dye-ok") };
        ok.OnPressed += _ =>
        {
            SendMessage(new VgHairDyeColorMessage(sliders.Color));
            Close();
        };
        box.AddChild(ok);
        _window.Contents.AddChild(box);
    }
}

/// <summary>vg13 hair_dye update_icon(): the dye's colour on its overlay.</summary>
public sealed class VgHairDyeVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgHairDyeComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgHairDyeComponent, ComponentStartup>((uid, comp, _) => Update((uid, comp)));
    }

    private void Update(Entity<VgHairDyeComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !_sprite.LayerMapTryGet((ent, sprite), "dye", out var layer, false))
            return;
        _sprite.LayerSetColor((ent, sprite), layer, ent.Comp.Color);
    }
}
