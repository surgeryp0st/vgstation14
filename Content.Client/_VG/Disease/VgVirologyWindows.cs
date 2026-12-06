using System.Globalization;
using System.Numerics;
using Content.Shared._VG.Disease;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Content.Client._VG.UserInterface.VgNano;

namespace Content.Client._VG.Disease;

/// <summary>
///     A nano-styled window: the dark page, its scroll, and a rebuilt body.
/// </summary>
public abstract class VgNanoPageWindow : DefaultWindow
{
    public event Action<BoundUserInterfaceMessage>? Send;

    protected readonly BoxContainer Page;

    protected VgNanoPageWindow(string title, Vector2 size)
    {
        Title = title;
        SetSize = size;
        MinSize = new Vector2(300, 200);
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
                    HScrollEnabled = true,
                    VerticalExpand = true,
                    Children = { Page },
                },
            },
        });
    }

    protected void Message(BoundUserInterfaceMessage message)
    {
        Send?.Invoke(message);
    }

    /// <summary>
    ///     A table cell of a fixed minimum width.
    /// </summary>
    protected static Control Cell(Control content, float width)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            MinWidth = width,
            Children = { content },
        };
    }

    protected static Control Cell(string markup, float width)
    {
        return Cell(Text(markup), width);
    }

    protected Control Power(bool on, BoundUserInterfaceMessage message)
    {
        return Item(Loc.GetString("vg-virology-panel-power"),
            Row(Link(Loc.GetString("vg-virology-panel-on"), () => Message(message), on, false),
                Link(Loc.GetString("vg-virology-panel-off"), () => Message(message), !on, false)),
            new Control());
    }
}

/// <summary>
///     vg13 nano/templates/dish_incubator.tmpl, "Pathogenic Incubator", 800x400.
/// </summary>
public sealed class VgIncubatorWindow : VgNanoPageWindow
{
    public VgIncubatorWindow() : base(Loc.GetString("vg-virology-incubator-title"), new Vector2(800, 400))
    {
    }

    public void Update(VgIncubatorState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Power(state.On, new VgIncubatorPowerMessage()));
        Page.AddChild(H3(Loc.GetString("vg-virology-incubator-dishes")));

        Page.AddChild(Row(Cell($"[bold]{Loc.GetString("vg-virology-panel-controls")}[/bold]", 110),
            Cell($"[bold]{Loc.GetString("vg-virology-incubator-name")}[/bold]", 175),
            Cell($"[bold]{Loc.GetString("vg-virology-incubator-growth")}[/bold]", 100),
            Cell($"[bold]{Loc.GetString("vg-virology-incubator-reagents")}[/bold]", 120),
            Cell($"[bold]{Loc.GetString("vg-virology-incubator-major")}[/bold]", 110),
            Cell($"[bold]{Loc.GetString("vg-virology-incubator-minor")}[/bold]", 150)));

        for (var i = 0; i < state.Dishes.Count; i++)
        {
            var slot = i;
            if (state.Dishes[i] is not { } dish)
            {
                Page.AddChild(Row(
                    Cell(Row(Link(Loc.GetString("vg-virology-panel-insert"),
                            () => Message(new VgIncubatorSlotMessage(slot, VgIncubatorAction.Insert)), false, false),
                        Link("?", () => { }, false, true)), 110),
                    Cell(Loc.GetString("vg-virology-panel-empty"), 175)));
                continue;
            }

            var cells = Row(
                Cell(Row(Link(Loc.GetString("vg-virology-panel-eject"),
                        () => Message(new VgIncubatorSlotMessage(slot, VgIncubatorAction.Eject)), false, false),
                    Link("?", () => Message(new VgIncubatorSlotMessage(slot, VgIncubatorAction.Examine)), false, false)), 110),
                Cell(Escape(dish.Name), 175),
                Cell(Row(Bar(dish.Growth, 0, 100, "good", false), Text($"{Round(dish.Growth)}%")), 100),
                Cell(Link(Loc.GetString("vg-virology-incubator-flush", ("volume", dish.Reagents.ToString("0.##", CultureInfo.InvariantCulture))),
                    () => Message(new VgIncubatorSlotMessage(slot, VgIncubatorAction.Flush)), false, dish.Reagents <= 0), 120),
                Cell(dish.Major.ToString(), 110),
                Cell($"str={Number(dish.Strength)}|rob={Number(dish.Robustness)}|eff={Number(dish.Effects)}", 150));
            Page.AddChild(cells);
        }

        if (!state.CanFocus)
            return;

