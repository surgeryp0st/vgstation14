using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Kitchen;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 cooking machine input("Select production.") and the food press's alert(): pick one.</summary>
public sealed class VgCookingMachineBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgCookingMachineWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgCookingMachineWindow>();
        _window.Choose += id => SendMessage(new VgCookingMachineChoiceMessage(id));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgCookingMachineState cast)
            _window?.Update(cast);
    }
}

public sealed class VgCookingMachineWindow : VgBrowserWindow
{
    public event Action<string>? Choose;

    public VgCookingMachineWindow() : base(new Vector2(300, 400))
    {
    }

    public void Update(VgCookingMachineState state)
    {
        Title = state.Title;
        Page.RemoveAllChildren();
        for (var i = 0; i < state.Ids.Count && i < state.Labels.Count; i++)
        {
            var id = state.Ids[i];
            Page.AddChild(Link(state.Labels[i], () => Choose?.Invoke(id)));
        }
    }
}
