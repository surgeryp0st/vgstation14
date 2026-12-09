using System.Numerics;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.NanoUI.Templates;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// The <c>&lt;paintingtools for="id" panel="import"/&gt;</c> and <c>panel="template"</c> tags: vg13 canvas.tmpl's
/// Import and Template tabs for the <c>&lt;painting&gt;</c> named by <c>for</c>. Importing reads a template (vg13's
/// JSON: regions of one colour, and the region of each pixel), then switches the <c>local</c> named by
/// <c>tablocal</c> to <c>template</c>; the template tab moves it and paints its regions over. All client-side, as in
/// vg13: nothing reaches the canvas until the painting is saved.
/// </summary>
public sealed class VgNanoPaintingTools : BoxContainer
{
    private readonly VgNanoView _view;
    private readonly string _panel;
    private VgNanoPainting? _painting;
    private string _tabLocal = string.Empty;
    private object? _builtFor;

    // Import panel.
    private readonly TextEdit _importText = new() { MinHeight = 80, HorizontalExpand = true };
    private readonly TextEdit _exportText = new() { MinHeight = 80, HorizontalExpand = true };
    private readonly Label _importError = new() { Visible = false };

    // Template panel.
    private readonly HashSet<int> _shownHelp = new();
    private bool _help;

    public VgNanoPaintingTools(VgNanoView view, string panel)
    {
        _view = view;
        _panel = panel;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 2;
        _importError.FontOverride = VgNanoStyle.Font();
        _importError.FontColorOverride = VgNanoStyle.Bad;
    }

    public void Apply(NanoNode node)
    {
        _tabLocal = node.AttrText("tablocal");
        _painting = _view.Named.TryGetValue(node.AttrText("for"), out var named) ? named as VgNanoPainting : null;
        // Rebuilt when the template changes, not on every update, so typing and scrolling survive.
        var key = (object?) _painting?.Template ?? _painting;
        if (_builtFor == key && ChildCount > 0)
            return;
        Rebuild();
    }

    private void Rebuild()
    {
        _builtFor = (object?) _painting?.Template ?? _painting;
        RemoveAllChildren();
        if (_panel == "import")
            BuildImport();
        else
            BuildTemplate();
    }

    // --- Pieces ---

    private static Label Text(string text, Color? color = null, bool bold = false)
    {
        return new Label
        {
            Text = text,
            FontOverride = VgNanoStyle.Font(bold: bold),
            FontColorOverride = color ?? VgNanoStyle.Text,
        };
    }

