using System.Linq;
using System.Numerics;
using Content.Shared._VG.Painting;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;

namespace Content.Client._VG.Painting;

/// <summary>
///     vg13's painting window (canvas.tmpl, canvas.js, paintTool.js): the canvas scaled up to paint on with the
///     mouse, the colours of what you paint with, the paint strength, a grid, and the plaque.
/// </summary>
public sealed class VgCanvasBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgCanvasWindow? _window;

    protected override void Open()
    {
        base.Open();
        if (!EntMan.TryGetComponent<VgCanvasComponent>(Owner, out var canvas))
            return;

        _window = this.CreateWindow<VgCanvasWindow>();
        _window.Load(canvas);
        _window.OnSubmit += (bitmap, nanomap, title, author, description) =>
            SendMessage(new VgCanvasSubmitMessage(bitmap, nanomap, title, author, description));
        _window.OnPickColor += (color, light) => SendMessage(new VgCanvasPickColorMessage(color, light));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is VgCanvasUtensilMessage utensil)
            _window?.SetUtensil(utensil.Utensil);
    }
}

public sealed class VgCanvasWindow : DefaultWindow
{
    public event Action<List<Color>, List<Color>, string, string, string>? OnSubmit;
    public event Action<Color, VgPaintLight>? OnPickColor;

    private readonly VgCanvasEditor _editor = new();
    private readonly BoxContainer _palette = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };
    private readonly Label _strengthLabel = new();
    private readonly PanelContainer _current = new() { MinSize = new Vector2(32, 32) };
    private readonly LineEdit _title = new() { PlaceHolder = Loc.GetString("vg-canvas-window-title-field") };
    private readonly LineEdit _author = new() { PlaceHolder = Loc.GetString("vg-canvas-window-author-field") };
    private readonly LineEdit _description = new() { PlaceHolder = Loc.GetString("vg-canvas-window-description-field") };

    public VgCanvasWindow()
    {
        Title = Loc.GetString("vg-canvas-window-title");
        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        root.AddChild(_editor);

        var side = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, MinWidth = 200, SeparationOverride = 4 };
        side.AddChild(new Label { Text = Loc.GetString("vg-canvas-window-palette") });
        side.AddChild(_current);
        side.AddChild(new ScrollContainer { MinHeight = 160, VerticalExpand = true, Children = { _palette } });

        var strength = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        var less = new Button { Text = "-" };
        var more = new Button { Text = "+" };
        less.OnPressed += _ => SetStrength(_editor.Strength - 0.05f);
        more.OnPressed += _ => SetStrength(_editor.Strength + 0.05f);
        strength.AddChild(less);
        strength.AddChild(_strengthLabel);
        strength.AddChild(more);
        side.AddChild(strength);

        var grid = new Button { Text = Loc.GetString("vg-canvas-window-grid"), ToggleMode = true };
        grid.OnToggled += args => _editor.Grid = args.Pressed;
        side.AddChild(grid);

        side.AddChild(_title);
        side.AddChild(_author);
        side.AddChild(_description);
        var submit = new Button { Text = Loc.GetString("vg-canvas-window-submit") };
        submit.OnPressed += _ => OnSubmit?.Invoke(new List<Color>(_editor.Bitmap), new List<Color>(_editor.Nanomap),
            _title.Text, _author.Text, _description.Text);
        side.AddChild(submit);

        root.AddChild(side);
        Contents.AddChild(root);
    }

    public void Load(VgCanvasComponent canvas)
    {
        _editor.Load(canvas);
        _title.Text = canvas.Title;
        _author.Text = canvas.Author;
        _description.Text = canvas.Description;
        SetStrength(_editor.Strength);
    }

    /// <summary>vg13 initCanvas(): what the painter holds sets the colours and the strength range.</summary>
    public void SetUtensil(VgPaintUtensil utensil)
    {
        _editor.MinStrength = utensil.MinStrength;
        _editor.MaxStrength = utensil.MaxStrength;
        SetStrength(utensil.MaxStrength);

        _palette.RemoveAllChildren();
        foreach (var entry in utensil.Palette)
        {
            var color = entry.Color;
            var light = entry.Light;
            var text = light switch
            {
                VgPaintLight.Full => Loc.GetString("vg-canvas-window-nano"),
                VgPaintLight.Limited => Loc.GetString("vg-canvas-window-nano-limited"),
                _ => string.Empty,
            };
            var button = new Button { Text = $"{color.ToHexNoAlpha()} {text}", ModulateSelfOverride = color, MinHeight = 24 };
            button.OnPressed += _ =>
            {
                SetColor(color, light);
                OnPickColor?.Invoke(color, light);
            };
            _palette.AddChild(button);
        }

        if (utensil.Palette.Count > 0)
        {
            var start = utensil.BaseColor is { } baseColor
                ? utensil.Palette.FirstOrDefault(p => VgCanvas.SameRgba(p.Color, baseColor), utensil.Palette[0])
                : utensil.Palette[0];
            SetColor(start.Color, utensil.BaseColor != null ? utensil.Light : start.Light);
        }
    }

    private void SetColor(Color color, VgPaintLight light)
    {
        _editor.Paint = color;
        _editor.Light = light;
        _current.PanelOverride = new StyleBoxFlat { BackgroundColor = color };
    }

    private void SetStrength(float strength)
    {
        _editor.Strength = MathF.Round(Math.Clamp(strength, _editor.MinStrength, _editor.MaxStrength) * 100) / 100;
        _strengthLabel.Text = Loc.GetString("vg-canvas-window-strength", ("strength", _editor.Strength.ToString("0.00")));
    }
}

