using Content.Shared._VG.Kitchen.SmartFridge;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Kitchen.SmartFridge;

public sealed class VgSmartFridgeBoundUserInterface : BoundUserInterface
{
    private VgSmartFridgeWindow? _window;

    public VgSmartFridgeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgSmartFridgeWindow>();
        _window.Title = Loc.GetString("vg-smartfridge-ui-title", ("fridge", EntMan.GetComponent<MetaDataComponent>(Owner).EntityName));
        _window.OnVend += (pile, amount) => SendMessage(new VgSmartFridgeVendMessage(pile, amount));
        _window.OnShelf += (pile, up) => SendMessage(new VgSmartFridgeShelfMessage(pile, up));
        Refresh();
    }

    public void Refresh()
    {
        if (_window == null || !EntMan.TryGetComponent(Owner, out VgSmartFridgeComponent? fridge))
            return;
        _window.Populate(fridge.Piles, fridge.Fullness);
    }
}

/// <summary>Refreshes an open smartfridge window when its piles change.</summary>
public sealed class VgSmartFridgeSystem : EntitySystem
{
    [Dependency] private Robust.Client.GameObjects.UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSmartFridgeComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<VgSmartFridgeComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_ui.TryGetOpenUi<VgSmartFridgeBoundUserInterface>(ent.Owner, VgSmartFridgeUiKey.Key, out var bui))
            bui.Refresh();
    }
}
