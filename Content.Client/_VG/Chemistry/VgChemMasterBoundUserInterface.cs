using Content.Shared._VG.Chemistry.Machines;
using Content.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Chemistry;

public sealed class VgChemMasterBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgChemMasterWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgChemMasterWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Send += SendMessage;
        _window.EjectButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SharedChemMaster.InputSlotName));
        _window.EjectPillBottleButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SharedChemMaster.OutputSlotName));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgChemMasterState cast)
            _window?.UpdateState(cast);
    }
}
