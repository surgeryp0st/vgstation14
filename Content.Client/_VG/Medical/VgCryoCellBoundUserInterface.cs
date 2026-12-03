using Content.Shared._VG.Medical;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Medical;

public sealed class VgCryoCellBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgCryoCellWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgCryoCellWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgCryoCellState cast)
            _window?.Update(cast);
    }
}