/// <summary>paintTool.js: the canvas drawn scaled up, painted on by clicking and dragging.</summary>
public sealed class VgCanvasEditor : Control
{
    public List<Color> Bitmap = new();
    public List<Color> Nanomap = new();
    public int CanvasWidth;
    public int CanvasHeight;
    public Color Paint = Color.Black;
    public VgPaintLight Light;
    public float Strength = 1;
    public float MinStrength;
    public float MaxStrength = 1;
    public bool Grid;

    private bool _painting;
    private (int X, int Y)? _previous;

    /// <summary>vg13 scaleX/scaleY: a big canvas gets smaller squares.</summary>
    private int Scale => CanvasWidth > 26 || CanvasHeight > 26 ? 12 : 20;

    public VgCanvasEditor()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    public void Load(VgCanvasComponent canvas)
    {
        CanvasWidth = canvas.Width;
        CanvasHeight = canvas.Height;
        Bitmap = new List<Color>(canvas.Bitmap);
        Nanomap = new List<Color>(canvas.Nanomap);
        var size = CanvasWidth * CanvasHeight;
        while (Bitmap.Count < size)
            Bitmap.Add(Color.White);
        while (Nanomap.Count < size)
            Nanomap.Add(Color.Black);
        MinSize = SetSize = new Vector2(CanvasWidth * Scale, CanvasHeight * Scale);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var scale = Scale * UIScale;
        for (var y = 0; y < CanvasHeight; y++)
        {
            for (var x = 0; x < CanvasWidth; x++)
            {
                var box = UIBox2.FromDimensions(new Vector2(x * scale, y * scale), new Vector2(scale, scale));
                handle.DrawRect(box, Bitmap[y * CanvasWidth + x]);
            }
        }

        if (!Grid)
            return;

        var grey = Color.FromHex("#333333");
        for (var x = 0; x <= CanvasWidth; x++)
            handle.DrawLine(new Vector2(x * scale, 0), new Vector2(x * scale, CanvasHeight * scale), grey);
        for (var y = 0; y <= CanvasHeight; y++)
            handle.DrawLine(new Vector2(0, y * scale), new Vector2(CanvasWidth * scale, y * scale), grey);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _painting = true;
        _previous = null;
        PaintAt(args.RelativePixelPosition);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _painting = false;
        _previous = null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_painting)
            PaintAt(args.RelativePixelPosition);
    }

    /// <summary>paintTool.js draw_on_bitmap(): the pixel under the mouse, and a line to it if the mouse skipped any.</summary>
    private void PaintAt(Vector2 position)
    {
        var scale = Scale * UIScale;
        var x = (int) MathF.Floor(position.X / scale);
        var y = (int) MathF.Floor(position.Y / scale);
        if (x < 0 || y < 0 || x >= CanvasWidth || y >= CanvasHeight || _previous == (x, y))
            return;

        if (_previous is { } prev && (Math.Abs(prev.X - x) > 1 || Math.Abs(prev.Y - y) > 1))
        {
            foreach (var (lx, ly) in VgCanvas.Line(prev.X, prev.Y, x, y))
                Draw(lx, ly);
        }

        Draw(x, y);
        _previous = (x, y);
    }

    private void Draw(int x, int y)
    {
        if (x < 0 || y < 0 || x >= CanvasWidth || y >= CanvasHeight)
            return;
        VgCanvas.PixelDraw(Bitmap, Nanomap, y * CanvasWidth + x, Paint, Strength, Light);
    }
}
