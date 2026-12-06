using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Security;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Security;

public sealed class VgDoorTimerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgDoorTimerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgDoorTimerWindow>();
        _window.Send += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgDoorTimerState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 door timer attack_hand(): a 400x500 browse() window.</summary>
public sealed class VgDoorTimerWindow : VgBrowserWindow
{
    public event Action<BoundUserInterfaceMessage>? Send;

    public VgDoorTimerWindow() : base(new Vector2(400, 500))
    {
    }

    public void Update(VgDoorTimerState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Rule());
        Page.AddChild(Html(Loc.GetString("vg-door-timer-heading", ("tag", state.IdTag))));
        Page.AddChild(state.Timing
            ? Link(Loc.GetString("vg-door-timer-stop"), () => Send?.Invoke(new VgDoorTimerTimingMessage(false)))
            : Link(Loc.GetString("vg-door-timer-start"), () => Send?.Invoke(new VgDoorTimerTimingMessage(true))));

        Page.AddChild(Html(Loc.GetString("vg-door-timer-time-left",
            ("minutes", state.TimeLeft / 60 % 60), ("seconds", (state.TimeLeft % 60).ToString("00")))));
        Page.AddChild(Row(
            Link("-", () => Send?.Invoke(new VgDoorTimerAdjustMessage(-60))),
            Link("-", () => Send?.Invoke(new VgDoorTimerAdjustMessage(-1))),
            Link("+", () => Send?.Invoke(new VgDoorTimerAdjustMessage(1))),
            Link("+", () => Send?.Invoke(new VgDoorTimerAdjustMessage(60)))));

        foreach (var charging in state.FlashersCharging)
        {
            Page.AddChild(new Control { MinHeight = 8 });
            Page.AddChild(Link(Loc.GetString(charging ? "vg-door-timer-flash-charging" : "vg-door-timer-flash"),
                () => Send?.Invoke(new VgDoorTimerFlashMessage())));
        }

        Page.AddChild(new Control { MinHeight = 8 });
        Page.AddChild(Link(Loc.GetString("vg-door-timer-close"), Close));
    }
}
