using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.NanoUI.Templates;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// Turns an evaluated template (<see cref="NanoNode"/>s) into engine controls. Each render reuses the
/// controls from the last one wherever the same kind of thing is in the same place, so scroll
/// positions, focus and half-typed text survive updates.
/// </summary>
public sealed class VgNanoRenderer(VgNanoView view)
{
    private static readonly HashSet<string> TextTags = new() { "b", "i", "u", "good", "average", "bad", "highlight", "color", "label" };

    private static readonly HashSet<string> InlineControls = new()
    {
        "button", "toggle", "number", "bar", "icon", "sprite", "input", "select", "checkbox", "img",
    };

    private static bool IsInline(NanoNode n) => n.IsText || TextTags.Contains(n.Tag) || InlineControls.Contains(n.Tag);

    // --- Reconciling ---

    private static T Reuse<T>(Control? old, string kind, Func<T> create) where T : Control
    {
        if (old is T t && t.Name == kind)
            return t;
        var made = create();
        made.Name = kind;
        return made;
    }

    private static void SetChildren(Control parent, List<Func<Control?, Control>> builders)
    {
        for (var i = 0; i < builders.Count; i++)
        {
            var old = i < parent.ChildCount ? parent.GetChild(i) : null;
            var built = builders[i](old);
            if (built == old)
                continue;
            built.Orphan();
            if (old != null)
            {
                parent.RemoveChild(old);
                parent.AddChild(built);
                built.SetPositionInParent(i);
            }
            else
            {
                parent.AddChild(built);
            }
        }
        while (parent.ChildCount > builders.Count)
        {
            parent.RemoveChild(parent.GetChild(parent.ChildCount - 1));
        }
    }

    private static void SetOnlyChild(Control parent, Func<Control?, Control> builder)
    {
        SetChildren(parent, new List<Func<Control?, Control>> { builder });
    }

    // --- Blocks and inline flow ---

    /// <summary>Stacks block tags and wraps runs of text and inline controls into lines.</summary>
    public Control Block(List<NanoNode> nodes, VgNanoTextStyle style, Control? old, int gap = 0)
    {
        var box = Reuse(old, "block", () => new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        });
        box.SeparationOverride = gap;

        var builders = new List<Func<Control?, Control>>();
        var run = new List<NanoNode>();

        void EndRun()
        {
            if (run.Count == 0)
                return;
            if (!run.All(n => n.IsText && string.IsNullOrWhiteSpace(n.Text.Replace(' ', 'x'))))
            {
                var nodesInRun = run.ToList();
                builders.Add(o => Flow(nodesInRun, style, o));
            }
            run.Clear();
        }

        foreach (var node in nodes)
        {
            if (IsInline(node))
            {
                run.Add(node);
                continue;
            }
            if (node.Tag == "br")
            {
                if (run.Count == 0)
                    builders.Add(o => Reuse(o, "br", () => new Control { MinHeight = 16 }));
                EndRun();
                continue;
            }
            EndRun();
            var n = node;
            builders.Add(o => Element(n, style, o));
        }
        EndRun();

