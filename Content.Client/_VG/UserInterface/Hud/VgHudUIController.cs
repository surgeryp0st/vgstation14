using System.Numerics;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     vg13's human HUD (code/_onclick/hud/human.dm): the inventory slots, hands and swap buttons at vg13's screen_locs
///     over the game view, in place of SS14's hotbar row and inventory popup. SS14's controllers still make and run the
///     slot and hand buttons; this only moves them. The combat controls are placed by
///     <see cref="Content.Client._VG.Combat.VgCombatUIController"/>.
/// </summary>
public sealed partial class VgHudUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    [Dependency] private IPlayerManager _player = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;

    public static readonly ResPath ScreenRsi = new("/Textures/_VG/mob/screen1_Midnight.rsi");

    /// <summary>vg13's screen_locs (_defines.dm) for SS14's inventory slots.</summary>
    private static readonly Dictionary<string, string> SlotLocs = new()
    {
        ["shoes"] = "WEST+1:8,SOUTH:5",
        ["jumpsuit"] = "WEST:6,SOUTH+1:7",
        ["outerClothing"] = "WEST+1:8,SOUTH+1:7",
        ["gloves"] = "WEST+2:10,SOUTH+1:7",
        ["eyes"] = "WEST:6,SOUTH+2:9",
        ["mask"] = "WEST+1:8,SOUTH+2:9",
        ["ears"] = "WEST+2:10,SOUTH+2:9",
        ["head"] = "WEST+1:8,SOUTH+3:11",
        ["neck"] = "WEST+2:10,SOUTH+3:11", // SS14's; vg13 has no neck slot, so it goes beside the head
        ["suitstorage"] = "WEST+2:10,SOUTH:5",
        ["id"] = "WEST+3:12,SOUTH:5",
        ["belt"] = "WEST+4:14,SOUTH:5",
        ["back"] = "CENTER-2:14,SOUTH:5",
        ["pocket1"] = "CENTER+1:18,SOUTH:5",
        ["pocket2"] = "CENTER+2:20,SOUTH:5",
    };

    /// <summary>Slots in no group are vg13's "other" ones, which the inventory toggle shows and hides.</summary>
    private const string OtherGroup = "Default";

    private static readonly string[] SlotGroups = { OtherGroup, "MainHotbar", "SecondHotbar" };

    private InventoryUIController? _inventory;

    public VgHudLayout? Layout { get; private set; }
    private readonly List<VgHudSlotContainer> _containers = new();
    private readonly List<SlotControl> _otherSlots = new();
    private Control? _hotbarRow;
    private HotbarGui? _hotbar;
    private float _hotbarMargin;
    private InventoryGui? _inventoryGui;
    private HandsContainer? _hands;
    private VgScreenButton? _toggle;
    private VgScreenButton? _swap1;
    private VgScreenButton? _swap2;
    private int _extraSlots;

    /// <summary>
    ///     vg13 inventory_shown. Open from the start (vg13 starts it closed).
    /// </summary>
    private bool _inventoryShown = true;

    public override void Initialize()
    {
        base.Initialize();
        _inventory = UIManager.GetUIController<InventoryUIController>();
    }

    public void OnStateEntered(GameplayState state)
    {
        UIManager.OnScreenChanged += OnScreenChanged;
        Attach();
    }

    public void OnStateExited(GameplayState state)
    {
        UIManager.OnScreenChanged -= OnScreenChanged;
        Detach();
    }

    private void OnScreenChanged((UIScreen? Old, UIScreen? New) screens)
    {
        Detach();
        Attach();
    }

    private void Attach()
    {
        if (Layout != null || _sprite == null || _inventory == null)
            return;
        if (UIManager.ActiveScreen is not { } screen
            || screen.GetWidget<HotbarGui>() is not { } hotbar
            || hotbar.Parent is not LayoutContainer container)
        {
            return;
        }

        Layout = new VgHudLayout();
        container.AddChild(Layout);
        LayoutContainer.SetAnchorPreset(Layout, LayoutContainer.LayoutPreset.Wide);

        // SS14's hotbar row goes; the opened storage windows above it stay.
        _hotbar = hotbar;
        _hotbarRow = hotbar.FindControl<BoxContainer>("Hotbar");
        _hotbarRow.Visible = false;
        _inventoryGui = screen.GetWidget<InventoryGui>();
        if (_inventoryGui != null)
            _inventoryGui.Visible = false;

        // vg13 ui_rhand / ui_lhand: the hands side by side from CENTER-1:16.
        _hands = hotbar.HandContainer;
        foreach (var child in _hands.Children)
        {
            if (child is GridContainer grid)
                grid.HSeparationOverride = grid.VSeparationOverride = 0;
        }
        Layout.Place(_hands, "CENTER-1:16,SOUTH:5");

        var sprite = _sprite;
        _toggle = new VgScreenButton { ToolTip = Loc.GetString("vg-hud-toggle-inventory") };
        _toggle.Layers = new[] { UIManager.CurrentTheme.ResolveTextureOrNull("Slots/toggle")?.Texture };
        _toggle.OnClicked += _ => _inventoryShown = !_inventoryShown;
        Layout.Place(_toggle, "WEST:6,SOUTH:5", Vector2.One);

        // vg13 hand1/hand2 (ui_swaphand1/2): the swap bar's halves over the hands. Only their bottom halves are drawn.
        var half = new UIBox2(0, 16, 32, 32);
        _swap1 = new VgScreenButton { Region = half, ToolTip = Loc.GetString("vg-hud-swap-hands") };
        _swap1.Layers = new[] { sprite.Frame0(new SpriteSpecifier.Rsi(ScreenRsi, "hand1")) };
        _swap1.OnClicked += _ => SwapHands();
        Layout.Place(_swap1, "CENTER-1:16,SOUTH+1:5", new Vector2(1, 0.5f));
        _swap2 = new VgScreenButton { Region = half, ToolTip = Loc.GetString("vg-hud-swap-hands") };
        _swap2.Layers = new[] { sprite.Frame0(new SpriteSpecifier.Rsi(ScreenRsi, "hand2")) };
        _swap2.OnClicked += _ => SwapHands();
        Layout.Place(_swap2, "CENTER:16,SOUTH+1:5", new Vector2(1, 0.5f));

        // Take SS14's slot groups so their buttons come here, then have SS14 remake them.
        foreach (var group in SlotGroups)
        {
            _inventory.RemoveSlotGroup(group);
            var slots = new VgHudSlotContainer();
            slots.ButtonAdded += button => PlaceSlot(button, group);
            slots.SlotGroup = group;
            _containers.Add(slots);
            Layout.AddChild(slots);
        }
        _inventory.ReloadSlots();
    }

    private void Detach()
    {
        foreach (var slots in _containers)
        {
            _inventory?.RemoveSlotGroup(slots.SlotGroup);
            slots.ClearButtons();
        }
        _containers.Clear();
        _otherSlots.Clear();
        _extraSlots = 0;
        Layout?.Orphan();
        Layout = null;
        if (_hotbarRow != null)
            _hotbarRow.Visible = true;
        _hotbarRow = null;
        if (_hotbar != null)
            LayoutContainer.SetMarginBottom(_hotbar, -5);
        _hotbar = null;
        _hotbarMargin = 0;
        if (_inventoryGui != null)
            _inventoryGui.Visible = true;
        _inventoryGui = null;
        _hands = null;
        _toggle = _swap1 = _swap2 = null;
    }

    private void PlaceSlot(SlotControl button, string group)
    {
        if (Layout == null)
            return;

        if (!SlotLocs.TryGetValue(button.SlotName, out var loc))
        {
            // A slot vg13 has no place for: up the left side, over the head.
            loc = $"WEST:6,SOUTH+{4 + _extraSlots++}:13";
        }
        Layout.Place(button, loc, Vector2.One);

        if (group == OtherGroup)
        {
            _otherSlots.Add(button);
            button.Visible = _inventoryShown;
        }
    }

    /// <summary>vg13 swap_hand(): the next hand becomes the active one.</summary>
    private void SwapHands()
    {
        if (!EntityManager.TryGetComponent<HandsComponent>(_player.LocalEntity, out var hands))
            return;
        var sorted = hands.SortedHands;
        if (sorted.Count < 2)
            return;
        var index = hands.ActiveHandId is { } active ? sorted.IndexOf(active) : -1;
        var next = sorted[(index + 1) % sorted.Count];
        EntityManager.RaisePredictiveEvent(new RequestSetHandEvent(next));
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (Layout == null)
        {
            Attach();
            if (Layout == null)
                return;
        }

        // SS14's opened bags (still SS14's storage windows) sit above the hands and the swap bar.
        var margin = -Layout.Tile * 1.75f;
        if (_hotbar != null && !MathHelper.CloseTo(margin, _hotbarMargin))
        {
            _hotbarMargin = margin;
            LayoutContainer.SetMarginBottom(_hotbar, margin);
        }

        if (_hands != null)
        {
            foreach (var hand in _hands.GetButtons())
            {
                hand.VgSetSize(Layout.Tile);
            }
        }

        _otherSlots.RemoveAll(slot => slot.Parent != Layout);
        foreach (var slot in _otherSlots)
        {
            slot.Visible = _inventoryShown;
        }

        var hasInventory = _otherSlots.Count > 0;
        if (_toggle != null)
            _toggle.Shown = hasInventory;
        var hasHands = EntityManager.TryGetComponent<HandsComponent>(_player.LocalEntity, out var handsComp)
                       && handsComp.Count > 1;
        if (_swap1 != null)
            _swap1.Shown = hasHands;
        if (_swap2 != null)
            _swap2.Shown = hasHands;
    }
}
