using System.Numerics;
using Content.Shared._VG.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._VG.UserInterface;

/// <summary>
///     vg13's /datum/browser popup (html/browser/common.css): a dark page of white text with blue link buttons, rebuilt
///     each time the machine refreshes it.
/// </summary>
public class VgBrowserWindow : DefaultWindow
{
    public static readonly Color Background = Color.FromHex("#272727");
    public static readonly Color LinkBlue = Color.FromHex("#40628a");
    public static readonly Color LinkDarkRed = Color.FromHex("#472121");
    public static readonly Color LinkBorder = Color.FromHex("#161616");

    private static readonly (string Class, string Colour)[] Classes =
    {
        ("good", "#00ff00"),
        ("average", "#d09000"),
        ("bad", "#ff0000"),
    };

    protected readonly BoxContainer Page;

    public VgBrowserWindow(Vector2 size)
    {
        SetSize = size;
        MinSize = new Vector2(250, 200);

        Page = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 2,
        };

        Contents.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = Background },
            VerticalExpand = true,
            HorizontalExpand = true,
            Children =
            {
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    VerticalExpand = true,
                    Children = { Page },
                },
            },
        });
    }

    /// <summary>
    ///     A line of vg13 HTML.
    /// </summary>
    public static RichTextLabel Html(string html)
    {
        // common.css's own colours for these classes, which differ from goonchat's.
        foreach (var (cls, colour) in Classes)
        {
            html = html.Replace($"class='{cls}'", $"style='color:{colour}'");
        }

        var label = new RichTextLabel();
        label.SetMessage(FormattedMessage.FromMarkupPermissive($"[color=white]{VgHtml.ToMarkup(html)}[/color]"));
        return label;
    }

    /// <summary>
    ///     vg13's &lt;hr&gt;: a 1px #40628a line.
    /// </summary>
    public static Control Rule()
    {
        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = LinkBlue },
            MinHeight = 1,
            Margin = new Thickness(0, 4),
        };
    }

    /// <summary>
    ///     A vg13 link: white text on a #40628a box (#472121 for the darkred class).
    /// </summary>
    public static Button Link(string text, Action onPressed, bool darkRed = false)
    {
        var button = new Button
        {
            Text = text,
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(0, 0, 2, 0),
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = darkRed ? LinkDarkRed : LinkBlue,
                BorderColor = LinkBorder,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 4,
                ContentMarginRightOverride = 4,
                ContentMarginTopOverride = 1,
                ContentMarginBottomOverride = 1,
            },
        };
        button.OnPressed += _ => onPressed();
        return button;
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
}
