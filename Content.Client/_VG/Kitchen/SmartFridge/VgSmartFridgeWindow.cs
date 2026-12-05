using System.Linq;
using System.Numerics;
using Content.Shared._VG.Kitchen.SmartFridge;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Kitchen.SmartFridge;

/// <summary>
///     vg13 smartfridge interact(): "Select an item: (N% full)", then the piles shelf by shelf, each with its icon,
///     name and amount, Vend (and x5, x10, x25 and All when there are more than that), and arrows moving it up or down a
///     shelf. The image toggle cycles icons on, uncropped (here: larger) and off.
/// </summary>
public sealed class VgSmartFridgeWindow : DefaultWindow
{
    public event Action<string, int>? OnVend;
    public event Action<string, bool>? OnShelf;

    private const int Shelves = 4;

    private enum Icons : byte
    {
        On,
        Uncropped,
        Off,
    }

    private readonly Button _iconToggle;
    private readonly Label _header;
    private readonly BoxContainer _rows;
    private Icons _icons = Icons.On;
    private List<VgFridgePile> _piles = new();
    private int _fullness;

    public VgSmartFridgeWindow()
    {
        MinSize = new Vector2(450, 300);
        SetSize = new Vector2(450, 500);

        _iconToggle = new Button { HorizontalAlignment = HAlignment.Right };
        _iconToggle.OnPressed += _ =>
        {
            _icons = _icons switch
            {
                Icons.On => Icons.Uncropped,
                Icons.Uncropped => Icons.Off,
                _ => Icons.On,
            };
            Build();
        };
        _header = new Label();
        _rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };

        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _header.HorizontalExpand = true;
        top.AddChild(_header);
        top.AddChild(_iconToggle);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_rows);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, VerticalExpand = true };
        root.AddChild(top);
        root.AddChild(scroll);
        Contents.AddChild(root);
    }

    public void Populate(List<VgFridgePile> piles, int fullness)
    {
        _piles = piles.ToList();
        _fullness = fullness;
        Build();
    }

    private void Build()
    {
        _rows.RemoveAllChildren();
        var empty = _piles.Count == 0;
        _iconToggle.Visible = !empty;
        _iconToggle.Text = Loc.GetString("vg-smartfridge-ui-images", ("mode", _icons.ToString().ToLowerInvariant()));
        _header.Text = empty
            ? Loc.GetString("vg-smartfridge-ui-empty")
            : Loc.GetString("vg-smartfridge-ui-select", ("fullness", _fullness));
        _header.FontColorOverride = empty ? Color.Red : null;
        if (empty)
            return;

        for (var shelf = 1; shelf <= Shelves; shelf++)
        {
            if (shelf != 1)
                _rows.AddChild(new Content.Client.UserInterface.Controls.Separator { Margin = new Thickness(0, 4) });

            var index = 0;
            foreach (var pile in _piles.Where(p => p.Shelf == shelf))
            {
                var row = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    Margin = new Thickness(0, 1),
                };
                var panel = new PanelContainer
                {
                    PanelOverride = new Robust.Client.Graphics.StyleBoxFlat
                    {
                        BackgroundColor = index++ % 2 == 0 ? Color.FromHex("#f2f2f2") : Color.FromHex("#e6e6e6"),
                    },
                };
                panel.AddChild(row);

                if (_icons != Icons.Off && pile.Icon != null)
                {
                    var size = _icons == Icons.On ? 32 : 48;
                    var view = new EntityPrototypeView { SetSize = new Vector2(size, size), Stretch = SpriteView.StretchMode.Fill };
                    view.SetPrototype(pile.Icon);
                    row.AddChild(view);
                }

                row.AddChild(new Label
                {
                    Text = Loc.GetString("vg-smartfridge-ui-pile", ("name", pile.Name), ("amount", pile.Amount)),
                    FontColorOverride = Color.Blue,
                    HorizontalExpand = true,
                    ClipText = true,
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(4, 0),
                });

                AddVend(row, pile, 1, Loc.GetString("vg-smartfridge-ui-vend"));
                if (pile.Amount > 5)
                    AddVend(row, pile, 5, "x5");
                if (pile.Amount > 10)
                    AddVend(row, pile, 10, "x10");
                if (pile.Amount > 25)
                    AddVend(row, pile, 25, "x25");
                if (pile.Amount > 1)
                    AddVend(row, pile, pile.Amount, Loc.GetString("vg-smartfridge-ui-all"));

                var up = new Button { Text = "∧", Disabled = pile.Shelf <= 1, MinWidth = 24 };
                up.OnPressed += _ => OnShelf?.Invoke(pile.Name, true);
                var down = new Button { Text = "∨", Disabled = pile.Shelf >= Shelves, MinWidth = 24 };
                down.OnPressed += _ => OnShelf?.Invoke(pile.Name, false);
                row.AddChild(up);
                row.AddChild(down);

                _rows.AddChild(panel);
            }
        }
    }

    private void AddVend(BoxContainer row, VgFridgePile pile, int amount, string text)
    {
        var button = new Button { Text = text, MinWidth = 34 };
        button.OnPressed += _ => OnVend?.Invoke(pile.Name, amount);
        row.AddChild(button);
    }
}