    private static RichTextLabel Paragraph(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 4) };
        var msg = new FormattedMessage();
        msg.PushColor(VgNanoStyle.Text);
        msg.AddText(text);
        msg.Pop();
        label.SetMessage(msg);
        return label;
    }

    private static Control Heading(string text)
    {
        var label = Text(text, VgNanoStyle.Heading, bold: true);
        label.Margin = new Thickness(0, 8, 0, 4);
        return label;
    }

    private static VgNanoButton Button(string text, string icon, Action pressed, bool enabled = true, bool selected = false)
    {
        var button = new VgNanoButton { Disabled = !enabled, Selected = selected };
        var texture = icon.Length > 0 ? VgNanoStyle.RsiState(VgNanoStyle.IconRsi, icon) : null;
        button.Icon.Texture = texture;
        button.Icon.Visible = texture != null;
        button.Label.Text = text;
        button.Label.Visible = text.Length > 0;
        button.OnPressed += _ => pressed();
        return button;
    }

    private static PanelContainer Boxed(Control content)
    {
        return new PanelContainer
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 5, 2),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = new Color(0, 0, 0, 0.6f),
                BorderColor = new Color(64, 98, 138),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 3,
                ContentMarginTopOverride = 2,
            },
            Children = { content },
        };
    }

    private static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 2 };
        foreach (var child in children)
            row.AddChild(child);
        return row;
    }

    // --- Import tab ---

    private void BuildImport()
    {
        var help = Paragraph(Loc.GetString("vg-painting-import-help"));
        help.Visible = _help;
        AddChild(Row(Button(Loc.GetString("vg-painting-help"), "info", () =>
        {
            _help = !_help;
            Rebuild();
        }, selected: _help)));
        AddChild(help);

        AddChild(Heading(Loc.GetString("vg-painting-import")));
        AddChild(Boxed(_importText));
        AddChild(Row(Button(Loc.GetString("vg-painting-import-button"), "arrowreturnthick-1-s", Import, _painting != null)));
        AddChild(_importError);

        AddChild(Heading(Loc.GetString("vg-painting-export")));
        AddChild(Boxed(_exportText));
        AddChild(Row(Button(Loc.GetString("vg-painting-export-button"), "copy", () =>
        {
            if (_painting != null)
                _exportText.TextRope = new Rope.Leaf(_painting.ExportTemplate());
        }, _painting != null)));
    }

    /// <summary>canvas.js loadTemplate().</summary>
    private void Import()
    {
        if (_painting == null)
            return;

        var text = Rope.Collapse(_importText.TextRope);
        _importError.Visible = false;
        if (string.IsNullOrWhiteSpace(text))
            return;

        var template = VgPaintingTemplate.Parse(text, _painting.CanvasWidth, _painting.CanvasHeight, out var error);
        if (template == null)
        {
            _importError.Text = error ?? string.Empty;
            _importError.Visible = true;
            return;
        }

        _painting.Template = template;
        // Open the template tab and save the user that extra click.
        if (_tabLocal.Length > 0)
            _view.SetLocal(_tabLocal, VgNanoValue.Of("template"));
    }

    // --- Template tab ---

    private void BuildTemplate()
    {
        var help = Paragraph(Loc.GetString("vg-painting-template-help"));
        help.Visible = _help;
        AddChild(Row(Button(Loc.GetString("vg-painting-help"), "info", () =>
        {
            _help = !_help;
            Rebuild();
        }, selected: _help)));
        AddChild(help);

        var template = _painting?.Template;
        if (template == null)
        {
            AddChild(Paragraph(Loc.GetString("vg-painting-template-none")));
            return;
        }

        AddChild(Heading(Loc.GetString("vg-painting-template-info")));
        if (template.HasSize)
            AddChild(Text(Loc.GetString("vg-painting-template-size", ("w", template.W), ("h", template.H?.ToString() ?? "??"))));
        AddChild(Offset("X", () => template.Ox, v => template.Ox = v));
        AddChild(Offset("Y", () => template.Oy, v => template.Oy = v));
        if (template.Warning != null)
            AddChild(Paragraph(template.Warning));

        AddChild(Heading(Loc.GetString("vg-painting-template-pending")));
        for (var i = 0; i < template.Regions.Count; i++)
        {
            if (!template.Done.Contains(i))
                AddChild(Region(template, i));
        }

        AddChild(Heading(Loc.GetString("vg-painting-template-done")));
        for (var i = 0; i < template.Regions.Count; i++)
        {
            if (template.Done.Contains(i))
                AddChild(Region(template, i));
        }
    }

    /// <summary>The template's X or Y offset: -, the number, +.</summary>
    private Control Offset(string axis, Func<int> get, Action<int> set)
    {
        var edit = new VgNanoLineEdit { Text = get().ToString(), MinWidth = 40 };
        edit.OnTextEntered += args =>
        {
            set(int.TryParse(args.Text, out var v) ? v : 0);
            edit.Text = get().ToString();
        };
        edit.OnFocusExit += args =>
        {
            set(int.TryParse(args.Text, out var v) ? v : 0);
            edit.Text = get().ToString();
        };
        var label = Text(axis + ": ", VgNanoStyle.Label);
        label.MinWidth = 24;
        return Row(label,
            Button(string.Empty, "minus", () =>
            {
                set(get() - 1);
                edit.Text = get().ToString();
            }),
            edit,
            Button(string.Empty, "plus", () =>
            {
                set(get() + 1);
                edit.Text = get().ToString();
            }));
    }

    /// <summary>canvas.js buildTemplateItem(): the colour hint, Paint Over, the text hint and the done/pending switch.</summary>
    private Control Region(VgPaintingTemplate template, int id)
    {
        var (clr, txt) = template.Regions[id];
        var done = template.Done.Contains(id);
        var box = new BoxContainer { Orientation = LayoutOrientation.Vertical };

        var hint = VgNanoPainting.Hex(clr);
        var swatch = new PanelContainer
        {
            MinSize = new Vector2(18, 18),
            Margin = new Thickness(0, 0, 4, 2),
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = hint ?? Color.White,
                BorderColor = Color.Black,
                BorderThickness = new Thickness(1),
            },
        };
        // An invalid colour hint gets a red cross over white instead.
        if (hint == null)
            swatch.AddChild(new Label { Text = "X", Align = Label.AlignMode.Center, FontColorOverride = VgNanoStyle.Bad, FontOverride = VgNanoStyle.Font(bold: true) });

        var row = Row(swatch,
            Button(Loc.GetString("vg-painting-template-paint-over"), string.Empty, () => _painting?.PaintRegion(id), !done && _painting is { Disabled: false }),
            Button(string.Empty, "info", () =>
            {
                if (!_shownHelp.Add(id))
                    _shownHelp.Remove(id);
                Rebuild();
            }, selected: _shownHelp.Contains(id)),
            Button(string.Empty, done ? "carat-1-n" : "carat-1-s", () =>
            {
                if (!template.Done.Add(id))
                    template.Done.Remove(id);
                Rebuild();
            }));
        box.AddChild(row);

        if (_shownHelp.Contains(id))
        {
            var help = Paragraph(txt);
            help.Margin = new Thickness(22, 0, 0, 4);
            box.AddChild(help);
        }

        return box;
    }
}