        SetChildren(box, builders);
        return box;
    }

    private abstract record FlowItem;

    private sealed record WordItem(string Text, VgNanoTextStyle Style) : FlowItem
    {
        public string Text { get; set; } = Text;
    }

    private sealed record ControlItem(NanoNode Node, VgNanoTextStyle Style) : FlowItem;

    /// <summary>Text and inline controls laid out left to right, wrapping, word by word.</summary>
    public Control Flow(List<NanoNode> nodes, VgNanoTextStyle style, Control? old)
    {
        var flow = Reuse(old, "flow", () => new WrapContainer
        {
            LayoutAxis = Axis.Horizontal,
            SeparationOverride = 0,
            CrossSeparationOverride = 2,
            HorizontalExpand = true,
        });

        var items = new List<FlowItem>();
        Flatten(nodes, style, items);

        var builders = new List<Func<Control?, Control>>();
        foreach (var item in items)
        {
            switch (item)
            {
                case WordItem word:
                    builders.Add(o => Word(word.Text, word.Style, o));
                    break;
                case ControlItem control:
                    builders.Add(o => Element(control.Node, control.Style, o));
                    break;
            }
        }
        SetChildren(flow, builders);
        return flow;
    }

    private void Flatten(List<NanoNode> nodes, VgNanoTextStyle style, List<FlowItem> items)
    {
        foreach (var node in nodes)
        {
            if (node.IsText)
            {
                AddWords(node.Text, style, items);
                continue;
            }
            if (TextTags.Contains(node.Tag))
            {
                Flatten(node.Children, TextStyleFor(node, style), items);
                continue;
            }
            if (node.Tag == "br")
                continue;
            items.Add(new ControlItem(node, style));
        }
    }

    private static void AddWords(string text, VgNanoTextStyle style, List<FlowItem> items)
    {
        var i = 0;
        // Leading space belongs to the word before.
        if (text.Length > 0 && text[0] == ' ')
        {
            if (items.Count > 0 && items[^1] is WordItem prev && !prev.Text.EndsWith(' '))
                prev.Text += " ";
            i = 1;
        }

        var sb = new StringBuilder();
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (c == ' ')
            {
                if (sb.Length > 0)
                {
                    sb.Append(' ');
                    items.Add(new WordItem(sb.ToString(), style));
                    sb.Clear();
                }
                continue;
            }
            sb.Append(c == ' ' ? ' ' : c);
        }
        if (sb.Length > 0)
            items.Add(new WordItem(sb.ToString(), style));
    }

    private static Control Word(string text, VgNanoTextStyle style, Control? old)
    {
        var label = Reuse(old, "word", () => new Label());
        label.Text = text;
        label.FontOverride = style.Font;
        label.FontColorOverride = style.Color;
        return label;
    }

    private static VgNanoTextStyle TextStyleFor(NanoNode node, VgNanoTextStyle style)
    {
        switch (node.Tag)
        {
            case "b":
                return style with { Bold = true };
            case "i":
                return style with { Italic = true };
            case "u":
                return style with { Underline = true };
            case "good":
                return style with { Color = VgNanoStyle.Good, Bold = true };
            case "average":
                return style with { Color = VgNanoStyle.Average, Bold = true };
            case "bad":
                return style with { Color = VgNanoStyle.Bad, Bold = true };
            case "highlight":
                return style with { Color = VgNanoStyle.Highlight };
            case "label":
                return style with { Color = VgNanoStyle.Label };
            case "color":
                return VgNanoStyle.NamedColor(node.AttrText("value")) is { } c ? style with { Color = c } : style;
        }
        return style;
    }

    private static VgNanoTextStyle Heading(string tag, VgNanoTextStyle style)
    {
        var px = tag switch
        {
            "h1" => 18,
            "h2" => 16,
            "h4" => 12,
            _ => 14,
        };
        // The sizes are NanoUI's against its 12 pixel text; another theme's text scales them.
        px = px * VgNanoStyle.Current.BodyPx / VgNanoStyle.BodyPx;
        return style with { Color = VgNanoStyle.Heading, Bold = true, Px = px };
    }

    // --- Tags ---

    /// <summary>One tag (or a run of text) as one control, with the attributes every tag takes.</summary>
    public Control Item(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        if (node.IsText || TextTags.Contains(node.Tag))
            return Flow(new List<NanoNode> { node }, style, old);
        return Element(node, style, old);
    }

    private Control Element(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        // A width wraps the tag in a sizing box (bar, input and select size themselves).
        if (node.Has("width") && node.Tag is not ("bar" or "input" or "select" or "space" or "mask"))
        {
            var width = ParseWidth(node.AttrText("width"));
            if (width > 0)
            {
                var box = Reuse(old, "width", () => new VgNanoWidth());
                box.Width = width;
                SetOnlyChild(box, o => Core(node, style, o));
                return box;
            }
        }
        return Core(node, style, old);
    }

    /// <summary>"120" is pixels, "40%" a fraction.</summary>
    private static float ParseWidth(string text)
    {
        text = text.Trim();
        if (text.EndsWith('%')
            && float.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            return Math.Clamp(pct / 100f, 0.01f, 0.999f);
        if (text.EndsWith("px"))
            text = text[..^2];
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) ? MathF.Max(px, 1) : 0;
    }

    private Control Core(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var control = node.Tag switch
        {
            "section" => Section(node, style, old),
            "h1" or "h2" or "h3" or "h4" => HeadingTag(node, style, old),
            "row" => Row(node, style, old),
            "hbox" => HBox(node, style, old),
            "vbox" => Block(node.Children, style, old, (int) node.AttrNumber("gap", 2)),
            "flow" => Flow(node.Children, style, old),
            "columns" => Columns(node, style, old),
            "panel" => Panel(node, style, old),
            "notice" => Notice(node, style, old),
            "divider" or "hr" => Reuse(old, "divider", () => new VgNanoDivider()),
            "space" => Space(node, old),
            "scroll" => Scroll(node, style, old),
            "tabs" => Tabs(node, style, old),
            "button" => Button(node, old),
            "toggle" => Toggle(node, old),
            "number" => Number(node, style, old),
            "bar" => Bar(node, old),
            "icon" => Icon(node, old),
            "sprite" => Sprite(node, old),
            "input" => Input(node, old),
            "textarea" => TextArea(node, old),
            "select" => Select(node, old),
            "checkbox" => CheckBox(node, old),
            "tab" => Block(node.Children, style, old),
            "mask" => Mask(node, old),
            "canvas" => Canvas(node, old),
            "img" => Img(node, old),
            "photo" => Photo(node, old),
            "painting" => Painting(node, old),
            "paintingtools" => PaintingTools(node, old),
            _ => Unknown(node, style, old),
        };

        if (node.Has("tooltip"))
            control.ToolTip = node.AttrText("tooltip");
        return control;
    }

    /// <summary>
    /// vg13's <c>div.mask</c>: its content is drawn over the whole window, dimming and blocking what is under it
    /// (a modal: "Irradiating Subject", a list to pick from). It takes no room where it stands in the template.
    /// <c>width</c> fixes the content's width.
    /// </summary>
    private Control Mask(NanoNode node, Control? old)
    {
        view.AddMask(node);
        return Reuse(old, "mask", () => new Control { Visible = false });
    }

    private Control Unknown(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        view.Error($"line {node.Line}: unknown tag <{node.Tag}>");
        return Block(node.Children, style, old);
    }

    private Control Section(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var box = Reuse(old, "section", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true });
        var title = node.AttrText("title");
        var heading = Heading("h3", style);
        SetChildren(box, new List<Func<Control?, Control>>
        {
            o =>
            {
                var flow = Flow(new List<NanoNode> { new() { Text = title } }, heading, o);
                flow.Margin = new Thickness(0, 12, 0, 6);
                flow.Visible = title.Length > 0;
                return flow;
            },
            o => Block(node.Children, style, o),
        });
        return box;
    }

    private Control HeadingTag(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var flow = Flow(node.Children, Heading(node.Tag, style), old);
        flow.Margin = new Thickness(0, 12, 0, 6);
        return flow;
    }

    private Control Row(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var row = Reuse(old, "row", () => new VgNanoRow());
        var label = node.AttrText("label");
        var hasLabel = !node.AttrFlag("wide") && node.Has("label");
        row.LabelWidth = node.Has("labelwidth") ? ParseWidth(node.AttrText("labelwidth")) : 0.3f;

        var oldLabel = row.LabelControl;
        var oldContent = row.ContentControl;
        Control? newLabel = null;
        if (hasLabel)
            newLabel = Flow(new List<NanoNode> { new() { Text = label } }, style with { Color = VgNanoStyle.Label }, oldLabel);
        var newContent = Block(node.Children, style, oldContent);

        if (oldLabel != null && oldLabel != newLabel)
            row.RemoveChild(oldLabel);
        if (oldContent != null && oldContent != newContent)
            row.RemoveChild(oldContent);
        if (newLabel != null && newLabel.Parent != row)
            row.AddChild(newLabel);
        if (newContent.Parent != row)
            row.AddChild(newContent);
        row.LabelControl = newLabel;
        row.ContentControl = newContent;
        return row;
    }

    private List<Func<Control?, Control>> ItemBuilders(List<NanoNode> children, VgNanoTextStyle style)
    {
        return children
            .Where(c => !(c.IsText && string.IsNullOrWhiteSpace(c.Text)) && c.Tag != "br")
            .Select(c => (Func<Control?, Control>) (o => Item(c, style, o)))
            .ToList();
    }

    private Control HBox(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var box = Reuse(old, "hbox", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal });
        box.SeparationOverride = (int) node.AttrNumber("gap", 4);
        box.Align = node.AttrText("align") switch
        {
            "center" => BoxContainer.AlignMode.Center,
            "end" => BoxContainer.AlignMode.End,
            _ => BoxContainer.AlignMode.Begin,
        };
        SetChildren(box, ItemBuilders(node.Children, style));
        // valign="center": children of different heights (a sprite, text, a button) line up on their middles.
        var middle = node.AttrText("valign") == "center";
        foreach (var child in box.Children)
            child.VerticalAlignment = middle ? Control.VAlignment.Center : Control.VAlignment.Stretch;
        return box;
    }

    private Control Columns(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var grid = Reuse(old, "columns", () => new GridContainer { HorizontalExpand = true });
        grid.Columns = Math.Max(1, (int) node.AttrNumber("count", 2));
        SetChildren(grid, ItemBuilders(node.Children, style));
        foreach (var child in grid.Children)
        {
            child.HorizontalExpand = true;
        }
        return grid;
    }

    private Control Panel(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var panel = Reuse(old, "panel", () => new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Black,
                BorderColor = VgNanoStyle.Divider,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 4,
                ContentMarginRightOverride = 4,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
            Margin = new Thickness(0, 3),
            HorizontalExpand = true,
        });
        SetOnlyChild(panel, o => Block(node.Children, style, o));
        return panel;
    }

    private Control Notice(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var panel = Reuse(old, "notice", () =>
        {
            StyleBox box = VgNanoStyle.Texture(VgNanoStyle.NoticeTexture) is { } tex
                ? new StyleBoxTexture { Texture = tex, Mode = StyleBoxTexture.StretchMode.Tile }
                : new StyleBoxFlat { BackgroundColor = VgNanoStyle.NoticeFallback };
            box.ContentMarginLeftOverride = 4;
            box.ContentMarginRightOverride = 4;
            box.ContentMarginTopOverride = 3;
            box.ContentMarginBottomOverride = 3;
            return new PanelContainer { PanelOverride = box, Margin = new Thickness(0, 4), HorizontalExpand = true };
        });
        var noticeStyle = style with { Color = VgNanoStyle.NoticeText, Bold = true, Italic = true };
        SetOnlyChild(panel, o => Block(node.Children, noticeStyle, o));
        return panel;
    }

    private static Control Space(NanoNode node, Control? old)
    {
        var space = Reuse(old, "space", () => new Control());
        var size = (float) node.AttrNumber("size", 8);
        space.MinSize = new Vector2(node.Has("width") ? ParseWidth(node.AttrText("width")) : size, size);
        return space;
    }

    private Control Scroll(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var scroll = Reuse(old, "scroll", () => new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true });
        scroll.SetHeight = (float) node.AttrNumber("height", 200);

        // The container's own scrollbars are children too: only the content is ours to replace. (Removing the
        // scrollbars left it laying nothing out, so a scroll's content drew at 0x0: the seed extractor's list.)
        var content = scroll.Children.FirstOrDefault(c => c is not ScrollBar);
        var built = Block(node.Children, style, content);
        if (built != content)
        {
            if (content != null)
                scroll.RemoveChild(content);
            built.Orphan();
            scroll.AddChild(built);
        }
        return scroll;
    }

    private Control Tabs(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var box = Reuse(old, "tabs", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true });
        var tabs = node.Children.Where(c => c.Tag == "tab").ToList();
        var local = node.AttrText("local", "tab");
        var current = view.Locals.TryGetValue(local, out var v) ? v.AsText() : string.Empty;
        var selected = tabs.FirstOrDefault(t => t.AttrText("id") == current) ?? tabs.FirstOrDefault();

        var header = tabs.Select(t => (Func<Control?, Control>) (o => Button(new NanoNode
        {
            Tag = "button",
            Attrs =
            {
                ["local"] = VgNanoValue.Of(local),
                ["value"] = VgNanoValue.Of(t.AttrText("id")),
                ["selected"] = VgNanoValue.Of(t == selected),
                ["icon"] = t.Attr("icon"),
            },
            Children = { new NanoNode { Text = t.AttrText("title", t.AttrText("id")) } },
        }, o))).ToList();

        SetChildren(box, new List<Func<Control?, Control>>
        {
            o =>
            {
                var row = Reuse(o, "tabheader", () => new WrapContainer { LayoutAxis = Axis.Horizontal, Margin = new Thickness(0, 4, 0, 4) });
                SetChildren(row, header);
                return row;
            },
            o => Block(selected?.Children ?? new List<NanoNode>(), style, o),
        });
        return box;
    }

    // --- Inputs ---

    private Control Button(NanoNode node, Control? old)
    {
        var button = Reuse(old, "button", () =>
        {
            var b = new VgNanoButton();
            b.OnPressed += _ => view.Press(b);
            return b;
        });
        button.Node = node;
        var text = node.InnerText().Trim();
        var icon = node.AttrText("icon");
        var texture = icon.Length > 0 ? VgNanoStyle.RsiState(VgNanoStyle.IconRsi, icon) : null;
        button.Icon.Texture = texture;
        button.Icon.Visible = texture != null;
        var swatch = node.Has("swatch") ? VgNanoPainting.Hex(node.AttrText("swatch")) : null;
        button.Swatch.Visible = swatch != null;
        if (swatch != null)
        {
            var size = (float) node.AttrNumber("size", 16);
            button.Swatch.MinSize = button.Swatch.SetSize = new Vector2(size, size);
            button.Swatch.PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = swatch.Value.WithAlpha(1f),
                BorderColor = VgNanoPainting.Hex(node.AttrText("border")) ?? Color.Black,
                BorderThickness = new Thickness(node.Has("border") ? 2 : 1),
            };
        }
        button.Label.Text = view.Confirming == button ? Loc.GetString("vg-nano-confirm") : text;
        button.Label.Visible = button.Label.Text.Length > 0;
        button.Selected = node.AttrFlag("selected");
        button.Color = VgNanoStyle.NamedColor(node.AttrText("color")) switch
        {
            { } c when c == VgNanoStyle.Bad => VgNanoStyle.Danger,
            var c => c,
        };
        var local = node.Has("local");
        button.Disabled = !node.AttrFlag("enabled", true) || !local && !view.Interactive;
        button.Pending = view.IsPending(button);
        return button;
    }

    private Control Toggle(NanoNode node, Control? old)
    {
        var box = Reuse(old, "toggle", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal });
        var on = node.AttrFlag("on");
        NanoNode Part(string text, string value, bool selected) => new()
        {
            Tag = "button",
            Line = node.Line,
            Attrs =
            {
                ["act"] = node.Attr("act"),
                ["arg-value"] = VgNanoValue.Of(value),
                ["selected"] = VgNanoValue.Of(selected),
                ["enabled"] = node.Has("enabled") ? node.Attr("enabled") : VgNanoValue.True,
                ["icon"] = VgNanoValue.Of(value == "1" ? node.AttrText("onicon") : node.AttrText("officon")),
            },
            Children = { new NanoNode { Text = text } },
        };
        var onNode = Part(node.AttrText("ontext", "On"), "1", on);
        var offNode = Part(node.AttrText("offtext", "Off"), "0", !on);
        SetChildren(box, new List<Func<Control?, Control>>
        {
            o => Button(onNode, o),
            o => Button(offNode, o),
        });
        return box;
    }

    private Control Number(NanoNode node, VgNanoTextStyle style, Control? old)
    {
        var value = node.AttrNumber("value", 0);
        var min = node.AttrNumber("min", double.NegativeInfinity);
        var max = node.AttrNumber("max", double.PositiveInfinity);
        var unit = node.AttrText("unit");
        var enabled = node.AttrFlag("enabled", true);
        var places = (int) node.AttrNumber("round", 2);

        var ranged = double.IsFinite(min) && double.IsFinite(max) && max > min;
        switch (node.AttrText("mode", ranged ? "bar" : "input"))
        {
            case "bar" when ranged:
            {
                var bar = Reuse(old, "number:bar", () =>
                {
                    var b = new VgNanoNumber();
                    b.OnValueSet += (n, v) =>
                    {
                        // local= keeps it client-side, like a local input.
                        if (n.Node?.Has("local") == true)
                            view.SetLocal(n.Node.AttrText("local"), VgNanoValue.Of(Math.Clamp(v, n.Min, n.Max)));
                        else
                            view.SendNumber(n.Node, v);
                    };
                    return b;
                });
                var localNumber = node.Has("local");
                if (localNumber && view.Locals.TryGetValue(node.AttrText("local"), out var lv))
                    value = lv.AsNumber();
                bar.Node = node;
                bar.Min = min;
                bar.Max = max;
                bar.Step = node.Has("step") ? Math.Abs(node.AttrNumber("step", 1)) : NiceStep(max - min);
                bar.Places = node.Has("round") ? places : Math.Max(0, (int) -Math.Floor(Math.Log10(bar.Step) + 1e-9));
                bar.Unit = unit;
                bar.Fill = VgNanoStyle.NamedColor(node.AttrText("color")) ?? VgNanoStyle.Link;
                bar.Disabled = !enabled || !localNumber && !view.Interactive;
                bar.ToolTip = node.Has("tooltip") ? node.AttrText("tooltip") : Loc.GetString("vg-nano-number-tooltip");
                bar.SetServerValue(value);
                bar.UpdateLabel();
                return bar;
            }
            case "slider":
            {
                var slider = Reuse(old, "number:slider", () =>
                {
                    var s = new VgNanoSlider { HorizontalExpand = true, MinWidth = 150 };
                    s.OnReleased += _ => view.SendNumber(s.Node, s.Value);
                    return s;
                });
                slider.Node = node;
                slider.MinValue = (float) (double.IsFinite(min) ? min : 0);
                slider.MaxValue = (float) (double.IsFinite(max) ? max : 100);
                if (!slider.Grabbed)
                    slider.SetValueWithoutEvent((float) value);
                slider.Disabled = !enabled || !view.Interactive;
                return slider;
            }
            case "input":
            {
                var edit = Reuse(old, "number:input", () =>
                {
                    var e = new VgNanoLineEdit { MinWidth = 80 };
                    e.OnTextEntered += args =>
                    {
                        if (double.TryParse(args.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                            view.SendNumber(e.Node, n);
                    };
                    return e;
                });
                edit.Node = node;
                if (!edit.HasKeyboardFocus())
                    edit.Text = VgNanoValue.FormatNumber(NanoFunctions.Round(value, places));
                edit.Editable = enabled && view.Interactive;
                return edit;
            }
        }

        var box = Reuse(old, "number", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal });
        var steps = node.AttrText("steps", "1")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Abs(d) : 0)
            .Where(d => d > 0)
            .Distinct()
            .OrderBy(d => d)
            .ToList();
        if (steps.Count == 0)
            steps.Add(1);

        NanoNode Step(double delta) => new()
        {
            Tag = "button",
            Line = node.Line,
            Attrs =
            {
                ["act"] = node.Attr("act"),
                ["arg-value"] = VgNanoValue.Of(VgNanoValue.FormatNumber(Math.Clamp(value + delta, min, max))),
                ["enabled"] = VgNanoValue.Of(enabled && (delta < 0 ? value > min : value < max)),
            },
            Children = { new NanoNode { Text = delta < 0 ? "-" : "+" } },
        };

        var builders = new List<Func<Control?, Control>>();
        foreach (var step in Enumerable.Reverse(steps))
        {
            var n = Step(-step);
            builders.Add(o => Button(n, o));
        }
        var text = VgNanoValue.FormatNumber(NanoFunctions.Round(value, places)) + (unit.Length > 0 ? " " + unit : string.Empty);
        builders.Add(o =>
        {
            var label = Reuse(o, "number:value", () => new Label { Align = Label.AlignMode.Center, MinWidth = 80 });
            label.Text = " " + text + " ";
            label.FontOverride = style.Font;
            label.FontColorOverride = style.Color;
            return label;
        });
        foreach (var step in steps)
        {
            var n = Step(step);
            builders.Add(o => Button(n, o));
        }
        SetChildren(box, builders);
        return box;
    }

    /// <summary>A round step for a range: about 1/200 of it, as 1, 2 or 5 times a power of ten.</summary>
    private static double NiceStep(double range)
    {
        var raw = range / 200;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var mantissa = raw / power;
        return (mantissa < 1.5 ? 1 : mantissa < 3.5 ? 2 : mantissa < 7.5 ? 5 : 10) * power;
    }

    private static Control Bar(NanoNode node, Control? old)
    {
        var bar = Reuse(old, "bar", () => new VgNanoBar());
        var value = node.AttrNumber("value", 0);
        var min = node.AttrNumber("min", 0);
        var max = node.AttrNumber("max", 100);
        bar.Fraction = max == min ? 0 : (float) ((value - min) / (max - min));
        bar.Fill = VgNanoStyle.NamedColor(node.AttrText("color")) ?? VgNanoStyle.Link;
        bar.Label.Text = node.InnerText().Trim();
        if (node.Has("width"))
        {
            var width = ParseWidth(node.AttrText("width"));
            bar.MinWidth = width >= 1 ? width : 236;
        }
        return bar;
    }

    /// <summary>One picture of /Textures/_VG/pda_icons/ in the text; with <c>act</c> it is a button.</summary>
    private Control Img(NanoNode node, Control? old)
    {
        var img = Reuse(old, "img", () =>
        {
            var c = new VgNanoCanvas { VerticalAlignment = Control.VAlignment.Center };
            c.OnAct += (_, _) => { if (c.Node != null) view.SendAction(c.Node, null); };
            return c;
        });
        img.Node = node;
        img.Images.Clear();
        if (VgNanoStyle.Texture(new ResPath($"/Textures/_VG/pda_icons/{node.AttrText("src")}.png")) is { } texture)
        {
            img.MinSize = img.SetSize = texture.Size;
            img.Images.Add(new VgNanoCanvas.Image(texture, Vector2.Zero, node.Has("act") ? "act" : null, null));
        }
        return img;
    }

    /// <summary>
    /// A vg13 photo's picture: <c>id</c> is its scene (what the server sent), <c>size</c> its tiles a side,
    /// <c>width</c> how wide it is shown, <c>tint</c> gives it a PDA screen's colour.
    /// </summary>
    private static Control Photo(NanoNode node, Control? old)
    {
        var photo = Reuse(old, "photo", () => new Content.Client._VG.Photography.VgPhotoView { HorizontalAlignment = Control.HAlignment.Left });
        var width = (float) node.AttrNumber("width", 192);
        photo.SetSize = new Vector2(width, width);
        photo.Tint = node.AttrFlag("tint");
        photo.Show(new NetEntity((int) node.AttrNumber("id", 0)), (int) node.AttrNumber("size", 3));
        return photo;
    }

    /// <summary>A canvas to paint on (vg13's paintTool.js); see <see cref="VgNanoPainting"/>.</summary>
    private Control Painting(NanoNode node, Control? old)
    {
        var painting = Reuse(old, "painting", () => new VgNanoPainting(view));
        painting.Apply(node);
        return painting;
    }

    /// <summary>vg13's Import and Template tabs for a <c>&lt;painting&gt;</c>; see <see cref="VgNanoPaintingTools"/>.</summary>
    private Control PaintingTools(NanoNode node, Control? old)
    {
        var tools = Reuse(old, "paintingtools:" + node.AttrText("panel"), () => new VgNanoPaintingTools(view, node.AttrText("panel")));
        tools.Apply(node);
        return tools;
    }

    private Control Canvas(NanoNode node, Control? old)
    {
        var canvas = Reuse(old, "canvas", () =>
        {
            var c = new VgNanoCanvas { HorizontalAlignment = Control.HAlignment.Left };
            c.OnAct += (act, arg) => view.SendAction(act, arg == null ? new() : new() { ["arg"] = arg });
            return c;
        });
        canvas.MinSize = canvas.SetSize = new Vector2((float) node.AttrNumber("width", 32), (float) node.AttrNumber("height", 32));

        var dir = node.AttrText("dir");
        canvas.Images.Clear();
        if (node.Attr("images") is { Kind: VgNanoKind.List, Items: { } items })
        {
            foreach (var item in items)
            {
                if (VgNanoStyle.Texture(new ResPath($"/Textures/_VG/pda_icons/{dir}/{item.Get("src").AsText()}.png")) is not { } texture)
                    continue;
                var act = item.Get("act");
                var arg = item.Get("arg");
                canvas.Images.Add(new VgNanoCanvas.Image(texture,
                    new Vector2((float) item.Get("x").AsNumber(), (float) item.Get("y").AsNumber()),
                    act.IsNull ? null : act.AsText(), arg.IsNull ? null : arg.AsText()));
            }
        }
        return canvas;
    }

    private static Control Icon(NanoNode node, Control? old)
    {
        var rect = Reuse(old, "icon", () => new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepCentered,
            MinSize = new Vector2(18, 18),
            VerticalAlignment = Control.VAlignment.Center,
        });
        rect.Texture = VgNanoStyle.RsiState(VgNanoStyle.IconRsi, node.AttrText("name"));
        return rect;
    }

    private Control Sprite(NanoNode node, Control? old)
    {
        var scale = (float) node.AttrNumber("scale", 1);
        var entity = node.Attr("entity");
        if (entity.Kind == VgNanoKind.Entity)
        {
            var sprite = Reuse(old, "sprite:entity", () => new SpriteView { OverrideDirection = Direction.South });
            sprite.Scale = new Vector2(scale, scale);
            var entitySize = (float) node.AttrNumber("size", 32) * scale;
            sprite.SetSize = new Vector2(entitySize, entitySize);
            sprite.SetEntity(entity.Entity);
            return sprite;
        }

        var proto = Reuse(old, "sprite:proto", () => new EntityPrototypeView());
        proto.Scale = new Vector2(scale, scale);
        // A fixed box (32 px, vg13's icon size, at scale 1), so rows line up and an empty sprite still takes its room.
        var size = (float) node.AttrNumber("size", 32) * scale;
        proto.SetSize = new Vector2(size, size);
        var id = node.AttrText("proto");
        proto.SetPrototype(IoCManager.Resolve<IPrototypeManager>().HasIndex<EntityPrototype>(id) ? new EntProtoId(id) : (EntProtoId?) null);
        return proto;
    }

    private Control Input(NanoNode node, Control? old)
    {
        var edit = Reuse(old, "input", () =>
        {
            var e = new VgNanoLineEdit();
            e.OnTextChanged += args =>
            {
                if (e.Node?.Has("local") == true)
                    view.SetLocal(e.Node.AttrText("local"), VgNanoValue.Of(args.Text));
            };
            e.OnTextEntered += args =>
            {
                // A local input with an act sends it on Enter with its arg-* attributes (a form's submit).
                if (e.Node == null)
                    return;
                if (!e.Node.Has("local"))
                    view.SendAction(e.Node, new Dictionary<string, string> { ["value"] = args.Text });
                else if (e.Node.Has("act"))
                    view.SendAction(e.Node, null);
            };
            return e;
        });
        edit.Node = node;
        edit.PlaceHolder = node.AttrText("placeholder");
        edit.MinWidth = node.Has("width") ? ParseWidth(node.AttrText("width")) : 150;
        var local = node.Has("local");
        if (!edit.HasKeyboardFocus())
        {
            var text = local && view.Locals.TryGetValue(node.AttrText("local"), out var lv) ? lv.AsText() : node.AttrText("value");
            if (edit.Text != text)
                edit.Text = text;
        }
        edit.Editable = local || view.Interactive && node.AttrFlag("enabled", true);
        return edit;
    }

    /// <summary>
    /// Text over several lines (vg13's <c>input() as message</c>), kept in <c>local</c> state; a button sends it.
    /// <c>value</c> is what it starts with.
    /// </summary>
    private Control TextArea(NanoNode node, Control? old)
    {
        var area = Reuse(old, "textarea", () => new VgNanoTextArea(view));
        area.SetHeight = (float) node.AttrNumber("height", 120);
        area.Seed(node.AttrText("local"), node.AttrText("value"));
        return area;
    }

    private Control Select(NanoNode node, Control? old)
    {
        var option = Reuse(old, "select", () =>
        {
            var o = new VgNanoOption();
            o.OnItemSelected += args =>
            {
                o.SelectId(args.Id);
                if (o.Node == null || args.Id < 0 || args.Id >= o.Values.Count)
                    return;
                var value = o.Values[args.Id];
                if (o.Node.Has("local"))
                    view.SetLocal(o.Node.AttrText("local"), VgNanoValue.Of(value));
                else
                    view.SendAction(o.Node, new Dictionary<string, string> { ["value"] = value });
            };
            return o;
        });
        option.Node = node;
        if (node.Has("width"))
            option.MinWidth = ParseWidth(node.AttrText("width"));

        var values = new List<string>();
        var texts = new List<string>();
        var opts = node.Attr("options");
        foreach (var item in opts.Kind == VgNanoKind.List ? opts.Items! : new List<VgNanoValue>())
        {
            if (item.Kind == VgNanoKind.Map)
            {
                values.Add(item.Get("value").AsText());
                texts.Add(item.Get("text").IsNull ? item.Get("value").AsText() : item.Get("text").AsText());
            }
            else
            {
                values.Add(item.AsText());
                texts.Add(item.AsText());
            }
        }

        if (!option.Values.SequenceEqual(values) || !option.Texts.SequenceEqual(texts))
        {
            option.Clear();
            for (var i = 0; i < texts.Count; i++)
            {
                option.AddItem(texts[i], i);
            }
            option.Values = values;
            option.Texts = texts;
        }

        var local = node.Has("local");
        var current = local && view.Locals.TryGetValue(node.AttrText("local"), out var lv) ? lv.AsText() : node.AttrText("value");
        var index = values.IndexOf(current);
        if (index >= 0 && option.SelectedId != index)
            option.SelectId(index);
        option.Disabled = !local && (!view.Interactive || !node.AttrFlag("enabled", true));
        return option;
    }

    private Control CheckBox(NanoNode node, Control? old)
    {
        var check = Reuse(old, "checkbox", () =>
        {
            var c = new VgNanoCheckBox();
            c.OnToggled += args =>
            {
                if (c.Node == null)
                    return;
                if (c.Node.Has("local"))
                    view.SetLocal(c.Node.AttrText("local"), VgNanoValue.Of(args.Pressed));
                else
                    view.SendAction(c.Node, new Dictionary<string, string> { ["value"] = args.Pressed ? "1" : "0" });
            };
            return c;
        });
        check.Node = node;
        check.Text = node.InnerText().Trim();
        var local = node.Has("local");
        check.Pressed = local && view.Locals.TryGetValue(node.AttrText("local"), out var lv) ? lv.Truthy : node.AttrFlag("checked");
        check.Disabled = !local && (!view.Interactive || !node.AttrFlag("enabled", true));
        return check;
    }
}

