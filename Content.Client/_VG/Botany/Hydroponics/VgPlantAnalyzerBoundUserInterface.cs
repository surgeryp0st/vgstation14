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
        if (state is VgPlantAnalyzerState { Scan: { } scan })
            _window?.Update(scan);
    }
}
