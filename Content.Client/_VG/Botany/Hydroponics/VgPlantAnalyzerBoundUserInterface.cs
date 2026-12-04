using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Botany.Hydroponics;

public sealed class VgPlantAnalyzerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgPlantAnalyzerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgPlantAnalyzerWindow>();
        _window.Print += () => SendMessage(new VgPlantAnalyzerPrintMessage());
        _window.Clear += () => SendMessage(new VgPlantAnalyzerClearMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgPlantAnalyzerState cast)
            _window?.Update(cast.Html);
    }
}

/// <summary>vg13 plant analyzer report window, 500x600, with print and clear links.</summary>
public sealed class VgPlantAnalyzerWindow : VgBrowserWindow
{
    public event Action? Print;
    public event Action? Clear;

    public VgPlantAnalyzerWindow() : base(new Vector2(500, 600))
    {
        Title = Loc.GetString("vg-plant-analyzer-window");
    }

    public void Update(string html)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(html));
        Page.AddChild(Row(Link(Loc.GetString("vg-plant-analyzer-print"), () => Print?.Invoke()),
            Link(Loc.GetString("vg-plant-analyzer-clear"), () => Clear?.Invoke())));
    }
}
