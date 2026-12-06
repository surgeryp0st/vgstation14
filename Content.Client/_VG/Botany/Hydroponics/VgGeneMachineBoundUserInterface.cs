using System.Numerics;
using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>
///     vg13 botany_isolator.tmpl and botany_editor.tmpl: the lysis-isolation centrifuge's and bioballistic delivery
///     system's windows.
/// </summary>
public sealed class VgGeneMachineBoundUserInterface : BoundUserInterface
{
    private DefaultWindow? _window;
    private BoxContainer? _root;

    public VgGeneMachineBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.MinSize = new Vector2(420, 360);
        _root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6) };
        _window.Contents.AddChild(_root);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgGeneMachineBuiState s && _root != null)
            Build(_root, s);
    }

    private static Label Heading(string key) => new() { Text = Loc.GetString(key), StyleClasses = { "LabelHeading" }, Margin = new Thickness(0, 6, 0, 2) };

    private static Label Notice(string key) => new() { Text = Loc.GetString(key), FontColorOverride = Color.Orange };

    private static BoxContainer Row(string label, string value)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        row.AddChild(new Label { Text = Loc.GetString(label), MinWidth = 140 });
        row.AddChild(new Label { Text = value, HorizontalExpand = true, ClipText = true });
        return row;
    }

    private Button Link(string key, BoundUserInterfaceMessage message)
    {
        var button = new Button { Text = Loc.GetString(key), Margin = new Thickness(0, 0, 4, 2) };
        button.OnPressed += _ => SendMessage(message);
        return button;
    }

    private static BoxContainer Buttons(params Control[] buttons)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        foreach (var button in buttons)
            row.AddChild(button);
        return row;
    }

    private void Build(BoxContainer root, VgGeneMachineBuiState s)
    {
        root.RemoveAllChildren();
        if (s.Active)
        {
            root.AddChild(new Label { Text = Loc.GetString("vg-gene-machine-ui-scanning") });
            return;
        }

        root.AddChild(Heading("vg-gene-machine-ui-buffer"));
        if (s.Kind == VgGeneMachineKind.Extractor)
        {
            if (s.SourceName != null)
            {
                root.AddChild(Row("vg-gene-machine-ui-source", s.SourceName));
                if (s.Disk)
                {
                    foreach (var gene in Enum.GetValues<VgPlantGene>())
                    {
                        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
                        row.AddChild(new Label { Text = Loc.GetString($"vg-gene-{gene.ToString().ToLowerInvariant()}"), MinWidth = 140 });
                        row.AddChild(Link("vg-gene-machine-ui-extract", new VgGeneMachineGetGeneMessage(gene)));
                        root.AddChild(row);
                    }

                    root.AddChild(Buttons(
                        Link("vg-gene-machine-ui-eject-disk", new VgGeneMachineEjectDiskMessage()),
                        Link("vg-gene-machine-ui-clear", new VgGeneMachineClearBufferMessage())));
                }
                else
                    root.AddChild(Notice("vg-gene-machine-ui-no-disk"));
            }
            else
            {
                root.AddChild(Notice("vg-gene-machine-ui-no-data"));
                if (s.Disk)
                    root.AddChild(Buttons(Link("vg-gene-machine-ui-eject-disk", new VgGeneMachineEjectDiskMessage())));
                else
                    root.AddChild(Notice("vg-gene-machine-ui-no-disk"));
            }

            root.AddChild(Heading("vg-gene-machine-ui-material"));
            if (s.Loaded != null)
            {
                root.AddChild(Row("vg-gene-machine-ui-packet", s.Loaded));
                root.AddChild(Buttons(
                    Link("vg-gene-machine-ui-process", new VgGeneMachineScanMessage()),
                    Link("vg-gene-machine-ui-eject-packet", new VgGeneMachineEjectPacketMessage())));
            }
            else
                root.AddChild(Notice("vg-gene-machine-ui-no-seeds"));

            return;
        }

        if (s.Disk)
        {
            root.AddChild(Row("vg-gene-machine-ui-source", s.SourceName ?? string.Empty));
            root.AddChild(Row("vg-gene-machine-ui-locus", s.Locus ?? string.Empty));
            root.AddChild(Buttons(Link("vg-gene-machine-ui-eject-disk-short", new VgGeneMachineEjectDiskMessage())));
        }
        else
            root.AddChild(Notice("vg-gene-machine-ui-no-disk-loaded"));

        root.AddChild(Heading("vg-gene-machine-ui-material"));
        if (s.Loaded == null)
        {
            root.AddChild(Notice("vg-gene-machine-ui-no-target"));
            return;
        }

        root.AddChild(Row("vg-gene-machine-ui-target", s.Loaded));
        root.AddChild(Buttons(
            Link("vg-gene-machine-ui-apply", new VgGeneMachineApplyMessage()),
            Link("vg-gene-machine-ui-eject-target", new VgGeneMachineEjectPacketMessage())));

        var mode = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        mode.AddChild(new Label { Text = Loc.GetString("vg-gene-machine-ui-method"), MinWidth = 180 });
        mode.AddChild(Link(s.Mode == VgGeneGunMode.Splice ? "vg-gene-machine-ui-splice" : "vg-gene-machine-ui-purge", new VgGeneMachineToggleModeMessage()));
        root.AddChild(mode);

        if (s.Mode != VgGeneGunMode.Splice)
            return;

        var splice = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        splice.AddChild(new Label { Text = Loc.GetString("vg-gene-machine-ui-multisplice"), MinWidth = 180 });
        var spin = new SpinBox { MinWidth = 100 };
        spin.InitDefaultButtons();
        spin.Value = s.TimesToSplice;
        spin.IsValid = v => v is >= 1 and <= 10;
        spin.ValueChanged += args => SendMessage(new VgGeneMachineSpliceAmountMessage(args.Value));
        splice.AddChild(spin);
        root.AddChild(splice);
    }
}
