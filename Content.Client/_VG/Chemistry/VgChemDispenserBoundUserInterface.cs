using Content.Shared._VG.Chemistry.Machines;
using Content.Shared.Chemistry;
using Content.Client.UserInterface.Controls;
using Content.Shared.Containers.ItemSlots;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Chemistry;

public sealed class VgChemDispenserBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgChemDispenserWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgChemDispenserWindow>();
        _window.SetInfoFromEntity(EntMan, Owner);
        _window.EjectButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SharedReagentDispenser.OutputSlotName));
        _window.AmountGrid.OnButtonPressed += s => SendMessage(new VgChemDispenserAmountMessage(int.Parse(s), false));
        _window.CustomButton.OnPressed += _ => SendCustom();
        _window.CustomAmount.OnTextEntered += _ => SendCustom();
        _window.OnDispense += id => SendMessage(new VgChemDispenserDispenseMessage(id));
    }

    private void SendCustom()
    {
        if (_window == null)
            return;

        if (int.TryParse(_window.CustomAmount.Text, out var amount) && amount > 0)
            SendMessage(new VgChemDispenserAmountMessage(amount, true));
        else
            _window.CustomButton.Pressed = false;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is VgChemDispenserState cast)
            _window?.UpdateState(cast);
    }
}