        // vg13 asked for a stage with input(); the stages are listed instead.
        var focus = Row(Text(Loc.GetString("vg-virology-incubator-focus-label")));
        for (var stage = 0; stage <= 4; stage++)
        {
            var s = stage;
            focus.AddChild(Link(stage == 0 ? Loc.GetString("vg-virology-panel-off") : stage.ToString(),
                () => Message(new VgIncubatorFocusMessage(s)), state.Focus == stage, false));
        }

        Page.AddChild(focus);
    }
}

/// <summary>
///     vg13 nano/templates/disease_isolation_centrifuge.tmpl, "Isolation Centrifuge", 700x500.
/// </summary>
public sealed class VgCentrifugeWindow : VgNanoPageWindow
{
    private static readonly string[] Arrows = { "←", "↑", "→", "↓" };

    public VgCentrifugeWindow() : base(Loc.GetString("vg-virology-centrifuge-title"), new Vector2(700, 500))
    {
    }

    public void Update(VgCentrifugeState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Power(state.On, new VgCentrifugePowerMessage()));
        Page.AddChild(H3(Loc.GetString("vg-virology-centrifuge-vials")));

        for (var i = 0; i < state.Vials.Count; i++)
        {
            var slot = i;
            var row = Row(Cell(Arrows[i % 4], 20));
            Page.AddChild(row);
            if (state.Vials[i] is not { } vial)
            {
                row.AddChild(Cell(Link(Loc.GetString("vg-virology-panel-insert"),
                    () => Message(new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Insert)), false, state.On), 70));
                row.AddChild(Cell(Loc.GetString("vg-virology-panel-empty"), 50));
                continue;
            }

            row.AddChild(Cell(Link(Loc.GetString("vg-virology-panel-eject"),
                () => Message(new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Eject)), false, state.On), 70));
            row.AddChild(Cell(Escape(vial.Name), 90));

            if (vial.TaskDish is { } dishTask)
            {
                row.AddChild(Cell(Loc.GetString(dishTask ? "vg-virology-centrifuge-isolating" : "vg-virology-centrifuge-synthesizing",
                    ("target", Escape(vial.TaskTarget))), 220));
                row.AddChild(Cell(Link(Loc.GetString("vg-virology-panel-cancel"),
                    () => Message(new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Interrupt)), false, false), 70));
                row.AddChild(Row(Bar(vial.TaskProgress, 0, 100, "good", false), Text($"{Round(vial.TaskProgress)}%")));
                continue;
            }

            switch (vial.Reagent)
            {
                case null:
                    row.AddChild(Text(Loc.GetString("vg-virology-centrifuge-no-blood")));
                    break;
                case "vaccine":
                    row.AddChild(Text(Loc.GetString("vg-virology-centrifuge-vaccine",
                        ("antigens", vial.Vaccines == string.Empty ? "blank" : vial.Vaccines))));
                    break;
                default:
                    row.AddChild(Cell(Loc.GetString(vial.Pathogens.Count > 0
                        ? "vg-virology-centrifuge-blood-pathogen"
                        : "vg-virology-centrifuge-blood-clean"), 200));

                    // vg13's input() choices, listed with the vial.
                    foreach (var pathogen in vial.Pathogens)
                    {
                        var key = pathogen.Id;
                        Page.AddChild(Row(new Control { MinWidth = 40 },
                            Link(Loc.GetString("vg-virology-centrifuge-isolate", ("name", pathogen.Name)),
                                () => Message(new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Isolate, key)), false, false)));
                    }

                    if (vial.Antibodies.Count == 0)
                    {
                        Page.AddChild(Row(new Control { MinWidth = 40 },
                            Link(Loc.GetString("vg-virology-centrifuge-vaccine-low"), () => { }, false, true)));
                    }

                    foreach (var antibody in vial.Antibodies)
                    {
                        var antigen = antibody.Id;
                        Page.AddChild(Row(new Control { MinWidth = 40 },
                            Link(Loc.GetString("vg-virology-centrifuge-vaccine-button", ("antigen", antigen),
                                    ("duration", Duration(antibody.Level))),
                                () => Message(new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Vaccine, antigen)), false, false)));
                    }

                    break;
            }
        }

        Page.AddChild(H3(Loc.GetString("vg-virology-centrifuge-status")));
        if (state.On && state.Imbalance >= 20)
            Page.AddChild(Text(Loc.GetString("vg-virology-centrifuge-unbalanced"), Classes["average"]));

        Page.AddChild(StatusLine("vg-virology-centrifuge-lock", null,
            Span(Loc.GetString(state.On ? "vg-virology-centrifuge-secured" : "vg-virology-centrifuge-unlocked"), "good")));
        Page.AddChild(StatusLine("vg-virology-centrifuge-power-usage", null,
            state.On ? Span(Loc.GetString("vg-virology-centrifuge-high"), "average") : Span(Loc.GetString("vg-virology-centrifuge-low"), "good")));
        Page.AddChild(StatusLine("vg-virology-centrifuge-rpm", null, !state.On
            ? Span("0", "good")
            : Span($"~{Round(state.Efficiency * 2000)}", MathF.Abs(state.Efficiency - state.BaseEfficiency) < 0.0001f ? "good" : "average")));
        Page.AddChild(new Control { MinHeight = 8 });
        Page.AddChild(Text(Loc.GetString("vg-virology-centrifuge-warnings"), Classes["average"]));
    }

    /// <summary>
    ///     vg13 start_cure()'s expected durations.
    /// </summary>
    private static string Duration(float level)
    {
        if (level > 50)
            return Loc.GetString("vg-virology-centrifuge-seconds", ("n", MathF.Round(MathF.Max(1, 60 / MathF.Max(1, level - 50)))));
        if (level < 50)
            return Loc.GetString("vg-virology-centrifuge-minutes", ("n", MathF.Round(MathF.Max(1, 50 - MathF.Min(49, level)))));
        return Loc.GetString("vg-virology-centrifuge-one-minute");
    }
}