public sealed class VgNanoSlider : Slider
{
    public NanoNode? Node;
}

/// <summary>A text box in vg13's look: 12px text in a slim dark box, not SS14's tall line edit.</summary>
public sealed class VgNanoLineEdit : LineEdit
{
    public NanoNode? Node;

    private static readonly Dictionary<VgNanoTheme, Stylesheet> Sheets = new();

    public VgNanoLineEdit()
    {
        if (!Sheets.TryGetValue(VgNanoStyle.Current, out var sheet))
            Sheets[VgNanoStyle.Current] = sheet = MakeSheet();
        Stylesheet = sheet;
        MinHeight = 18;
        Margin = new Thickness(0, 0, 5, 2);
    }

    private static Stylesheet MakeSheet()
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = VgNanoStyle.Current.Input,
            BorderColor = VgNanoStyle.BarBorder,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 4,
            ContentMarginTopOverride = 1,
            ContentMarginBottomOverride = 1,
        };
        var element = new SelectorElement(typeof(LineEdit), null, null, null);
        var placeholder = new SelectorElement(typeof(LineEdit), null, null, new[] { LineEdit.StylePseudoClassPlaceholder });
        return new Stylesheet(new[]
        {
            new StyleRule(element, new[]
            {
                new StyleProperty("font", VgNanoStyle.Font(VgNanoStyle.BodyPx)),
                new StyleProperty("font-color", VgNanoStyle.Current.Input == Color.White ? Color.Black : VgNanoStyle.Text),
                new StyleProperty(LineEdit.StylePropertyStyleBox, box),
                new StyleProperty(LineEdit.StylePropertyCursorColor, VgNanoStyle.Current.Input == Color.White ? Color.Black : VgNanoStyle.Text),
                new StyleProperty(LineEdit.StylePropertySelectionColor, VgNanoStyle.Link.WithAlpha(0.6f)),
            }),
            new StyleRule(placeholder, new[] { new StyleProperty("font-color", VgNanoTheme.Default.Disabled) }),
        });
    }
}

