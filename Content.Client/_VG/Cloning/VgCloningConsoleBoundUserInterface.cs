using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cloning;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Cloning;

public sealed class VgCloningConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgCloningConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgCloningConsoleWindow>();
        _window.Act += (action, a, text) => SendMessage(new VgCloningConsoleMessage(action, a, text));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgCloningConsoleState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 /obj/machinery/computer/cloning attack_hand(): the "Cloning System Control" page.</summary>
public sealed class VgCloningConsoleWindow : VgBrowserWindow
{
    public event Action<VgCloningConsoleAction, int, string?>? Act;

    public VgCloningConsoleWindow() : base(new Vector2(420, 480))
    {
        Title = Loc.GetString("vg-cloning-window-title");
    }

    private void Send(VgCloningConsoleAction action, int a = 0, string? text = null)
    {
        Act?.Invoke(action, a, text);
    }

    private static string L(string id, params (string, object)[] args)
    {
        return Loc.GetString(id, args);
    }

    private static string E(string text) => VgHtml.Escape(text);

    public void Update(VgCloningConsoleState state)
    {
        Page.RemoveAllChildren();

        // vg13 menu 4 replaces the whole page.
        if (state.Menu == 4)
        {
            DeletePage(state);
            return;
        }

        Page.AddChild(Html($"<b>{L("vg-cloning-window-title")}</b>"));
        Page.AddChild(Row(Link(L("vg-cloning-refresh"), () => Send(VgCloningConsoleAction.Refresh))));
        if (state.Temp.Length > 0)
            Page.AddChild(Html(state.Temp));

        switch (state.Menu)
        {
            case 2:
                RecordsPage(state);
                break;
            case 3:
                RecordPage(state);
                break;
            default:
                MainPage(state);
                break;
        }
    }

    private void MainPage(VgCloningConsoleState state)
    {
        Page.AddChild(Rule());
        Page.AddChild(Html($"<b>{L("vg-cloning-modules")}</b>"));
        Page.AddChild(Html(state.Scanners.Count == 0
            ? $"<font color=red>{L("vg-cloning-scanner-error")}</font>"
            : $"<font color=green>{L("vg-cloning-scanner-found")}</font>"));
        Page.AddChild(Html(state.PodBiomass.Count == 0
            ? $"<font color=red>{L("vg-cloning-pod-error")}</font>"
            : $"<font color=green>{L("vg-cloning-pod-found")}</font>"));

        Page.AddChild(Rule());
        Page.AddChild(Html($"<b>{L("vg-cloning-scanner-functions")}</b>"));
        if (state.Loading)
            Page.AddChild(Html($"<b>{L("vg-cloning-scanning")}</b>"));
        else if (state.ScanTemp.Length > 0)
            Page.AddChild(Html($"<b>{E(state.ScanTemp)}</b>"));

        if (state.Scanners.Count == 0)
            Page.AddChild(Html(L("vg-cloning-no-scanners")));

        for (var i = 0; i < state.Scanners.Count; i++)
        {
            var index = i;
            var scanner = state.Scanners[i];
            Page.AddChild(Row(Html(L("vg-cloning-scanner-lock", ("i", i + 1))),
                Link(L(scanner.Locked ? "vg-cloning-locked" : "vg-cloning-unlocked"),
                    () => Send(VgCloningConsoleAction.Lock, index))));
            if (scanner.Occupant is { } occupant)
            {
                Page.AddChild(Row(Link(L("vg-cloning-scan", ("name", occupant)),
                    () => Send(VgCloningConsoleAction.Scan, index))));
            }
        }

        for (var i = 0; i < state.PodBiomass.Count; i++)
        {
            Page.AddChild(Html(L("vg-cloning-pod-biomass-line", ("i", i + 1), ("biomass", state.PodBiomass[i]))));
        }

        Page.AddChild(Rule());
        Page.AddChild(Html($"<b>{L("vg-cloning-database-functions")}</b>"));
        Page.AddChild(Row(Link(state.Records.Count > 0
                ? L("vg-cloning-view-records-count", ("count", state.Records.Count))
                : L("vg-cloning-view-records"),
            () => Send(VgCloningConsoleAction.Menu, 2))));
        if (state.HasDisk)
            Page.AddChild(Row(Link(L("vg-cloning-eject-disk"), () => Send(VgCloningConsoleAction.EjectDisk))));
    }

