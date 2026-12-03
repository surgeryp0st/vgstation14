using System.Globalization;
using System.Numerics;
using Content.Shared._VG.Medical;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13's "Cryo Cell Control System" nano UI (nano/templates/cryo.tmpl, 520x410) in nano's shared.css colours.
/// </summary>
public sealed class VgCryoCellWindow : DefaultWindow
{
    private static readonly Color Background = Color.FromHex("#272727");
    private static readonly Color Heading = Color.FromHex("#517087");
    private static readonly Color LinkBlue = Color.FromHex("#40628a");
    private static readonly Color LinkSelected = Color.FromHex("#2f943c");
    private static readonly Color LinkDisabled = Color.FromHex("#999999");
    private static readonly Color LinkBorder = Color.FromHex("#161616");
    private static readonly Color LinkDisabledBorder = Color.FromHex("#666666");
    private static readonly Color StatusLabel = Color.FromHex("#98B0C3");
    private static readonly Color ItemLabel = Color.FromHex("#e9c183");

    private static readonly Dictionary<string, Color> Classes = new()
    {
        ["good"] = Color.FromHex("#4f7529"),
        ["average"] = Color.FromHex("#cd6500"),
        ["bad"] = Color.FromHex("#ee0000"),
        ["highlight"] = Color.FromHex("#8BA5C4"),
    };

    private const float BarWidth = 236;

    public event Action<BoundUserInterfaceMessage>? Send;

    private readonly BoxContainer _page;
    private readonly PanelContainer _mask;