public sealed class VgNanoOption : OptionButton
{
    public NanoNode? Node;
    public List<string> Values = new();
    public List<string> Texts = new();
}

public sealed class VgNanoCheckBox : CheckBox
{
    public NanoNode? Node;
}

/// <summary>A box of editable text over several lines. The engine's text edit has no change event, so it is watched.</summary>
public sealed class VgNanoTextArea : PanelContainer
{
    private readonly VgNanoView _view;
    private readonly TextEdit _edit = new() { Editable = true };
    private string _local = string.Empty;
    private string _last = string.Empty;
    private bool _seeded;

    public VgNanoTextArea(VgNanoView view)
    {
        _view = view;
        HorizontalExpand = true;
        Margin = new Thickness(0, 0, 5, 2);
        PanelOverride = new Robust.Client.Graphics.StyleBoxFlat
        {
            BackgroundColor = new Color(0, 0, 0, 0.6f),
            BorderColor = new Color(64, 98, 138),
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 3,
            ContentMarginTopOverride = 2,
        };
        AddChild(_edit);
    }

    public void Seed(string local, string value)
    {
        _local = local;
        if (_seeded)
            return;
        _seeded = true;
        _last = value;
        _edit.TextRope = new Rope.Leaf(value);
        if (local.Length > 0)
            _view.Locals[local] = VgNanoValue.Of(value);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var text = Rope.Collapse(_edit.TextRope);
        if (text == _last)
            return;
        _last = text;
        _view.SetLocal(_local, VgNanoValue.Of(text));
    }
}
