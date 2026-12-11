using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Shared._VG.VGUI;
using Content.Shared._VG.VGUI.Templates;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.VGUI;

/// <summary>
/// Turns an evaluated template (<see cref="VgUiNode"/>s) into engine controls. Each render reuses the
/// controls from the last one wherever the same kind of thing is in the same place, so scroll
/// positions, focus and half-typed text survive updates.
/// </summary>
public sealed class VgUiRenderer(VgUiView view)
{
    private VgUiPalette P => view.Palette;

    private static readonly HashSet<string> TextTags = new() { "b", "i", "u", "tt", "good", "average", "bad", "highlight", "color", "label" };

    private static readonly HashSet<string> InlineControls = new()
    {
        "button", "toggle", "number", "bar", "icon", "sprite", "input", "select", "checkbox",
    };

    private static bool IsInline(VgUiNode n) => n.IsText || TextTags.Contains(n.Tag) || InlineControls.Contains(n.Tag);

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
    public Control Block(List<VgUiNode> nodes, VgUiTextStyle style, Control? old, int gap = 0)
    {
        var box = Reuse(old, "block", () => new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        });
        box.SeparationOverride = gap;

        var builders = new List<Func<Control?, Control>>();
        var run = new List<VgUiNode>();
        nodes = SplitTextTags(nodes);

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
            if (TextTags.Contains(node.Tag) && node.Children.Any(c => !IsInline(c)))
            {
                // A block inside a text tag (<tt><row>...</row></tt>): drawn as a block, in the tag's style.
                EndRun();
                var styled = node;
                builders.Add(o => Block(styled.Children, TextStyleFor(styled, style), o));
                continue;
            }
            if (IsInline(node))
            {
                run.Add(node);
                continue;
            }
            if (node.Tag == "br")
            {
                // A break with nothing before it on its line (HTML's <br><br>) leaves an empty line.
                if (run.All(n => n.IsText && string.IsNullOrWhiteSpace(n.Text)))
                {
                    run.Clear();
                    builders.Add(o => Reuse(o, "br", () => new Control { MinHeight = 16 }));
                }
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

    /// <summary>
    /// Splits text tags at the line breaks and blocks inside them (<c>&lt;tt&gt;a&lt;br/&gt;b&lt;/tt&gt;</c> becomes
    /// <c>&lt;tt&gt;a&lt;/tt&gt;&lt;br/&gt;&lt;tt&gt;b&lt;/tt&gt;</c>), so a break inside bold or monospace text still
    /// ends the line. A block keeps its tag around it, for the style.
    /// </summary>
    private static List<VgUiNode> SplitTextTags(List<VgUiNode> nodes)
    {
        if (!nodes.Any(NeedsSplit))
            return nodes;

        var result = new List<VgUiNode>();
        foreach (var node in nodes)
        {
            if (!NeedsSplit(node))
            {
                result.Add(node);
                continue;
            }

            var part = new List<VgUiNode>();
            void Flush()
            {
                if (part.Count == 0)
                    return;
                result.Add(WithChildren(node, part.ToList()));
                part.Clear();
            }

            foreach (var child in SplitTextTags(node.Children))
            {
                if (child.Tag == "br")
                {
                    Flush();
                    result.Add(child);
                }
                else if (IsInline(child) && !(TextTags.Contains(child.Tag) && child.Children.Any(c => !IsInline(c))))
                {
                    part.Add(child);
                }
                else
                {
                    Flush();
                    result.Add(WithChildren(node, new List<VgUiNode> { child }));
                }
            }
            Flush();
        }
        return result;
    }

    private static bool NeedsSplit(VgUiNode node)
    {
        return TextTags.Contains(node.Tag)
               && node.Children.Any(c => c.Tag == "br" || !IsInline(c) || NeedsSplit(c));
    }

    private static VgUiNode WithChildren(VgUiNode node, List<VgUiNode> children)
    {
        return new VgUiNode { Tag = node.Tag, Attrs = node.Attrs, Line = node.Line, Children = children };
    }

    private abstract record FlowItem;

    private sealed record WordItem(string Text, VgUiTextStyle Style) : FlowItem
    {
        public string Text { get; set; } = Text;
    }

    private sealed record ControlItem(VgUiNode Node, VgUiTextStyle Style) : FlowItem;

    /// <summary>Text and inline controls laid out left to right, wrapping, word by word.</summary>
    public Control Flow(List<VgUiNode> nodes, VgUiTextStyle style, Control? old)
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

    private void Flatten(List<VgUiNode> nodes, VgUiTextStyle style, List<FlowItem> items)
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

    private static void AddWords(string text, VgUiTextStyle style, List<FlowItem> items)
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

    private static Control Word(string text, VgUiTextStyle style, Control? old)
    {
        var label = Reuse(old, "word", () => new Label());
        label.Text = text;
        label.FontOverride = style.Font;
        label.FontColorOverride = style.Color;
        return label;
    }

    private VgUiTextStyle TextStyleFor(VgUiNode node, VgUiTextStyle style)
    {
        switch (node.Tag)
        {
            case "b":
                return style with { Bold = true };
            case "i":
                return style with { Italic = true };
            case "u":
                return style with { Underline = true };
            case "tt":
                return style with { Mono = true };
            case "good":
                return style with { Color = P.Good, Bold = style.Bold || P.StatusBold };
            case "average":
                return style with { Color = P.Average, Bold = style.Bold || P.StatusBold };
            case "bad":
                return style with { Color = P.Bad, Bold = style.Bold || P.StatusBold };
            case "highlight":
                return style with { Color = P.Highlight };
            case "label":
                return style with { Color = P.Label };
            case "color":
                return P.NamedColor(node.AttrText("value")) is { } c ? style with { Color = c } : style;
        }
        return style;
    }

    private VgUiTextStyle Heading(string tag, VgUiTextStyle style)
    {
        var px = tag switch
        {
            "h1" => 18,
            "h2" => 16,
            "h4" => 12,
            _ => 14,
        };
        return style with { Color = P.Heading, Bold = true, Px = px };
    }

    // --- Tags ---

    /// <summary>One tag (or a run of text) as one control, with the attributes every tag takes.</summary>
    public Control Item(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        if (node.IsText || TextTags.Contains(node.Tag))
            return Flow(new List<VgUiNode> { node }, style, old);
        return Element(node, style, old);
    }

    private Control Element(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        // A width wraps the tag in a sizing box (bar, input and select size themselves).
        if (node.Has("width") && node.Tag is not ("bar" or "input" or "select" or "space"))
        {
            var width = ParseWidth(node.AttrText("width"));
            if (width > 0)
            {
                var box = Reuse(old, "width", () => new VgUiWidth());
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

    private Control Core(VgUiNode node, VgUiTextStyle style, Control? old)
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
            "divider" or "hr" => Reuse(old, "divider", () => new VgUiDivider()),
            "space" => Space(node, old),
            "html" => Html(node, style, old),
            "scroll" => Scroll(node, style, old),
            "tabs" => Tabs(node, style, old),
            "button" => Button(node, old),
            "toggle" => Toggle(node, old),
            "number" => Number(node, style, old),
            "bar" => Bar(node, old),
            "icon" => Icon(node, old),
            "sprite" => Sprite(node, old),
            "input" => Input(node, old),
            "select" => Select(node, old),
            "checkbox" => CheckBox(node, old),
            "colorpicker" => ColorPicker(node, old),
            "tab" => Block(node.Children, style, old),
            _ => Unknown(node, style, old),
        };

        if (node.Has("tooltip"))
            control.ToolTip = node.AttrText("tooltip");
        return control;
    }

    private Control Unknown(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        view.Error($"line {node.Line}: unknown tag <{node.Tag}>");
        return Block(node.Children, style, old);
    }

    private Control Section(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var box = Reuse(old, "section", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true });
        var title = node.AttrText("title");
        var heading = Heading("h3", style);
        SetChildren(box, new List<Func<Control?, Control>>
        {
            o =>
            {
                var flow = Flow(new List<VgUiNode> { new() { Text = title } }, heading, o is PanelContainer p ? p.GetChild(0) : o);
                flow.Margin = new Thickness(0, 12, 0, 6);
                flow.Visible = title.Length > 0;
                if (!P.HeadingRule)
                    return flow;
                // tgui's section title: a line under it in the primary colour.
                var ruled = o as PanelContainer ?? new PanelContainer
                {
                    PanelOverride = new StyleBoxFlat
                    {
                        BorderColor = P.Divider,
                        BorderThickness = new Thickness(0, 0, 0, 2),
                        ContentMarginBottomOverride = 2,
                    },
                    HorizontalExpand = true,
                };
                ruled.Visible = flow.Visible;
                if (flow.Parent != ruled)
                {
                    flow.Orphan();
                    ruled.AddChild(flow);
                }
                flow.Margin = new Thickness(0, 12, 0, 0);
                ruled.Margin = new Thickness(0, 0, 0, 6);
                return ruled;
            },
            o => Block(node.Children, style, o),
        });
        return box;
    }

    private Control HeadingTag(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var flow = Flow(node.Children, Heading(node.Tag, style), old);
        flow.Margin = new Thickness(0, 12, 0, 6);
        return flow;
    }

    private Control Row(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var row = Reuse(old, "row", () => new VgUiRow());
        var label = node.AttrText("label");
        var hasLabel = !node.AttrFlag("wide") && node.Has("label");
        row.LabelWidth = node.Has("labelwidth") ? ParseWidth(node.AttrText("labelwidth")) : 0.3f;

        var oldLabel = row.LabelControl;
        var oldContent = row.ContentControl;
        Control? newLabel = null;
        if (hasLabel)
            newLabel = Flow(new List<VgUiNode> { new() { Text = label } }, style with { Color = P.Label }, oldLabel);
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

    private List<Func<Control?, Control>> ItemBuilders(List<VgUiNode> children, VgUiTextStyle style)
    {
        return children
            .Where(c => !(c.IsText && string.IsNullOrWhiteSpace(c.Text)) && c.Tag != "br")
            .Select(c => (Func<Control?, Control>) (o => Item(c, style, o)))
            .ToList();
    }

    private Control HBox(VgUiNode node, VgUiTextStyle style, Control? old)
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

    private Control Columns(VgUiNode node, VgUiTextStyle style, Control? old)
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

    private Control Panel(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var panel = Reuse(old, "panel", () => new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = P.PanelBackground,
                BorderColor = P.PanelBorder,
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

    private Control Notice(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var panel = Reuse(old, "notice", () =>
        {
            StyleBox box = P.NoticeTexture && VgUiStyle.Texture(VgUiStyle.NoticeTexture) is { } tex
                ? new StyleBoxTexture { Texture = tex, Mode = StyleBoxTexture.StretchMode.Tile }
                : new StyleBoxFlat { BackgroundColor = P.NoticeBackground };
            box.ContentMarginLeftOverride = 4;
            box.ContentMarginRightOverride = 4;
            box.ContentMarginTopOverride = 3;
            box.ContentMarginBottomOverride = 3;
            return new PanelContainer { PanelOverride = box, Margin = new Thickness(0, 4), HorizontalExpand = true };
        });
        var noticeStyle = style with { Color = P.NoticeText, Bold = P.NoticeBold, Italic = true, Px = P.NoticePx };
        SetOnlyChild(panel, o => Block(node.Children, noticeStyle, o));
        return panel;
    }

    private static readonly System.Text.RegularExpressions.Regex HtmlRule =
        new(@"<hr\s*/?>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// vg13 HTML the server built (a requests console's message log, a report), drawn as vg13 draws it. Only for text
    /// the game writes: player text in it must already be escaped or stripped of tags.
    /// </summary>
    private Control Html(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        // Each <hr> is a divider between the parts.
        var parts = HtmlRule.Split(node.AttrText("value"));
        var box = Reuse(old, "html", () => new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        });
        var builders = new List<Func<Control?, Control>>();
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                builders.Add(o => Reuse(o, "divider", () => new VgUiDivider()));
            var part = parts[i];
            if (part.Trim().Length > 0)
                builders.Add(o => HtmlLabel(part, style, o));
        }
        SetChildren(box, builders);
        return box;
    }

    private Control HtmlLabel(string html, VgUiTextStyle style, Control? old)
    {
        var label = Reuse(old, "htmltext", () => new RichTextLabel { HorizontalExpand = true });
        // The theme's own colours for vg13's good/average/bad/highlight classes (common.css differs from goonchat).
        foreach (var (cls, color) in new[] { ("good", P.Good), ("average", P.Average), ("bad", P.Bad), ("highlight", P.Highlight) })
        {
            html = html.Replace($"class='{cls}'", $"color='{color.ToHexNoAlpha()}'").Replace($"class=\"{cls}\"", $"color='{color.ToHexNoAlpha()}'");
        }
        // vgspan is vg13's chat styling (Content.Client/_VG/Chat/VgSpanTag.cs): the label must allow every tag for it.
        // It sizes text against the chat's font size; scale that to the window's.
        var chatPx = Content.Client._VG.Chat.VgChatFonts.PixelSize(IoCManager.Resolve<Robust.Shared.Configuration.IConfigurationManager>());
        var scale = (style.Px / (float) Math.Max(1, chatPx)).ToString("0.###", CultureInfo.InvariantCulture);
        var markup = $"[vgspan=\"{style.Color.ToHex()}{(style.Bold ? " +b" : "")} x{scale}\"]{Content.Shared._VG.Chat.VgHtml.ToMarkup(html)}[/vgspan]";
        label.SetMessage(Robust.Shared.Utility.FormattedMessage.FromMarkupPermissive(markup), tagsAllowed: null);
        return label;
    }

    private static Control Space(VgUiNode node, Control? old)
    {
        var space = Reuse(old, "space", () => new Control());
        var size = (float) node.AttrNumber("size", 8);
        space.MinSize = new Vector2(node.Has("width") ? ParseWidth(node.AttrText("width")) : size, size);
        return space;
    }

    private Control Scroll(VgUiNode node, VgUiTextStyle style, Control? old)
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

    private Control Tabs(VgUiNode node, VgUiTextStyle style, Control? old)
    {
        var box = Reuse(old, "tabs", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true });
        var tabs = node.Children.Where(c => c.Tag == "tab").ToList();
        var local = node.AttrText("local", "tab");
        var current = view.Locals.TryGetValue(local, out var v) ? v.AsText() : string.Empty;
        var selected = tabs.FirstOrDefault(t => t.AttrText("id") == current) ?? tabs.FirstOrDefault();

        var header = tabs.Select(t => (Func<Control?, Control>) (o => Button(new VgUiNode
        {
            Tag = "button",
            Attrs =
            {
                ["local"] = VgUiValue.Of(local),
                ["value"] = VgUiValue.Of(t.AttrText("id")),
                ["selected"] = VgUiValue.Of(t == selected),
                ["icon"] = t.Attr("icon"),
            },
            Children = { new VgUiNode { Text = t.AttrText("title", t.AttrText("id")) } },
        }, o))).ToList();

        SetChildren(box, new List<Func<Control?, Control>>
        {
            o =>
            {
                var row = Reuse(o, "tabheader", () => new WrapContainer { LayoutAxis = Axis.Horizontal, Margin = new Thickness(0, 4, 0, 4) });
                SetChildren(row, header);
                return row;
            },
            o => Block(selected?.Children ?? new List<VgUiNode>(), style, o),
        });
        return box;
    }

    // --- Inputs ---

    private Control Button(VgUiNode node, Control? old)
    {
        var button = Reuse(old, "button", () =>
        {
            var b = new VgUiButton();
            b.OnPressed += _ => view.Press(b);
            return b;
        });
        button.Node = node;
        var text = node.InnerText().Trim();
        var icon = node.AttrText("icon");
        var texture = icon.Length > 0 ? VgUiStyle.RsiState(VgUiStyle.IconRsi, icon) : null;
        var iconSize = 18f;
        var iconScale = 1f;
        if (node.Has("rsi"))
        {
            // An RSI state as the button's picture (vg13's links around an icon, like the chem master's pills, which
            // vg13 blows up to 64 px and crops to 32: scale="2").
            texture = RsiTexture(node);
            iconSize = (float) node.AttrNumber("size", 32);
            iconScale = (float) node.AttrNumber("scale", 1);
        }
        button.Icon.MinSize = new Vector2(iconSize, iconSize);
        button.Icon.SetSize = node.Has("rsi") ? new Vector2(iconSize, iconSize) : new Vector2(float.NaN, float.NaN);
        button.Icon.TextureScale = new Vector2(iconScale, iconScale);
        button.Icon.RectClipContent = iconScale > 1;
        button.Icon.Texture = texture;
        button.Icon.Visible = texture != null;
        button.Label.Text = view.Confirming == button ? Loc.GetString("vgui-confirm") : text;
        button.Label.Visible = button.Label.Text.Length > 0;
        button.Selected = node.AttrFlag("selected");
        button.Color = P.NamedColor(node.AttrText("color")) switch
        {
            { } c when c == P.Bad => P.Danger,
            var c => c,
        };
        // Client-side buttons (local state, closing the window) work whatever the status.
        var local = node.Has("local") || node.Has("close");
        button.Disabled = !node.AttrFlag("enabled", true) || !local && !view.Interactive;
        button.Pending = view.IsPending(button);
        return button;
    }

    private Control Toggle(VgUiNode node, Control? old)
    {
        var box = Reuse(old, "toggle", () => new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal });
        var on = node.AttrFlag("on");
        VgUiNode Part(string text, string value, bool selected) => new()
        {
            Tag = "button",
            Line = node.Line,
            Attrs =
            {
                ["act"] = node.Attr("act"),
                ["arg-value"] = VgUiValue.Of(value),
                ["selected"] = VgUiValue.Of(selected),
                ["enabled"] = node.Has("enabled") ? node.Attr("enabled") : VgUiValue.True,
                ["icon"] = VgUiValue.Of(value == "1" ? node.AttrText("onicon") : node.AttrText("officon")),
            },
            Children = { new VgUiNode { Text = text } },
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

    private Control Number(VgUiNode node, VgUiTextStyle style, Control? old)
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
                    var b = new VgUiNumber();
                    b.OnValueSet += (n, v) => view.SendNumber(n.Node, v);
                    return b;
                });
                bar.Node = node;
                bar.Min = min;
                bar.Max = max;
                bar.Step = node.Has("step") ? Math.Abs(node.AttrNumber("step", 1)) : NiceStep(max - min);
                bar.Places = node.Has("round") ? places : Math.Max(0, (int) -Math.Floor(Math.Log10(bar.Step) + 1e-9));
                bar.Unit = unit;
                bar.Fill = P.NamedColor(node.AttrText("color")) ?? P.Link;
                bar.Disabled = !enabled || !view.Interactive;
                bar.ToolTip = node.Has("tooltip") ? node.AttrText("tooltip") : Loc.GetString("vgui-number-tooltip");
                bar.SetServerValue(value);
                bar.UpdateLabel();
                return bar;
            }
            case "slider":
            {
                var slider = Reuse(old, "number:slider", () =>
                {
                    var s = new VgUiSlider { HorizontalExpand = true, MinWidth = 150 };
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
                    var e = new VgUiLineEdit { MinWidth = 80 };
                    e.OnTextEntered += args =>
                    {
                        if (double.TryParse(args.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                            view.SendNumber(e.Node, n);
                    };
                    return e;
                });
                edit.Node = node;
                if (!edit.HasKeyboardFocus())
                    edit.Text = VgUiValue.FormatNumber(VgUiFunctions.Round(value, places));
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

        VgUiNode Step(double delta) => new()
        {
            Tag = "button",
            Line = node.Line,
            Attrs =
            {
                ["act"] = node.Attr("act"),
                ["arg-value"] = VgUiValue.Of(VgUiValue.FormatNumber(Math.Clamp(value + delta, min, max))),
                ["enabled"] = VgUiValue.Of(enabled && (delta < 0 ? value > min : value < max)),
            },
            Children = { new VgUiNode { Text = delta < 0 ? "-" : "+" } },
        };

        var builders = new List<Func<Control?, Control>>();
        foreach (var step in Enumerable.Reverse(steps))
        {
            var n = Step(-step);
            builders.Add(o => Button(n, o));
        }
        var text = VgUiValue.FormatNumber(VgUiFunctions.Round(value, places)) + (unit.Length > 0 ? " " + unit : string.Empty);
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

    private Control Bar(VgUiNode node, Control? old)
    {
        var bar = Reuse(old, "bar", () => new VgUiBar());
        var value = node.AttrNumber("value", 0);
        var min = node.AttrNumber("min", 0);
        var max = node.AttrNumber("max", 100);
        bar.Fraction = max == min ? 0 : (float) ((value - min) / (max - min));
        bar.Fill = P.NamedColor(node.AttrText("color")) ?? P.Link;
        bar.Label.Text = node.InnerText().Trim();
        if (node.Has("width"))
        {
            var width = ParseWidth(node.AttrText("width"));
            bar.MinWidth = width >= 1 ? width : 236;
        }
        return bar;
    }

    private Control Icon(VgUiNode node, Control? old)
    {
        var rect = Reuse(old, "icon", () => new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepCentered,
            MinSize = new Vector2(18, 18),
            VerticalAlignment = Control.VAlignment.Center,
        });
        rect.Texture = VgUiStyle.RsiState(VgUiStyle.IconRsi, node.AttrText("name"));
        return rect;
    }

    /// <summary>An RSI state (<c>rsi="_VG/obj/pills.rsi" state="pill3"</c>, under /Textures).</summary>
    private static Texture? RsiTexture(VgUiNode node)
    {
        var rsi = node.AttrText("rsi").TrimStart('/');
        if (rsi.StartsWith("Textures/"))
            rsi = rsi["Textures/".Length..];
        return VgUiStyle.RsiState(new Robust.Shared.Utility.ResPath("/Textures/" + rsi), node.AttrText("state"));
    }

    private Control Sprite(VgUiNode node, Control? old)
    {
        var scale = (float) node.AttrNumber("scale", 1);
        if (node.Has("rsi"))
        {
            var rect = Reuse(old, "sprite:rsi", () => new TextureRect { Stretch = TextureRect.StretchMode.KeepCentered });
            var rsiSize = (float) node.AttrNumber("size", 32) * scale;
            rect.SetSize = new Vector2(rsiSize, rsiSize);
            rect.TextureScale = new Vector2(scale, scale);
            rect.Texture = RsiTexture(node);
            return rect;
        }

        var entity = node.Attr("entity");
        if (entity.Kind == VgUiKind.Entity)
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

    /// <summary>
    /// vg13's <c>input() as color</c>: HSV sliders. The colour (#rrggbb) goes to <c>local</c>, from where a button sends it.
    /// </summary>
    private Control ColorPicker(VgUiNode node, Control? old)
    {
        var picker = Reuse(old, "colorpicker", () =>
        {
            var p = new VgUiColorPicker();
            p.Sliders.OnColorChanged += color =>
            {
                if (p.Node?.Has("local") == true)
                    view.SetLocal(p.Node.AttrText("local"), VgUiValue.Of(color.ToHexNoAlpha()));
            };
            if (Color.TryFromHex(node.AttrText("value"), out var start))
                p.Sliders.Color = start;
            return p;
        });
        picker.Node = node;
        return picker;
    }

    private Control Input(VgUiNode node, Control? old)
    {
        var edit = Reuse(old, "input", () =>
        {
            var e = new VgUiLineEdit();
            e.OnTextChanged += args =>
            {
                if (e.Node?.Has("local") == true)
                    view.SetLocal(e.Node.AttrText("local"), VgUiValue.Of(args.Text));
            };
            e.OnTextEntered += args =>
            {
                // A local input with an act sends it on Enter with its arg-* attributes (a form's submit).
                if (e.Node == null)
                    return;
                var sent = !e.Node.Has("local")
                    ? view.SendAction(e.Node, new Dictionary<string, string> { ["value"] = args.Text })
                    : e.Node.Has("act") && view.SendAction(e.Node, null);
                if (sent)
                    view.Reset(e.Node);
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

    private Control Select(VgUiNode node, Control? old)
    {
        var option = Reuse(old, "select", () =>
        {
            var o = new VgUiOption();
            o.OnItemSelected += args =>
            {
                o.SelectId(args.Id);
                if (o.Node == null || args.Id < 0 || args.Id >= o.Values.Count)
                    return;
                var value = o.Values[args.Id];
                if (o.Node.Has("local"))
                    view.SetLocal(o.Node.AttrText("local"), VgUiValue.Of(value));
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
        foreach (var item in opts.Kind == VgUiKind.List ? opts.Items! : new List<VgUiValue>())
        {
            if (item.Kind == VgUiKind.Map)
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

    private Control CheckBox(VgUiNode node, Control? old)
    {
        var check = Reuse(old, "checkbox", () =>
        {
            var c = new VgUiCheckBox();
            c.OnToggled += args =>
            {
                if (c.Node == null)
                    return;
                if (c.Node.Has("local"))
                    view.SetLocal(c.Node.AttrText("local"), VgUiValue.Of(args.Pressed));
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

public sealed class VgUiSlider : Slider
{
    public VgUiNode? Node;
}

/// <summary>A text box in vg13's look: 12px text in a slim dark box, not SS14's tall line edit.</summary>
public sealed class VgUiLineEdit : LineEdit
{
    public VgUiNode? Node;

    private static readonly Dictionary<VgUiPalette, Stylesheet> Sheets = new();

    public VgUiLineEdit()
    {
        MinHeight = 18;
        Margin = new Thickness(0, 0, 5, 2);
    }

    protected override void EnteredTree()
    {
        var palette = VgUiPalette.Of(this);
        if (!Sheets.TryGetValue(palette, out var sheet))
            Sheets[palette] = sheet = MakeSheet(palette);
        Stylesheet = sheet;
        base.EnteredTree();
    }

    private static Stylesheet MakeSheet(VgUiPalette P)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = P.InputBackground,
            BorderColor = P.BarBorder,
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
                new StyleProperty("font", VgUiStyle.Font()),
                new StyleProperty("font-color", P.Text),
                new StyleProperty(LineEdit.StylePropertyStyleBox, box),
                new StyleProperty(LineEdit.StylePropertyCursorColor, P.Text),
                new StyleProperty(LineEdit.StylePropertySelectionColor, P.Link.WithAlpha(0.6f)),
            }),
            new StyleRule(placeholder, new[] { new StyleProperty("font-color", P.Disabled) }),
        });
    }
}

public sealed class VgUiOption : OptionButton
{
    public VgUiNode? Node;
    public List<string> Values = new();
    public List<string> Texts = new();
}

public sealed class VgUiCheckBox : CheckBox
{
    public VgUiNode? Node;
}

public sealed class VgUiColorPicker : BoxContainer
{
    public VgUiNode? Node;
    public readonly ColorSelectorSliders Sliders = new() { SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv, HorizontalExpand = true };

    public VgUiColorPicker()
    {
        HorizontalExpand = true;
        AddChild(Sliders);
    }
}
