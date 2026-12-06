using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Machines;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Machines;

public sealed class VgRequestsConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgRequestsConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgRequestsConsoleWindow>();
        _window.Bui = this;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgRequestsConsoleState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 requests console interact()'s "request_console" browser window, with its input() boxes inline.</summary>
public sealed class VgRequestsConsoleWindow : VgBrowserWindow
{
    public BoundUserInterface? Bui;
    private VgRequestsConsoleState? _state;

    public VgRequestsConsoleWindow() : base(new Vector2(450, 400))
    {
        Title = Loc.GetString("vg-requests-console-title");
    }

    private void Send(BoundUserInterfaceMessage message)
    {
        Bui?.SendMessage(message);
    }

    private Button ScreenLink(string text, VgRequestsScreen screen)
    {
        return Link(Loc.GetString(text), () => Send(new VgRequestsSetScreenMessage(screen)));
    }

    public void Update(VgRequestsConsoleState state)
    {
        _state = state;
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-requests-console-heading", ("department", state.Department))));

        switch (state.Screen)
        {
            case VgRequestsScreen.Assistance:
            case VgRequestsScreen.Supplies:
            case VgRequestsScreen.Information:
                Page.AddChild(Html(Loc.GetString(state.Screen switch
                {
                    VgRequestsScreen.Assistance => "vg-requests-console-which-assistance",
                    VgRequestsScreen.Supplies => "vg-requests-console-which-supplies",
                    _ => "vg-requests-console-which-information",
                })));
                foreach (var dpt in state.Departments)
                {
                    var department = dpt;
                    Page.AddChild(Row(Html(department),
                        Link(Loc.GetString("vg-requests-console-message"), () => Prompt(text => new VgRequestsWriteMessage(department, false, text))),
                        Link(Loc.GetString("vg-requests-console-high"), () => Prompt(text => new VgRequestsWriteMessage(department, true, text)))));
                }
                Page.AddChild(ScreenLink("vg-requests-console-back", VgRequestsScreen.Main));
                break;
            case VgRequestsScreen.Sent:
                Page.AddChild(Html(Loc.GetString("vg-requests-console-sent")));
                Page.AddChild(ScreenLink("vg-requests-console-continue", VgRequestsScreen.Main));
                break;
            case VgRequestsScreen.Failed:
                Page.AddChild(Html(Loc.GetString("vg-requests-console-failed")));
                Page.AddChild(ScreenLink("vg-requests-console-continue", VgRequestsScreen.Main));
                break;
            case VgRequestsScreen.Messages:
                foreach (var msg in state.Messages)
                {
                    if (msg.ReplyTo is { } reply)
                    {
                        Page.AddChild(Link(reply, () => Prompt(text => new VgRequestsWriteMessage(reply, false, text))));
                    }
                    Page.AddChild(Html(msg.Html));
                }
                Page.AddChild(ScreenLink("vg-requests-console-back-main", VgRequestsScreen.Main));
                break;
            case VgRequestsScreen.Authentication:
                Page.AddChild(Html(Loc.GetString("vg-requests-console-auth-heading")));
                Page.AddChild(Html(Loc.GetString("vg-requests-console-auth-message", ("department", state.Dpt), ("message", state.Message))));
                Page.AddChild(Html(Loc.GetString("vg-requests-console-auth-hint")));
                Page.AddChild(Html(Loc.GetString("vg-requests-console-validated", ("verified", state.MsgVerified))));
                Page.AddChild(Html(Loc.GetString("vg-requests-console-stamped-by", ("stamped", state.MsgStamped))));
                Page.AddChild(Link(Loc.GetString("vg-requests-console-send"), () => Send(new VgRequestsSendMessage())));
                Page.AddChild(ScreenLink("vg-requests-console-back", VgRequestsScreen.Main));
                break;
            case VgRequestsScreen.Announcement:
                Page.AddChild(Html(Loc.GetString("vg-requests-console-announce-heading")));
                Page.AddChild(Html(Loc.GetString(state.AnnounceAuth ? "vg-requests-console-auth-accepted" : "vg-requests-console-swipe")));
                Page.AddChild(Row(Html(Loc.GetString("vg-requests-console-announce-message", ("message", state.Message))),
                    Link(Loc.GetString("vg-requests-console-write"), () => Prompt(text => new VgRequestsWriteAnnouncementMessage(text)))));
                if (state.AnnounceAuth && state.Message.Length > 0)
                    Page.AddChild(Link(Loc.GetString("vg-requests-console-announce-send"), () => Send(new VgRequestsSendAnnouncementMessage())));
                Page.AddChild(ScreenLink("vg-requests-console-back", VgRequestsScreen.Main));
                break;
            default:
                if (state.NewMessagePriority == 1)
                    Page.AddChild(Html(Loc.GetString("vg-requests-console-new")));
                if (state.NewMessagePriority == 2)
                    Page.AddChild(Html(Loc.GetString("vg-requests-console-new-priority")));
                Page.AddChild(ScreenLink("vg-requests-console-view", VgRequestsScreen.Messages));
                Page.AddChild(Rule());
                Page.AddChild(ScreenLink("vg-requests-console-assistance", VgRequestsScreen.Assistance));
                Page.AddChild(ScreenLink("vg-requests-console-supplies", VgRequestsScreen.Supplies));
                Page.AddChild(ScreenLink("vg-requests-console-information", VgRequestsScreen.Information));
                if (state.AnnouncementConsole)
                {
                    Page.AddChild(Rule());
                    Page.AddChild(ScreenLink("vg-requests-console-announce", VgRequestsScreen.Announcement));
                }
                Page.AddChild(Rule());
                Page.AddChild(Row(Html(Loc.GetString("vg-requests-console-speaker")),
                    Link(Loc.GetString(state.Silent ? "vg-requests-console-off" : "vg-requests-console-on"),
                        () => Send(new VgRequestsToggleSilentMessage()))));
                break;
        }
    }

    /// <summary>vg13's input() box: "Write your message:", then the message goes off with what was typed.</summary>
    private void Prompt(Func<string, BoundUserInterfaceMessage> make)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-requests-console-input")));
        var edit = new LineEdit { HorizontalExpand = true };
        Page.AddChild(edit);
        void Submit()
        {
            Send(make(edit.Text));
        }
        edit.OnTextEntered += _ => Submit();
        Page.AddChild(Row(Link(Loc.GetString("vg-requests-console-input-ok"), Submit),
            Link(Loc.GetString("vg-requests-console-input-cancel"), () =>
            {
                if (_state != null)
                    Update(_state);
            })));
        edit.GrabKeyboardFocus();
    }
}
