using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 Cream-Master Deluxe menu (icecreamvat.dm attack_hand()).</summary>
public sealed class VgIcecreamVatBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgIcecreamVatWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgIcecreamVatWindow>();
        _window.Act += (action, reagent, amount) => SendMessage(new VgIcecreamVatMessage(action, reagent, amount));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgIcecreamVatState cast)
            _window?.Update(cast);
    }
}

public sealed class VgIcecreamVatWindow : VgBrowserWindow
{
    public event Action<VgIcecreamVatAction, string?, float>? Act;

    public VgIcecreamVatWindow() : base(new Vector2(700, 400))
    {
        Title = Loc.GetString("vg-icecream-title");
    }

    private void Do(VgIcecreamVatAction action, string? reagent = null, float amount = 0) => Act?.Invoke(action, reagent, amount);

    public void Update(VgIcecreamVatState state)
    {
        Page.RemoveAllChildren();
        if (state.HasBeaker)
        {
            Page.AddChild(Link(Loc.GetString("vg-icecream-ui-eject"), () => Do(VgIcecreamVatAction.Eject)));
            if (state.Beaker.Count == 0)
            {
                Page.AddChild(Html(Loc.GetString("vg-icecream-ui-empty")));
                Page.AddChild(Rule());
            }
            else
            {
                Page.AddChild(Html(Loc.GetString("vg-icecream-ui-container-has")));
                foreach (var r in state.Beaker)
                    Page.AddChild(ReagentRow(r, VgIcecreamVatAction.Add));
            }
        }
        else
        {
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-no-container")));
        }

        Page.AddChild(Html(Loc.GetString("vg-icecream-ui-will-add")));
        if (state.ToAdd.Count == 0)
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-no-reagents")));
        foreach (var r in state.ToAdd)
            Page.AddChild(ReagentRow(r, VgIcecreamVatAction.Remove));

        Page.AddChild(Html(Loc.GetString("vg-icecream-ui-contains")));
        if (state.Vat.Count == 0)
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-refill")));
        foreach (var r in state.Vat)
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-vat-line", ("amount", MathF.Round(r.Quantity - 1, 2)), ("name", r.Name))));

        // vg13 showToppings().
        if (state.ToAddVolume <= 30)
        {
            Page.AddChild(Rule());
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-fillings")));
            Page.AddChild(Link(Loc.GetString("vg-icecream-ui-soda"), () => Do(VgIcecreamVatAction.Soda)));
            Page.AddChild(Link(Loc.GetString("vg-icecream-ui-alcohol"), () => Do(VgIcecreamVatAction.Alcohol)));
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-finish")));
            Page.AddChild(Link(Loc.GetString("vg-icecream-ui-cream"), () => Do(VgIcecreamVatAction.Cream)));
            Page.AddChild(Link(Loc.GetString("vg-icecream-ui-ice"), () => Do(VgIcecreamVatAction.Ice)));
            Page.AddChild(Html(Loc.GetString("vg-icecream-ui-dispense")));
        }
        Page.AddChild(Link(Loc.GetString("vg-icecream-ui-cup"), () => Do(VgIcecreamVatAction.Cup)));
        Page.AddChild(Link(Loc.GetString("vg-icecream-ui-cone"), () => Do(VgIcecreamVatAction.Cone)));
    }

    private Control ReagentRow(VgIcecreamReagent r, VgIcecreamVatAction action)
    {
        var id = r.Id;
        return Row(
            Html(Loc.GetString("vg-icecream-ui-line", ("amount", MathF.Round(r.Quantity, 2)), ("name", r.Name))),
            Link("(5)", () => Do(action, id, 5)),
            Link("(10)", () => Do(action, id, 10)),
            Link("(15)", () => Do(action, id, 15)),
            Link(Loc.GetString("vg-icecream-ui-all"), () => Do(action, id)));
    }
}

/// <summary>vg13 icecream update_icon(): an "icecream_color" layer in its reagents' colour.</summary>
public sealed class VgIcecreamVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_icecream";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgIcecreamComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgIcecreamComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgIcecreamComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var ent = (uid, sprite);
        if (!_sprite.LayerMapTryGet(ent, Key, out var layer, false))
        {
            layer = _sprite.AddRsiLayer(ent, "icecream_color");
            _sprite.LayerMapSet(ent, Key, layer);
        }
        _sprite.LayerSetColor(ent, layer, comp.Color);
    }
}
