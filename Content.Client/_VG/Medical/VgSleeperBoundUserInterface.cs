using Content.Shared._VG.Medical;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Medical;

public sealed class VgSleeperBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgSleeperWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgSleeperWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgSleeperState cast)
            _window?.Update(cast);
    }
}
