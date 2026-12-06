using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Botany.Hydroponics;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>
///     vg13's plant analyzer popup (hydro_tools.dm afterattack()/attack_self()): the report as vg13 wrote it, one
///     window per analyzer, with [print report] [clear] under a fresh scan.
/// </summary>
public sealed class VgPlantAnalyzerPageSystem : EntitySystem
{
    private readonly Dictionary<NetEntity, VgBrowserWindow> _windows = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<VgPlantAnalyzerPageEvent>(OnPage);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var window in _windows.Values)
        {
            window.Close();
        }
        _windows.Clear();
    }

    private void OnPage(VgPlantAnalyzerPageEvent ev)
    {
        if (_windows.Remove(ev.Analyzer, out var old))
            old.Close();

        var window = new VgPlantAnalyzerWindow(ev, this) { Title = Loc.GetString("vg-plant-analyzer-window") };
        _windows[ev.Analyzer] = window;
        window.OnClose += () =>
        {
            if (_windows.TryGetValue(ev.Analyzer, out var open) && open == window)
                _windows.Remove(ev.Analyzer);
        };
        window.OpenCentered();
    }

    public void Link(NetEntity analyzer, bool clear)
    {
        RaiseNetworkEvent(new VgPlantAnalyzerLinkEvent(analyzer, clear));
    }
}

public sealed class VgPlantAnalyzerWindow : VgBrowserWindow
{
    public VgPlantAnalyzerWindow(VgPlantAnalyzerPageEvent ev, VgPlantAnalyzerPageSystem system)
        : base(ev.Links ? new Vector2(500, 600) : new Vector2(400, 500))
    {
        foreach (var line in ev.Html.Split(new[] { "<br>", "<BR>", "<br />", "<br/>" }, StringSplitOptions.None))
        {
            Page.AddChild(Html(line));
        }

        if (!ev.Links)
            return;

        Page.AddChild(Row(
            Link(Loc.GetString("vg-plant-analyzer-link-print"), () => system.Link(ev.Analyzer, false)),
            Link(Loc.GetString("vg-plant-analyzer-link-clear"), () =>
            {
                system.Link(ev.Analyzer, true);
                Close();
            })));
    }
}
