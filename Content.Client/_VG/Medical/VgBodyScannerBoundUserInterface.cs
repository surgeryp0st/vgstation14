using Content.Shared._VG.Medical;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Medical;

public sealed class VgBodyScannerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgBodyScannerWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgBodyScannerWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.OnPrint += () => SendMessage(new VgBodyScannerPrintMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgBodyScannerState cast)
            _window?.Update(cast);
    }
}
