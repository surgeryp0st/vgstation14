using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.NanoUI.Templates;
using Content.Shared._VG.Painting;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// The <c>&lt;painting&gt;</c> tag: vg13's paintTool.js canvas, scaled up and painted on with the mouse. What is
/// painted stays in the window until a button with <c>include</c> naming this painting's <c>id</c> sends it.
/// <list type="bullet">
/// <item><c>cols</c>, <c>rows</c>: the canvas's size in pixels; <c>bitmap</c>, <c>nanomap</c>: its pixels as lists of
/// <c>#rrggbb</c>; <c>version</c>: changes when the server's picture does, which replaces what is being painted.</item>
/// <item><c>color</c>, <c>light</c> (0 none, 1 limited, 2 full nano paint), <c>strength</c>: what a click paints.</item>
/// <item><c>grid</c>: draw the pixel grid.</item>
/// </list>
/// </summary>
public sealed class VgNanoPainting : Control, IVgNanoArgs
{
    private readonly VgNanoView _view;

    public List<Color> Bitmap = new();
    public List<Color> Nanomap = new();
    public int CanvasWidth;
    public int CanvasHeight;
    public Color Paint = Color.Black;
    public VgPaintLight Light;
    public float Strength = 1;
    public bool Grid;
    public bool Disabled;

    /// <summary>The imported template (vg13's currentTemplate), kept with the painting it belongs to.</summary>
    public VgPaintingTemplate? Template;

    private string? _version;
    private bool _painting;
    private (int X, int Y)? _previous;

    /// <summary>vg13 scaleX/scaleY: a big canvas gets smaller squares.</summary>
    private int Scale => CanvasWidth > 26 || CanvasHeight > 26 ? 12 : 20;

    public VgNanoPainting(VgNanoView view)
    {
        _view = view;
        MouseFilter = MouseFilterMode.Stop;
        HorizontalAlignment = HAlignment.Left;
        Margin = new Thickness(0, 0, 0, 4);
    }

    public static Color? Hex(string text)
    {
        return Color.TryFromHex(text.Trim(), out var color) ? color : null;
    }

    public void Apply(NanoNode node)
    {
        var id = node.AttrText("id");
        if (id.Length > 0)
            _view.Named[id] = this;

        var width = (int) node.AttrNumber("cols", 0);
        var height = (int) node.AttrNumber("rows", 0);
        var version = node.AttrText("version");
        if (version != _version || width != CanvasWidth || height != CanvasHeight)
        {
            _version = version;
            CanvasWidth = Math.Max(0, width);
            CanvasHeight = Math.Max(0, height);
            Bitmap = Colors(node.Attr("bitmap"), Color.White);
            Nanomap = Colors(node.Attr("nanomap"), Color.Black);
            _previous = null;
        }

        Paint = Hex(node.AttrText("color")) ?? Color.Black;
        Light = (VgPaintLight) Math.Clamp((int) node.AttrNumber("light", 0), 0, 2);
        Strength = (float) Math.Clamp(node.AttrNumber("strength", 1), 0, 1);
        Grid = node.AttrFlag("grid");
        Disabled = !_view.Interactive || !node.AttrFlag("enabled", true);
        MinSize = SetSize = new Vector2(CanvasWidth * Scale, CanvasHeight * Scale);
    }

    private List<Color> Colors(VgNanoValue value, Color fill)
    {
        var list = new List<Color>(CanvasWidth * CanvasHeight);
        if (value is { Kind: VgNanoKind.List, Items: { } items })
        {
            foreach (var item in items)
                list.Add(Hex(item.AsText()) ?? fill);
        }

        var size = CanvasWidth * CanvasHeight;
        while (list.Count < size)
            list.Add(fill);
        if (list.Count > size)
            list.RemoveRange(size, list.Count - size);
        return list;
    }

    /// <summary>The pixels go with the save: comma-separated <c>#rrggbb</c>.</summary>
    public void AddArgs(Dictionary<string, string> args)
    {
        args["bitmap"] = string.Join(",", Bitmap.Select(c => c.ToHexNoAlpha()));
        args["nanomap"] = string.Join(",", Nanomap.Select(c => c.ToHexNoAlpha()));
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
                handle.DrawRect(box, Bitmap[y * CanvasWidth + x].WithAlpha(1f));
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
        if (args.Function != EngineKeyFunctions.UIClick || Disabled)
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
        if (_painting && !Disabled)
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
                DrawPixel(lx, ly);
        }

