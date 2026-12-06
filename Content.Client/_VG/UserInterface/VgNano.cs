using System.Globalization;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Control;

namespace Content.Client._VG.UserInterface;

/// <summary>
///     vg13 nano UI pieces (nano/css/shared.css and nano_base_helpers.js) for windows that mimic nano templates.
/// </summary>
public static class VgNano
{
    public static readonly Color Background = Color.FromHex("#272727");
    public static readonly Color Heading = Color.FromHex("#517087");
    public static readonly Color LinkBlue = Color.FromHex("#40628a");
    public static readonly Color LinkSelected = Color.FromHex("#2f943c");
    public static readonly Color LinkDisabled = Color.FromHex("#999999");
    public static readonly Color LinkBorder = Color.FromHex("#161616");
    public static readonly Color LinkDisabledBorder = Color.FromHex("#666666");
    public static readonly Color StatusLabel = Color.FromHex("#98B0C3");
    public static readonly Color ItemLabel = Color.FromHex("#e9c183");

    public static readonly Dictionary<string, Color> Classes = new()
    {
        ["good"] = Color.FromHex("#4f7529"),
        ["average"] = Color.FromHex("#cd6500"),
        ["bad"] = Color.FromHex("#ee0000"),
        ["highlight"] = Color.FromHex("#8BA5C4"),
    };

    public const float BarWidth = 236;

    public static Control H3(string text)
    {
        var label = Text($"[font size=14][bold]{Escape(text)}[/bold][/font]", Heading);
        label.Margin = new Thickness(0, 12, 0, 6);
        return label;
    }

    public static RichTextLabel Text(string markup, Color? colour = null)
    {
        var label = new RichTextLabel();
        var hex = (colour ?? Color.White).ToHex();
        label.SetMessage(FormattedMessage.FromMarkupPermissive($"[color={hex}]{markup}[/color]"));
        return label;
    }

    public static string Span(string text, string cls, bool bold = true)
    {
        var markup = $"[color={Classes[cls].ToHex()}]{text}[/color]";
        return bold ? $"[bold]{markup}[/bold]" : markup;
    }

    public static string Escape(string text)
    {
        return FormattedMessage.EscapeText(text);
    }

    /// <summary>
    ///     nano .line: a 138px label (#98B0C3), then the bar and value.
    /// </summary>
    public static Control StatusLine(string labelKey, Control? bar, string value, float labelWidth = 138)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        var label = Text(Escape(Loc.GetString(labelKey)), StatusLabel);
        label.MinWidth = labelWidth;
        label.MaxWidth = labelWidth;
        row.AddChild(label);
        if (bar != null)
            row.AddChild(bar);
        row.AddChild(Text(value));
        return row;
    }

    /// <summary>
    ///     nano helper.displayBar(): a 236x16 black box with a #666 border, filled from the left (or the right).
    /// </summary>
    public static Control Bar(float value, float min, float max, string cls, bool alignRight)
    {
        var fraction = max == min ? 0 : Math.Clamp(MathF.Round((value - min) / (max - min) * 100) / 100, 0, 1);
        var fill = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = Classes[cls] },
            MinWidth = BarWidth * fraction,
            MaxWidth = BarWidth * fraction,
            HorizontalAlignment = alignRight ? HAlignment.Right : HAlignment.Left,
        };

        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Black,
                BorderColor = LinkDisabledBorder,
                BorderThickness = new Thickness(1),
            },
            MinSize = new Vector2(BarWidth + 2, 18),
            MaxWidth = BarWidth + 2,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0),
            Children = { fill },
        };
    }

    /// <summary>
    ///     nano .item: a 30% wide label (#e9c183), the content, and a button column.
    /// </summary>
    public static Control Item(string label, Control content, Control button)
    {
        var labelControl = Text(Escape(label), ItemLabel);
        labelControl.SizeFlagsStretchRatio = 30;
        labelControl.HorizontalExpand = true;
        content.SizeFlagsStretchRatio = 40;
        content.HorizontalExpand = true;
        var buttonBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SizeFlagsStretchRatio = 26,
            HorizontalExpand = true,
            Children = { button },
        };

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children = { labelControl, content, buttonBox },
        };
    }

    public static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }

    /// <summary>
    ///     nano helper.link(): blue, green when selected, grey and dead when disabled.
    /// </summary>
    public static Control Link(string text, Action onPressed, bool selected, bool disabled)
    {
        var button = new Button
        {
            Text = text,
            Disabled = disabled,
            HorizontalAlignment = HAlignment.Left,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, 0, 2, 2),
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = disabled ? LinkDisabled : selected ? LinkSelected : LinkBlue,
                BorderColor = disabled ? LinkDisabledBorder : LinkBorder,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 4,
                ContentMarginRightOverride = 4,
                ContentMarginTopOverride = 0,
                ContentMarginBottomOverride = 2,
            },
        };
        button.OnPressed += _ => onPressed();
        return button;
    }

    /// <summary>
    ///     nano helper.round(): JavaScript Math.round.
    /// </summary>
    public static string Round(float value)
    {
        return MathF.Floor(value + 0.5f).ToString(CultureInfo.InvariantCulture);
    }

    public static string Number(float value)
    {
        return value.ToString("G6", CultureInfo.InvariantCulture);
    }
}