public sealed class VgIncubatorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgIncubatorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgIncubatorWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgIncubatorState cast)
            _window?.Update(cast);
    }
}

public sealed class VgCentrifugeBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgCentrifugeWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgCentrifugeWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgCentrifugeState cast)
            _window?.Update(cast);
    }
}

/// <summary>
///     vg13 nano/templates/disease_splicer.tmpl, 690x330: the buffer, the dish, and its symptoms to extract.
/// </summary>
public sealed class VgSplicerWindow : VgNanoPageWindow
{
    public VgSplicerWindow() : base(Loc.GetString("vg-virology-splicer-title"), new Vector2(690, 330))
    {
    }

    public void Update(VgSplicerState state)
    {
        Page.RemoveAllChildren();

        // nano's .mask while it works.
        var busy = state.Splicing ? "splicing" : state.Scanning ? "scanning" : state.Burning ? "burning" : null;
        if (busy != null)
        {
            Page.AddChild(new Control { MinHeight = 100 });
            Page.AddChild(Text($"[font size=18][bold]{Loc.GetString($"vg-virology-splicer-{busy}")}[/bold][/font]", Heading));
            Page.AddChild(Text($"[bold]{Loc.GetString($"vg-virology-splicer-{busy}-wait")}[/bold]", Heading));
            return;
        }

        Page.AddChild(H3(Loc.GetString("vg-virology-splicer-buffer")));
        Page.AddChild(Item(Loc.GetString("vg-virology-splicer-contents"),
            Text(state.Memory == null ? "[bold]EMPTY[/bold]" : Escape(state.Memory)), new Control()));
        Page.AddChild(Row(
            Link(Loc.GetString("vg-virology-splicer-erase"), () => Message(new VgSplicerMessage(VgSplicerAction.EraseBuffer)), false, state.Memory == null),
            Link(Loc.GetString("vg-virology-splicer-burn"), () => Message(new VgSplicerMessage(VgSplicerAction.Burn)), false, state.Memory == null),
            Link(Loc.GetString("vg-virology-splicer-splice"), () => Message(new VgSplicerMessage(VgSplicerAction.Splice)), false,
                state.Memory == null || state.DishName == null)));

        Page.AddChild(H3(Loc.GetString("vg-virology-splicer-dish-heading")));
        Page.AddChild(Item(Loc.GetString("vg-virology-splicer-dish"),
            Link(state.DishName ?? "-----", () => Message(new VgSplicerMessage(VgSplicerAction.EjectDish)), false, false), new Control()));

        if (state.DishError != null)
        {
            Page.AddChild(Item(Loc.GetString("vg-virology-splicer-error"), Text(Span(Loc.GetString(state.DishError), "bad")), new Control()));
            return;
        }

        Page.AddChild(Text(Loc.GetString("vg-virology-splicer-choose")));
        foreach (var effect in state.Effects)
        {
            var stage = effect.Stage;
            Page.AddChild(Item(Loc.GetString("vg-virology-splicer-stage", ("stage", stage)),
                Link(Loc.GetString("vg-virology-splicer-extract", ("name", effect.Name)),
                    () => Message(new VgSplicerMessage(VgSplicerAction.Extract, stage)), false, false), new Control()));
        }
    }
}

public sealed class VgSplicerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgSplicerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgSplicerWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgSplicerState cast)
            _window?.Update(cast);
    }
}