        DrawPixel(x, y);
        _previous = (x, y);
    }

    public void DrawPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= CanvasWidth || y >= CanvasHeight)
            return;
        VgCanvas.PixelDraw(Bitmap, Nanomap, y * CanvasWidth + x, Paint, Strength, Light);
    }

    /// <summary>canvas.js templatePaint(): every pixel of a template's region, in the current colour and strength.</summary>
    public void PaintRegion(int region)
    {
        if (Template == null || Disabled)
            return;

        for (var i = 0; i < Template.Bmp.Count; i++)
        {
            if (Template.Bmp[i] != region)
                continue;
            var x = i % Template.W;
            var y = (i - x) / Template.W;
            DrawPixel(x + Template.Ox, y - Template.Oy);
        }
    }

    /// <summary>canvas.js exportTemplate(): the painting as a template, a region for each colour in it.</summary>
    public string ExportTemplate()
    {
        var colors = new List<string>();
        var bmp = new List<int>();
        foreach (var pixel in Bitmap)
        {
            var hex = pixel.ToHexNoAlpha().ToLowerInvariant();
            var index = colors.IndexOf(hex);
            if (index < 0)
            {
                index = colors.Count;
                colors.Add(hex);
            }
            bmp.Add(index);
        }

        var json = new StringBuilder();
        json.Append("{\"w\":").Append(CanvasWidth).Append(",\"h\":").Append(CanvasHeight).Append(",\"rgn\":[");
        json.Append(string.Join(",", colors.Select(c => "{\"clr\":\"" + c + "\",\"txt\":\"\"}")));
        json.Append("],\"bmp\":[").Append(string.Join(",", bmp)).Append("]}");
        return json.ToString();
    }
}

/// <summary>vg13 canvas.js currentTemplate: same-colour regions to paint over, and where each pixel's region is.</summary>
public sealed class VgPaintingTemplate
{
    public int W;
    public int? H;
    public bool HasSize;
    public int Ox;
    public int Oy;
    public readonly List<(string Clr, string Txt)> Regions = new();
    public readonly List<int> Bmp = new();
    public readonly HashSet<int> Done = new();
    public string? Warning;

    /// <summary>canvas.js parseTemplate() and lintTemplate(): the template, or why it can't be read.</summary>
    public static VgPaintingTemplate? Parse(string text, int canvasWidth, int canvasHeight, out string? error)
    {
        error = null;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            error = Loc.GetString("vg-painting-template-gibberish");
            return null;
        }

        VgNanoValue value;
        try
        {
            value = NanoExpr.Parse(text[start..(end + 1)]).Eval(new NanoScope(VgNanoValue.Null, new NanoContext()));
        }
        catch (Exception e)
        {
            error = Loc.GetString("vg-painting-template-unparsable", ("error", e.Message));
            return null;
        }

        if (value.Get("rgn") is not { Kind: VgNanoKind.List, Items: { Count: > 0 } regions })
        {
            error = Loc.GetString(value.Get("rgn").IsNull ? "vg-painting-template-no-rgn" : "vg-painting-template-empty-rgn");
            return null;
        }

        if (value.Get("bmp") is not { Kind: VgNanoKind.List, Items: { Count: > 0 } bmp })
        {
            error = Loc.GetString(value.Get("bmp").IsNull ? "vg-painting-template-no-bmp" : "vg-painting-template-empty-bmp");
            return null;
        }

        var template = new VgPaintingTemplate();
        foreach (var region in regions)
            template.Regions.Add((region.Get("clr").AsText(), region.Get("txt").AsText()));
        foreach (var pixel in bmp)
            template.Bmp.Add((int) pixel.AsNumber());

        var w = (int) value.Get("w").AsNumber();
        var h = (int) value.Get("h").AsNumber();
        template.HasSize = w > 0 || h > 0;
        template.H = h > 0 ? h : null;
        template.Warning = Lint(template.Bmp.Count, w, h, canvasWidth, canvasHeight);
        template.W = w > 0 ? w : Math.Max(1, canvasWidth);
        template.Ox = (int) value.Get("ox").AsNumber();
        template.Oy = (int) value.Get("oy").AsNumber();
        return template;
    }

    private static string? Lint(int pixels, int w, int h, int width, int height)
    {
        if (w <= 0 && width > 0 && pixels % width != 0)
            return Loc.GetString("vg-painting-template-lint-width", ("pixels", pixels), ("width", width));
        if (w <= 0 && pixels != width * height)
            return Loc.GetString("vg-painting-template-lint-size", ("pixels", pixels), ("width", width), ("height", height), ("size", width * height));
        if (w > 0 && pixels % w != 0)
            return Loc.GetString("vg-painting-template-lint-own-width", ("pixels", pixels), ("width", w));
        if (w > 0 && h > 0 && pixels != w * h)
            return Loc.GetString("vg-painting-template-lint-own-size", ("pixels", pixels), ("width", w), ("height", h), ("size", w * h));
        if (w > width || h > height)
            return Loc.GetString("vg-painting-template-lint-fit", ("w", w > 0 ? w.ToString(CultureInfo.InvariantCulture) : "??"),
                ("h", h > 0 ? h.ToString(CultureInfo.InvariantCulture) : "??"), ("width", width), ("height", height));
        return null;
    }
}
