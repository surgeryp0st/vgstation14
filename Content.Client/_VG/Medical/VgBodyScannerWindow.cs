using System.Text.RegularExpressions;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Medical;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13's scanconsole browser window (430x600): the scan as a white page, its organ table, and the Print and Close
///     links.
/// </summary>
public sealed class VgBodyScannerWindow : DefaultWindow
{
    private static readonly Regex Rule = new("<hr>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly BoxContainer _page;

    public event Action? OnPrint;

    public VgBodyScannerWindow()
    {
        SetSize = new Vector2(430, 600);
        MinSize = new Vector2(300, 300);

        _page = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 2,
        };

        Contents.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.White },
            VerticalExpand = true,
            HorizontalExpand = true,
            Children =
            {
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    VerticalExpand = true,
                    Children = { _page },
                },
            },
        });
    }

    public void Update(VgBodyScannerState state)
    {
        _page.RemoveAllChildren();

        AddHtml(state.Header);
        AddRule();

        var table = new GridContainer { Columns = 4, HSeparationOverride = 0, VSeparationOverride = 0 };
        foreach (var heading in new[] { "organ", "burn", "brute", "other" })
        {
            table.AddChild(Cell($"<b>{Loc.GetString($"vg-body-scanner-column-{heading}")}</b>"));
        }

        foreach (var row in state.Rows)
        {
            table.AddChild(Cell(row.Organ));
            table.AddChild(Cell(row.Burn));
            table.AddChild(Cell(row.Brute));
            table.AddChild(Cell(row.Other, true));
        }

        _page.AddChild(table);
        AddHtml(state.Footer);

        AddRule();
        var print = new Button { Text = Loc.GetString("vg-body-scanner-print"), HorizontalAlignment = HAlignment.Left };
        print.OnPressed += _ => OnPrint?.Invoke();
        _page.AddChild(print);
        var close = new Button { Text = Loc.GetString("vg-body-scanner-close"), HorizontalAlignment = HAlignment.Left };
        close.OnPressed += _ => Close();
        _page.AddChild(close);
    }

    /// <summary>
    ///     vg13 HTML, with its horizontal rules drawn as lines.
    /// </summary>
    private void AddHtml(string html)
    {
        var parts = Rule.Split(html);
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                AddRule();

            if (parts[i].Length == 0)
                continue;

            var label = new RichTextLabel();
            label.SetMessage(Page(parts[i]));
            _page.AddChild(label);
        }
    }

    private void AddRule()
    {
        _page.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#A0A0A0") },
            MinHeight = 2,
            Margin = new Thickness(0, 4),
        });
    }

    /// <summary>
    ///     A table cell with vg13's 1px border.
    /// </summary>
    private static Control Cell(string html, bool expand = false)
    {
        var label = new RichTextLabel { Margin = new Thickness(2) };
        label.SetMessage(Page(html));
        return new PanelContainer
        {
            HorizontalExpand = expand,
            PanelOverride = new StyleBoxFlat
            {
                BorderColor = Color.Black,
                BorderThickness = new Thickness(1),
            },
            Children = { label },
        };
    }

    /// <summary>
    ///     Black text, as on vg13's white browser page.
    /// </summary>
    private static FormattedMessage Page(string html)
    {
        return FormattedMessage.FromMarkupPermissive($"[color=black]{VgHtml.ToMarkup(html)}[/color]");
    }
}
