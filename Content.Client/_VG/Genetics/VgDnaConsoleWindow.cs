using System.Linq;
using System.Numerics;
using Content.Shared._VG.Genetics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Content.Client._VG.UserInterface.VgNano;

namespace Content.Client._VG.Genetics;

/// <summary>
///     vg13's "DNA Modifier Console" nano UI (nano/templates/dna_modifier.tmpl, 660x700). vg13's text and colour
///     prompts (buffer and block labels, the block injector's block) are inline rows here.
/// </summary>
public sealed class VgDnaConsoleWindow : DefaultWindow
{
    private static readonly Color BlockNumber = Color.FromHex("#363636");

    public event Action<VgDnaConsoleMessage>? Send;

    private readonly BoxContainer _page;
    private readonly PanelContainer _mask;
    private readonly RichTextLabel _maskSeconds;

    private VgDnaConsoleState? _state;

    // vg13's input() prompts, shown inline: which buffer label, SE block label or block injector is being set.
    private int? _editingBuffer;
    private int? _editingLabel;
    private int? _blockInjector;

    public VgDnaConsoleWindow()
    {
        Title = Loc.GetString("vg-dna-console-title");
        SetSize = new Vector2(660, 700);
        MinSize = new Vector2(400, 300);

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

        _maskSeconds = Text(string.Empty, Heading);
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
                        Text($"[font size=18][bold]{Loc.GetString("vg-dna-console-irradiating")}[/bold][/font]", Heading),
                        _maskSeconds,
                    },
                },
            },
        };
        Contents.AddChild(_mask);
    }

    private void Do(VgDnaConsoleAction action, int a = 0, int b = 0, string? text = null, Color? color = null)
    {
        Send?.Invoke(new VgDnaConsoleMessage(action, a, b, text, color));
    }

    public void Update(VgDnaConsoleState state)
    {
        _state = state;
        _mask.Visible = state.Irradiating > 0;
        _maskSeconds.SetMessage(Robust.Shared.Utility.FormattedMessage.FromMarkupPermissive(
            $"[color={Heading.ToHex()}][font size=14][bold]{Loc.GetString("vg-dna-console-irradiating-for",
                ("seconds", (int) MathF.Ceiling(state.Irradiating)))}[/bold][/font][/color]"));

        // Typing into an inline prompt: don't rebuild under the cursor.
        if (_editingBuffer != null || _editingLabel != null)
            return;

        Rebuild();
    }

    private void Rebuild()
    {
        if (_state is not { } state)
            return;

        _page.RemoveAllChildren();
        Status(state);

        _page.AddChild(H3(Loc.GetString("vg-dna-console-operations")));
        _page.AddChild(Row(
            Link(Loc.GetString("vg-dna-console-modify-ui"), () => Do(VgDnaConsoleAction.SelectMenu, 0), state.Menu == "ui", false),
            Link(Loc.GetString("vg-dna-console-modify-se"), () => Do(VgDnaConsoleAction.SelectMenu, 1), state.Menu == "se", false),
            Link(Loc.GetString("vg-dna-console-buffers"), () => Do(VgDnaConsoleAction.SelectMenu, 2), state.Menu == "buffer", false),
            Link(Loc.GetString("vg-dna-console-rejuvenators"), () => Do(VgDnaConsoleAction.SelectMenu, 3), state.Menu == "rejuvenators", false)));
        _page.AddChild(new Control { MinHeight = 12 });

        switch (state.Menu)
        {
            case "se":
                SEMenu(state);
                break;
            case "buffer":
                BufferMenu(state);
                break;
            case "rejuvenators":
                RejuvenatorMenu(state);
                break;
            default:
                UIMenu(state);
                break;
        }

        _page.AddChild(new Control { MinHeight = 12 });
        if (state.Menu is "ui" or "se")
            Emitter(state);

        _page.AddChild(new Control { MinHeight = 12 });
        _page.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = LinkDisabledBorder },
            MinHeight = 1,
            Margin = new Thickness(0, 4),
        });

        var busy = state.Irradiating > 0;
        _page.AddChild(Line(Loc.GetString("vg-dna-console-occupant"),
            Link(Loc.GetString("vg-dna-console-eject-occupant"), () => Do(VgDnaConsoleAction.EjectOccupant), false,
                state.Locked || !state.HasOccupant || busy)));
        _page.AddChild(Line(Loc.GetString("vg-dna-console-door-lock"), Row(
            Link(Loc.GetString("vg-dna-console-engaged"), () => Do(VgDnaConsoleAction.ToggleLock), state.Locked,
                !state.Locked && !state.HasOccupant),
            Link(Loc.GetString("vg-dna-console-disengaged"), () => Do(VgDnaConsoleAction.ToggleLock), !state.Locked,
                state.Locked && busy))));
    }

    #region Sections

    private void Status(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-status")));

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
            status.AddChild(Text(Escape(Loc.GetString("vg-dna-console-unoccupied"))));
            return;
        }

        var (statText, statClass) = state.OccupantStat switch
        {
            0 => ("vg-dna-console-conscious", "good"),
            1 => ("vg-dna-console-unconscious", "average"),
            _ => ("vg-dna-console-dead", "bad"),
        };
        status.AddChild(Text($"{Escape(state.OccupantName)} => {Span(Loc.GetString(statText), statClass)}"));

        if (!state.Viable)
        {
            status.AddChild(Text(Span(Escape(Loc.GetString("vg-dna-console-ruined")), "average", false)));
            return;
        }

        if (state.OccupantStat >= 2)
            return;

        var health = state.Health >= 0
            ? Bar(state.Health, 0, state.MaxHealth, "good", false)
            : Bar(state.Health, 0, state.MinHealth, "average", true);
        status.AddChild(StatusLine("vg-dna-console-health", health, Round(state.Health)));
        status.AddChild(StatusLine("vg-dna-console-radiation", Bar(state.Radiation, 0, 100, "average", false),
            Round(state.Radiation)));
        status.AddChild(StatusLine("vg-dna-console-unique-enzymes", null, state.UniqueEnzymes.Length > 0
            ? Escape(state.UniqueEnzymes)
            : Span(Loc.GetString("vg-dna-console-unknown"), "bad")));
    }

    private void UIMenu(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-modify-ui-heading")));
        _page.AddChild(Blocks(state, state.UI, state.SelectedUIBlock, state.SelectedUISubblock, false));

        _page.AddChild(Line(Loc.GetString("vg-dna-console-target"), Row(
            Link("-", () => Do(VgDnaConsoleAction.ChangeUITarget, 0), false, state.SelectedUITarget <= 0),
            Text($" {state.SelectedUITarget:X} "),
            Link("+", () => Do(VgDnaConsoleAction.ChangeUITarget, 1), false, state.SelectedUITarget >= 15))));
        _page.AddChild(Link(Loc.GetString("vg-dna-console-irradiate-block"), () => Do(VgDnaConsoleAction.PulseUIRadiation),
            false, !state.Viable));
    }

    private void SEMenu(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-modify-se-heading")));
        _page.AddChild(Blocks(state, state.SE, state.SelectedSEBlock, state.SelectedSESubblock, true));
        _page.AddChild(Link(Loc.GetString("vg-dna-console-irradiate-block"), () => Do(VgDnaConsoleAction.PulseSERadiation),
            false, !state.Viable));

        if (_editingLabel is { } block && block >= 1 && block <= state.Labels.Count)
            _page.AddChild(LabelEditor(state, block));

        var backup = !state.HasDisk ? "vg-dna-console-backup-no-disk"
            : state.DiskReadOnly ? "vg-dna-console-backup-read-only"
            : null;
        if (backup != null)
        {
            _page.AddChild(Text($"{Span(Loc.GetString("vg-dna-console-backup"), "highlight", false)} " +
                                Span(Loc.GetString(backup), "average", false)));
        }
    }

    private void BufferMenu(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-buffers-heading")));

        for (var i = 0; i < state.Buffers.Count; i++)
        {
            var id = i + 1;
            var buffer = state.Buffers[i];
            _page.AddChild(H4(Loc.GetString("vg-dna-console-buffer", ("number", id))));

            _page.AddChild(Line(Loc.GetString("vg-dna-console-load-data"), Row(
                Link(Loc.GetString("vg-dna-console-subject-ui"), () => Do(VgDnaConsoleAction.SaveUI, id), false, !state.HasOccupant),
                Link(Loc.GetString("vg-dna-console-subject-ui-ue"), () => Do(VgDnaConsoleAction.SaveUIAndUE, id), false, !state.HasOccupant),
                Link(Loc.GetString("vg-dna-console-subject-se"), () => Do(VgDnaConsoleAction.SaveSE, id), false, !state.HasOccupant),
                Link(Loc.GetString("vg-dna-console-from-disk"), () => Do(VgDnaConsoleAction.LoadDisk, id), false,
                    !state.HasDisk || state.Disk == null))));

            if (!buffer.Empty)
            {
                if (_editingBuffer == id)
                {
                    var edit = new LineEdit { Text = buffer.Name, HorizontalExpand = true };
                    edit.OnTextEntered += args =>
                    {
                        _editingBuffer = null;
                        Do(VgDnaConsoleAction.ChangeLabel, id, text: args.Text);
                    };
                    _page.AddChild(Line(Loc.GetString("vg-dna-console-label"), edit));
                    edit.GrabKeyboardFocus();
                }
                else
                {
                    _page.AddChild(Line(Loc.GetString("vg-dna-console-label"), Link(buffer.Name, () =>
                    {
                        _editingBuffer = id;
                        Rebuild();
                    }, false, false)));
                }

                _page.AddChild(Line(Loc.GetString("vg-dna-console-subject"), Text(buffer.RealName.Length > 0
                    ? Escape(buffer.RealName)
                    : Span(Loc.GetString("vg-dna-console-unknown"), "average", false))));
                _page.AddChild(Line(Loc.GetString("vg-dna-console-stored-data"), Text(Escape(StoredData(buffer)))));
            }
            else
            {
                _page.AddChild(Text(Span(Loc.GetString("vg-dna-console-buffer-empty"), "highlight", false)));
            }

            _page.AddChild(Line(Loc.GetString("vg-dna-console-options"), Row(
                Link(Loc.GetString("vg-dna-console-clear"), () => Do(VgDnaConsoleAction.Clear, id), false, buffer.Empty),
                Link(Loc.GetString("vg-dna-console-injector"), () => Do(VgDnaConsoleAction.CreateInjector, id), false,
                    !state.InjectorReady || buffer.Empty),
                Link(Loc.GetString("vg-dna-console-block-injector"), () =>
                {
                    _blockInjector = _blockInjector == id ? null : id;
                    Rebuild();
                }, _blockInjector == id, !state.InjectorReady || buffer.Empty),
                Link(Loc.GetString("vg-dna-console-transfer"), () => Do(VgDnaConsoleAction.Transfer, id), false,
                    !state.HasOccupant || buffer.Empty),
                Link(Loc.GetString("vg-dna-console-save-disk"), () => Do(VgDnaConsoleAction.SaveDisk, id), false,
                    buffer.Empty || !state.HasDisk))));

            if (_blockInjector == id && !buffer.Empty && state.InjectorReady)
                _page.AddChild(BlockPicker(buffer, id));
        }

        _page.AddChild(H4(Loc.GetString("vg-dna-console-data-disk")));
        if (state.HasDisk)
        {
            if (state.Disk is { } disk)
            {
                _page.AddChild(Line(Loc.GetString("vg-dna-console-label"), Text(Escape(disk.Name.Length > 0
                    ? disk.Name
                    : Loc.GetString("vg-dna-console-no-label")))));
                _page.AddChild(Line(Loc.GetString("vg-dna-console-subject"), Text(disk.RealName.Length > 0
                    ? Escape(disk.RealName)
                    : Span(Loc.GetString("vg-dna-console-unknown"), "average", false))));
                _page.AddChild(Line(Loc.GetString("vg-dna-console-stored-data"), Text(Escape(StoredData(disk)))));
            }
            else
            {
                _page.AddChild(Text(Span(Loc.GetString("vg-dna-console-disk-empty"), "average", false)));
            }

            _page.AddChild(Line(Loc.GetString("vg-dna-console-copy-labels"), Row(
                Link(Loc.GetString("vg-dna-console-copy-to-disk"), () => Do(VgDnaConsoleAction.CopyLabelsToDisk), false, false),
                Link(Loc.GetString("vg-dna-console-copy-from-disk"), () => Do(VgDnaConsoleAction.CopyLabelsFromDisk), false, false))));
        }
        else
        {
            _page.AddChild(Text(Span(Loc.GetString("vg-dna-console-no-disk"), "highlight", false)));
        }

        _page.AddChild(Line(Loc.GetString("vg-dna-console-options"), Row(
            Link(Loc.GetString("vg-dna-console-wipe-disk"), () => Do(VgDnaConsoleAction.WipeDisk), false,
                !state.HasDisk || state.Disk == null),
            Link(Loc.GetString("vg-dna-console-eject-disk"), () => Do(VgDnaConsoleAction.EjectDisk), false, !state.HasDisk))));
    }

    private void RejuvenatorMenu(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-rejuvenators")));

        var amounts = Row();
        foreach (var amount in new[] { 5, 10, 20, 30, 50 })
        {
            amounts.AddChild(Link(amount.ToString(), () => Do(VgDnaConsoleAction.InjectRejuvenators, amount), false,
                !state.HasOccupant || state.BeakerVolume <= 0));
        }

        _page.AddChild(Line(Loc.GetString("vg-dna-console-inject"), amounts));
        _page.AddChild(new Control { MinHeight = 12 });

        var beaker = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        if (state.BeakerLoaded)
        {
            beaker.AddChild(Text(state.BeakerLabel.Length > 0
                ? Escape(state.BeakerLabel)
                : Span(Loc.GetString("vg-dna-console-no-label"), "average", false)));
            beaker.AddChild(Text(state.BeakerVolume > 0
                ? Span(Loc.GetString("vg-dna-console-units", ("amount", Number(state.BeakerVolume))), "highlight", false)
                : Span(Loc.GetString("vg-dna-console-beaker-empty"), "bad", false)));
        }
        else
        {
            beaker.AddChild(Text(Span($"[italic]{Loc.GetString("vg-dna-console-no-beaker")}[/italic]", "average", false)));
        }

        _page.AddChild(Item(Loc.GetString("vg-dna-console-beaker"), beaker,
            Link(Loc.GetString("vg-dna-console-eject-beaker"), () => Do(VgDnaConsoleAction.EjectBeaker), false,
                !state.BeakerLoaded)));
    }

    private void Emitter(VgDnaConsoleState state)
    {
        _page.AddChild(H3(Loc.GetString("vg-dna-console-emitter")));
        _page.AddChild(Line(Loc.GetString("vg-dna-console-intensity"), Row(
            Link("-", () => Do(VgDnaConsoleAction.RadiationIntensity, 0), false, state.RadiationIntensity <= 1),
            Text($" {state.RadiationIntensity} "),
            Link("+", () => Do(VgDnaConsoleAction.RadiationIntensity, 1), false, state.RadiationIntensity >= 10))));
        _page.AddChild(Line(Loc.GetString("vg-dna-console-duration"), Row(
            Link("-", () => Do(VgDnaConsoleAction.RadiationDuration, 0), false, state.RadiationDuration <= 2),
            Text($" {state.RadiationDuration} "),
            Link("+", () => Do(VgDnaConsoleAction.RadiationDuration, 1), false, state.RadiationDuration >= 20))));
        _page.AddChild(Line(string.Empty, Link(Loc.GetString("vg-dna-console-pulse"),
            () => Do(VgDnaConsoleAction.PulseRadiation), false, !state.HasOccupant)));
    }

    #endregion

    #region Blocks

    /// <summary>
    ///     nano helper.displayDNABlocks(): each block a grey number (an SE block's in its label colour, clickable to
    ///     relabel) and its three hex digits as links, the selected digit green.
    /// </summary>
    private Control Blocks(VgDnaConsoleState state, List<int> blocks, int selectedBlock, int selectedSubblock, bool se)
    {
        if (!state.Viable || blocks.Count == 0)
            return Text(Span(Escape(Loc.GetString("vg-dna-console-place-subject")), "average", false));

        var grid = new GridContainer { Columns = 7, HSeparationOverride = 0, VSeparationOverride = 5 };
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = i + 1;
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, MinWidth = 90 };

            var label = se && i < state.Labels.Count ? state.Labels[i] : null;
            var number = new Button
            {
                Text = block.ToString(),
                MinSize = new Vector2(20, 20),
                ToolTip = label is { Name.Length: > 0 } ? label.Name : null,
                StyleBoxOverride = new StyleBoxFlat
                {
                    BackgroundColor = label?.Color ?? BlockNumber,
                    BorderColor = LinkBorder,
                    BorderThickness = new Thickness(1),
                    ContentMarginLeftOverride = 2,
                    ContentMarginRightOverride = 2,
                },
                Margin = new Thickness(0, 0, 2, 0),
            };
            if (se)
            {
                number.OnPressed += _ =>
                {
                    _editingLabel = block;
                    Rebuild();
                };
            }
            else
            {
                number.Disabled = true;
            }

            row.AddChild(number);

            var hex = VgDna.Encode(blocks[i]);
            for (var sub = 1; sub <= 3; sub++)
            {
                var subblock = sub;
                var selected = block == selectedBlock && subblock == selectedSubblock;
                var digit = Link(hex[sub - 1].ToString(),
                    () => Do(se ? VgDnaConsoleAction.SelectSEBlock : VgDnaConsoleAction.SelectUIBlock, block, subblock),
                    selected, false);
                digit.MinWidth = 16;
                digit.Margin = new Thickness(0);
                row.AddChild(digit);
            }

            grid.AddChild(row);
        }

        return grid;
    }

    /// <summary>vg13 changeBlockLabel's two prompts: the label, then its colour.</summary>
    private Control LabelEditor(VgDnaConsoleState state, int block)
    {
        var label = state.Labels[block - 1];
        var name = new LineEdit { Text = label.Name, HorizontalExpand = true, PlaceHolder = Loc.GetString("vg-dna-console-new-label") };
        var colour = new LineEdit { Text = label.Color.ToHex(), MinWidth = 90 };

        void Commit()
        {
            _editingLabel = null;
            Do(VgDnaConsoleAction.ChangeBlockLabel, block, text: name.Text,
                color: Color.TryFromHex(colour.Text, out var parsed) ? parsed : null);
            Rebuild();
        }

        name.OnTextEntered += _ => Commit();
        colour.OnTextEntered += _ => Commit();

        var row = Row(name, colour,
            Link(Loc.GetString("vg-dna-console-set-label"), Commit, false, false),
            Link(Loc.GetString("vg-dna-console-cancel"), () =>
            {
                _editingLabel = null;
                Rebuild();
            }, false, false));
        name.GrabKeyboardFocus();
        return Line(Loc.GetString("vg-dna-console-edit-label", ("block", block)), row);
    }

    /// <summary>vg13 createBlockInjector's prompt: "Select Block", as "n:HEX".</summary>
    private Control BlockPicker(VgDnaRecord buffer, int id)
    {
        var picker = new OptionButton { MinWidth = 120 };
        var blocks = buffer.Blocks;
        for (var i = 0; i < blocks.Count; i++)
        {
            picker.AddItem($"{i + 1}:{VgDna.Encode(blocks[i])}", i + 1);
        }

        picker.OnItemSelected += args => picker.SelectId(args.Id);

        return Line(Loc.GetString("vg-dna-console-select-block"), Row(picker,
            Link(Loc.GetString("vg-dna-console-create"), () =>
            {
                _blockInjector = null;
                Do(VgDnaConsoleAction.CreateInjector, id, picker.SelectedId);
            }, false, false)));
    }

    #endregion

    private static string StoredData(VgDnaRecord record)
    {
        var text = Loc.GetString((record.Types & VgDnaBuffer.UI) != 0
            ? "vg-dna-console-unique-identifiers"
            : "vg-dna-console-structural-enzymes");
        if ((record.Types & VgDnaBuffer.UE) != 0)
            text += Loc.GetString("vg-dna-console-plus-ue");
        return text;
    }

    private static Control H4(string text)
    {
        var label = Text($"[bold]{Escape(text)}[/bold]", Heading);
        label.Margin = new Thickness(0, 8, 0, 4);
        return label;
    }

    /// <summary>nano .itemLabelNarrow and .itemContentWide.</summary>
    private static Control Line(string label, Control content)
    {
        var labelControl = Text(Escape(label), ItemLabel);
        labelControl.MinWidth = 140;
        labelControl.MaxWidth = 140;
        content.HorizontalExpand = true;
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children = { labelControl, content },
        };
    }
}
