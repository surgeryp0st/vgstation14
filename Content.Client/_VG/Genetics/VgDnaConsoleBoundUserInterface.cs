using Content.Shared._VG.Genetics;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Genetics;

public sealed class VgDnaConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgDnaConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgDnaConsoleWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgDnaConsoleState cast)
            _window?.Update(cast);
    }
}