    public VgCryoCellWindow()
    {
        Title = Loc.GetString("vg-cryo-panel-title");
        SetSize = new Vector2(520, 410);
        MinSize = new Vector2(300, 250);

        _page = new BoxContainer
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
                    Children = { _page },
                },
            },
        });

        // nano's .mask: the whole window covered while the regulation cycle runs.
        _mask = new PanelContainer
        {
            Visible = false,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.Black.WithAlpha(0.85f) },
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    VerticalAlignment = VAlignment.Center,
                    HorizontalAlignment = HAlignment.Center,
                    Children =
                    {
                        Text($"[font size=18][bold]{Loc.GetString("vg-cryo-panel-regulating")}[/bold][/font]", Heading),
                        Text($"[font size=14][bold]{Loc.GetString("vg-cryo-panel-standby")}[/bold][/font]", Heading),
                    },
                },
            },
        };
        Contents.AddChild(_mask);
    }

    public void Update(VgCryoCellState state)
    {
        _page.RemoveAllChildren();
        _mask.Visible = state.Ejecting;

        _page.AddChild(H3(Loc.GetString("vg-cryo-panel-status-heading")));

        var status = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        _page.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Black,
                BorderColor = LinkBlue,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 4,
                ContentMarginRightOverride = 4,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
            Margin = new Thickness(0, 3),
            Children = { status },
        });

        if (!state.HasOccupant)
        {
            status.AddChild(Text(Loc.GetString("vg-cryo-panel-unoccupied")));
        }
        else
        {
            var (statText, statClass) = state.Stat switch
            {
                0 => ("vg-cryo-panel-conscious", "good"),
                1 => ("vg-cryo-panel-unconscious", "average"),
                _ => ("vg-cryo-panel-dead", "bad"),
            };
            status.AddChild(Text($"{Escape(state.OccupantName)} => {Span(Loc.GetString(statText), statClass)}"));

            if (state.Stat < 2)
            {
                var health = state.Health >= 0
                    ? Bar(state.Health, 0, state.MaxHealth, "good", false)
                    : Bar(state.Health, 0, state.MinHealth, "average", true);
                status.AddChild(StatusLine("vg-cryo-panel-health", health, Round(state.Health)));
                status.AddChild(StatusLine("vg-cryo-panel-brute", Bar(state.Brute, 0, state.MaxHealth, "bad", false), Round(state.Brute)));
                status.AddChild(StatusLine("vg-cryo-panel-oxygen", Bar(state.Oxygen, 0, state.MaxHealth, "bad", false), Round(state.Oxygen)));
                status.AddChild(StatusLine("vg-cryo-panel-toxin", Bar(state.Toxin, 0, state.MaxHealth, "bad", false), Round(state.Toxin)));
                status.AddChild(StatusLine("vg-cryo-panel-burn", Bar(state.Burn, 0, state.MaxHealth, "bad", false), Round(state.Burn)));
            }
        }

        // vg13: bad above 0 C, average above 225 K.
        var cellClass = state.CellTemperature > 273.15f ? "bad" : state.CellTemperature > 225 ? "average" : "good";
        status.AddChild(StatusLine("vg-cryo-panel-cell-temperature", null, Temperature(state.CellTemperature, cellClass)));

        if (state.HasOccupant)
        {
            // vg13: good at or below 170 K, where cryoxadone works; average up to 31 C, past which no cycle is needed.
            var bodyClass = state.BodyTemperature <= 170 ? "good" : state.BodyTemperature <= 273.15f + 31 ? "average" : "bad";
            status.AddChild(StatusLine("vg-cryo-panel-body-temperature", null, Temperature(state.BodyTemperature, bodyClass), 200));
        }

        _page.AddChild(H3(Loc.GetString("vg-cryo-panel-operation-heading")));

        _page.AddChild(Item(Loc.GetString("vg-cryo-panel-cell-status"),
            Row(Link(Loc.GetString("vg-cryo-panel-on"), () => Send?.Invoke(new VgCryoCellSwitchMessage(true)), state.On, false),
                Link(Loc.GetString("vg-cryo-panel-off"), () => Send?.Invoke(new VgCryoCellSwitchMessage(false)), !state.On, false)),
            Link(Loc.GetString("vg-cryo-panel-eject-occupant"), () => Send?.Invoke(new VgCryoCellEjectOccupantMessage()), false,
                !state.HasContents)));

        _page.AddChild(new Control { MinHeight = 12 });

        var beaker = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        if (state.HasBeaker)
        {
            beaker.AddChild(Text(state.BeakerLabel is { } label
                ? Escape(label)
                : Span(Loc.GetString("vg-cryo-panel-no-label"), "average")));
            beaker.AddChild(Text(state.BeakerVolume > 0
                ? Span(Loc.GetString("vg-cryo-panel-units", ("amount", Number(state.BeakerVolume))), "highlight", false)
                : Span(Loc.GetString("vg-cryo-panel-beaker-empty"), "bad")));
        }
        else
        {
            beaker.AddChild(Text(Span($"[italic]{Loc.GetString("vg-cryo-panel-no-beaker")}[/italic]", "bad")));
        }

        _page.AddChild(Item(Loc.GetString("vg-cryo-panel-beaker"), beaker,
            Link(Loc.GetString("vg-cryo-panel-eject-beaker"), () => Send?.Invoke(new VgCryoCellEjectBeakerMessage()), false,
                !state.HasBeaker)));
    }

    private static Control H3(string text)
    {
        var label = Text($"[font size=14][bold]{Escape(text)}[/bold][/font]", Heading);
        label.Margin = new Thickness(0, 12, 0, 6);
        return label;
    }

    private static RichTextLabel Text(string markup, Color? colour = null)
    {
        var label = new RichTextLabel();
        var hex = (colour ?? Color.White).ToHex();
        label.SetMessage(FormattedMessage.FromMarkupPermissive($"[color={hex}]{markup}[/color]"));
        return label;
    }

    private static string Span(string text, string cls, bool bold = true)
    {
        var markup = $"[color={Classes[cls].ToHex()}]{text}[/color]";
        return bold ? $"[bold]{markup}[/bold]" : markup;
    }

    private static string Escape(string text)
    {
        return FormattedMessage.EscapeText(text);
    }

    /// <summary>
    ///     nano .line: a 138px label (#98B0C3), then the bar and value.
    /// </summary>
    private static Control StatusLine(string labelKey, Control? bar, string value, float labelWidth = 138)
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
    private static Control Bar(float value, float min, float max, string cls, bool alignRight)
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
    private static Control Item(string label, Control content, Control button)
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

    private static BoxContainer Row(params Control[] children)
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
    private static Control Link(string text, Action onPressed, bool selected, bool disabled)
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

    private static string Temperature(float kelvin, string cls)
    {
        return Span(Loc.GetString("vg-cryo-panel-temperature", ("celsius", Round(kelvin - 273.15f)), ("kelvin", Round(kelvin))), cls);
    }

    /// <summary>
    ///     nano helper.round(): JavaScript Math.round.
    /// </summary>
    private static string Round(float value)
    {
        return MathF.Floor(value + 0.5f).ToString(CultureInfo.InvariantCulture);
    }

    private static string Number(float value)
    {
        return value.ToString("G6", CultureInfo.InvariantCulture);
    }
}
