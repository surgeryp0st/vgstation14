using System.Numerics;
using Content.Client._VG.VGUI;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.VGUI;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>
///     vg13's plant analyzer popup (hydro_tools.dm afterattack()/attack_self()): the report as vg13 wrote it, one
///     window per analyzer (plant_analyzer.vgui), with [print report] [clear] under a fresh scan.
/// </summary>
public sealed class VgPlantAnalyzerPageSystem : EntitySystem
{
    private readonly Dictionary<NetEntity, VgUiWindow> _windows = new();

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

        var window = new VgUiWindow();
        _windows[ev.Analyzer] = window;
        window.OnClose += () =>
        {
            if (_windows.TryGetValue(ev.Analyzer, out var open) && open == window)
                _windows.Remove(ev.Analyzer);
        };
        var data = VgUiValue.Map(new Dictionary<string, VgUiValue>
        {
            ["html"] = VgUiValue.Of(ev.Html),
            ["links"] = VgUiValue.Of(ev.Links),
        });
        window.OpenCentered();
        window.ShowLocal("plant_analyzer", Loc.GetString("vg-plant-analyzer-window"), data,
            ev.Links ? new Vector2(500, 600) : new Vector2(400, 500),
            (action, _) => RaiseNetworkEvent(new VgPlantAnalyzerLinkEvent(ev.Analyzer, action == "clear")));
    }
}