    private void RecordsPage(VgCloningConsoleState state)
    {
        Page.AddChild(Rule());
        Page.AddChild(Html($"<b>{L("vg-cloning-current-records")}</b>"));
        Page.AddChild(Row(Link(L("vg-cloning-back"), () => Send(VgCloningConsoleAction.Menu, 1))));
        for (var i = 0; i < state.Records.Count; i++)
        {
            var index = i;
            Page.AddChild(Row(Html("• "), Link(state.Records[i], () => Send(VgCloningConsoleAction.ViewRecord, index))));
        }
    }

    private void RecordPage(VgCloningConsoleState state)
    {
        Page.AddChild(Rule());
        Page.AddChild(Html($"<b>{L("vg-cloning-selected-record")}</b>"));
        Page.AddChild(Row(Link(L("vg-cloning-back"), () => Send(VgCloningConsoleAction.Menu, 2))));
        if (!state.HasActive)
        {
            Page.AddChild(Html($"<font color=red>{L("vg-cloning-record-not-found")}</font>"));
            return;
        }

        Page.AddChild(Row(Link(L("vg-cloning-edit-record-link"), () => Send(VgCloningConsoleAction.DeleteRecord))));
        Page.AddChild(Html($"<b>{L("vg-cloning-name")}</b> {E(state.ActiveName)}"));

        if (state.HasDisk)
        {
            Page.AddChild(Row(
                Link(L("vg-cloning-load-disk"), () => Send(VgCloningConsoleAction.LoadDisk)),
                Html(L("vg-cloning-save")),
                Link(L("vg-cloning-save-ue"), () => Send(VgCloningConsoleAction.SaveDisk, 1)),
                Html(L("vg-cloning-save")),
                Link(L("vg-cloning-save-ui"), () => Send(VgCloningConsoleAction.SaveDisk, 0)),
                Html(L("vg-cloning-save")),
                Link(L("vg-cloning-save-se"), () => Send(VgCloningConsoleAction.SaveDisk, 2))));
        }

        Page.AddChild(Html($"<b>UI:</b> {state.ActiveUI}"));
        Page.AddChild(Html($"<b>SE:</b> {state.ActiveSE}"));

        if (state.BiomassFound)
            Page.AddChild(Row(Link(L("vg-cloning-clone"), () => Send(VgCloningConsoleAction.Clone))));
        else
            Page.AddChild(Html($"<b>{L("vg-cloning-insufficient-biomass")}</b>"));
    }

    private void DeletePage(VgCloningConsoleState state)
    {
        Page.AddChild(Html(state.Temp));
        if (state.Emagged)
        {
            Page.AddChild(Html($"<b>{L("vg-cloning-edit-record-header")}</b>"));

            var name = new LineEdit { HorizontalExpand = true, PlaceHolder = L("vg-cloning-name-prompt") };
            Page.AddChild(Row(name, Link(L("vg-cloning-change-name"),
                () => Send(VgCloningConsoleAction.ChangeName, 0, name.Text))));

            var species = new OptionButton { HorizontalExpand = true };
            var ids = new List<string> { "random" };
            ids.AddRange(state.Species);
            for (var i = 0; i < ids.Count; i++)
            {
                species.AddItem(ids[i], i);
            }

            species.OnItemSelected += args => species.SelectId(args.Id);
            Page.AddChild(Row(species, Link(L("vg-cloning-change-species"),
                () => Send(VgCloningConsoleAction.ChangeSpecies, 0, ids[species.SelectedId]))));
        }

        Page.AddChild(Html($"<b>{L("vg-cloning-record-deletion")}</b>"));
        Page.AddChild(Row(Link(L("vg-cloning-scan-card"), () => Send(VgCloningConsoleAction.DeleteRecord))));
        Page.AddChild(Row(Link(L("vg-cloning-return"), () => Send(VgCloningConsoleAction.Menu, 3))));
    }
}
