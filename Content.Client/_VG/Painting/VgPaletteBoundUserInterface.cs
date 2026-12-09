using Content.Shared._VG.Painting;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Painting;

/// <summary>
///     vg13 palette.tmpl: each colour on the palette to put on the brush (or mix with what's on it), copy or wipe off,
///     and washing the brush.
/// </summary>
public sealed class VgPaletteBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _colors;
    private Label? _strengthLabel;
    private float _strength = 0.5f;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.MinSize = new System.Numerics.Vector2(420, 300);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        _strengthLabel = new Label();
        var slider = new Slider { MinValue = 0, MaxValue = 1, Value = _strength, HorizontalExpand = true };
        slider.OnValueChanged += s =>
        {
            _strength = MathF.Round(s.Value * 100) / 100;
            UpdateStrength();
        };
        root.AddChild(_strengthLabel);
        root.AddChild(slider);
        UpdateStrength();

        _colors = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        root.AddChild(new ScrollContainer { VerticalExpand = true, MinHeight = 180, Children = { _colors } });

        var wash = new Button { Text = Loc.GetString("vg-palette-window-wash") };
        wash.OnPressed += _ => SendMessage(new VgPaletteWashMessage());
        root.AddChild(wash);
        _window.Contents.AddChild(root);
        Refresh();
    }

    private void UpdateStrength()
    {
        if (_strengthLabel != null)
            _strengthLabel.Text = Loc.GetString("vg-palette-window-strength", ("strength", _strength.ToString("0.00")));
    }

    public void Refresh()
    {
        if (_colors == null || !EntMan.TryGetComponent<VgPaletteComponent>(Owner, out var palette))
            return;

        _colors.RemoveAllChildren();
        if (palette.Colors.Count == 0)
        {
            _colors.AddChild(new Label { Text = Loc.GetString("vg-palette-window-empty") });
            return;
        }

        for (var i = 0; i < palette.Colors.Count; i++)
        {
            var index = i;
            var entry = palette.Colors[i];
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            row.AddChild(new PanelContainer
            {
                MinSize = new System.Numerics.Vector2(24, 24),
                PanelOverride = new StyleBoxFlat { BackgroundColor = entry.Color.WithAlpha(1f) },
            });
            var light = entry.Light switch
            {
                VgPaintLight.Full => Loc.GetString("vg-canvas-window-nano"),
                VgPaintLight.Limited => Loc.GetString("vg-canvas-window-nano-limited"),
                _ => string.Empty,
            };
            row.AddChild(new Label { Text = $"{entry.Color.ToHexNoAlpha()} {light}", HorizontalExpand = true });
            var apply = new Button { Text = Loc.GetString("vg-palette-window-apply") };
            apply.OnPressed += _ => SendMessage(new VgPaletteApplyMessage(index, _strength));
            var duplicate = new Button { Text = Loc.GetString("vg-palette-window-duplicate") };
            duplicate.OnPressed += _ => SendMessage(new VgPaletteDuplicateMessage(index));
            var delete = new Button { Text = Loc.GetString("vg-palette-window-delete") };
            delete.OnPressed += _ => SendMessage(new VgPaletteDeleteMessage(index));
            row.AddChild(apply);
            row.AddChild(duplicate);
            row.AddChild(delete);
            _colors.AddChild(row);
        }
    }
}
