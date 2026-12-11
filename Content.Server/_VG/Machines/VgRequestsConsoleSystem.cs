using System.Linq;
using System.Text;
using Content.Server._VG.VGUI;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Machines;

/// <summary>vg13 requests consoles. See <see cref="VgRequestsConsoleComponent"/>.</summary>
public sealed partial class VgRequestsConsoleSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier RequestSound = new SoundPathSpecifier("/Audio/_VG/Machines/request.ogg");
    private static readonly SoundSpecifier UrgentSound = new SoundPathSpecifier("/Audio/_VG/Machines/request_urgent.ogg");
    private static readonly SoundSpecifier AnnounceSound = new SoundPathSpecifier("/Audio/_VG/Vox/bloop.ogg");
    private static readonly TimeSpan BeepDelay = TimeSpan.FromSeconds(1);

    /// <summary>vg13 MAX_MESSAGE_LEN.</summary>
    private const int MaxMessageLength = 1024;

    /// <summary>vg13 access_RC_announce: the heads of staff's.</summary>
    private const string AnnounceAccess = "Command";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgRequestsConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgRequestsConsoleComponent, PowerChangedEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgRequestsConsoleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgRequestsConsoleComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgRequestsConsoleComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgRequestsConsoleComponent, BoundUIClosedEvent>((uid, comp, args) => comp.Prompts.Remove(args.Actor));
    }

    /// <summary>vg13 set_department(): it's named for its department.</summary>
    private void OnMapInit(Entity<VgRequestsConsoleComponent> ent, ref MapInitEvent args)
    {
        _metaData.SetEntityName(ent, Loc.GetString("vg-requests-console-name", ("department", ent.Comp.Department)));
        UpdateIcon(ent);
    }

    /// <summary>vg13 ckey(): lower case letters and digits only.</summary>
    public static string Ckey(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsAsciiLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>vg13 reject_bad_text(): no markup, nothing past the length limit; empty if nothing's left.</summary>
    private static string Clean(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text)
        {
            if (c is '<' or '>' or '[' or ']' or '\\' || char.IsControl(c))
                continue;
            sb.Append(c);
        }
        var clean = sb.ToString().Trim();
        return clean.Length > MaxMessageLength ? clean[..MaxMessageLength] : clean;
    }

    private static bool Takes(int type, VgRequestsScreen list)
    {
        return list switch
        {
            VgRequestsScreen.Assistance => type is 1 or 4 or 5 or 7,
            VgRequestsScreen.Supplies => type is 2 or 4 or 6 or 7,
            VgRequestsScreen.Information => type is 3 or 5 or 6 or 7,
            _ => false,
        };
    }

    /// <summary>vg13 req_console_assistance etc.: the departments listed for that kind of request.</summary>
    public List<string> Departments(VgRequestsScreen list)
    {
        var departments = new List<string>();
        var query = EntityQueryEnumerator<VgRequestsConsoleComponent>();
        while (query.MoveNext(out var console))
        {
            if (Takes(console.DepartmentType, list) && !departments.Contains(console.Department))
                departments.Add(console.Department);
        }
        departments.Sort(StringComparer.Ordinal);
        return departments;
    }

    private void UpdateIcon(Entity<VgRequestsConsoleComponent> ent)
    {
        var state = !_power.IsPowered(ent.Owner)
            ? "req_comp_off"
            : ent.Comp.NewMessagePriority switch
            {
                1 => "req_comp2",
                2 => "req_comp3",
                _ => "req_comp0",
            };
        _appearance.SetData(ent, VgRequestsConsoleVisuals.State, state);
    }

    /// <summary>vg13 interact(): the main menu resets what was being written, and viewing messages clears the light.</summary>
    private void UpdateUi(Entity<VgRequestsConsoleComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Screen == VgRequestsScreen.Main)
            comp.AnnounceAuth = false;

        if (comp.Screen == VgRequestsScreen.Messages)
        {
            var query = EntityQueryEnumerator<VgRequestsConsoleComponent>();
            while (query.MoveNext(out var uid, out var console))
            {
                if (console.Department != comp.Department || console.NewMessagePriority == 0)
                    continue;
                console.NewMessagePriority = 0;
                UpdateIcon((uid, console));
                if (uid != ent.Owner)
                    UpdateUi((uid, console));
            }
        }

        _vgui.Update(ent);
    }

    private void OnVgUiData(Entity<VgRequestsConsoleComponent> ent, ref VgUiDataEvent args)
    {
        var comp = ent.Comp;
        args.Data = new
        {
            comp.Department,
            Screen = comp.Screen.ToString().ToLowerInvariant(),
            Departments = Departments(comp.Screen).Where(d => d != comp.Department).ToList(),
            Messages = comp.Messages.Select(m => new { m.Html, m.ReplyTo }).ToList(),
            comp.NewMessagePriority,
            comp.Dpt,
            comp.Message,
            comp.MsgVerified,
            comp.MsgStamped,
            comp.AnnouncementConsole,
            comp.AnnounceAuth,
            comp.Silent,
            Prompt = comp.Prompts.TryGetValue(args.Actor, out var prompt) ? new { prompt.Id } : null,
        };
    }

    /// <summary>
    ///     vg13 Topic(): setScreen, write (asks for the message with an input() box: here the window's own prompt,
    ///     one per user), department (send), toggleSilent, writeAnnouncement and sendAnnouncement.
    /// </summary>
    private void OnVgUiAction(Entity<VgRequestsConsoleComponent> ent, ref VgUiActionEvent args)
    {
        if (!CanUse(ent))
            return;
        var comp = ent.Comp;
        switch (args.Action)
        {
            case "screen" when args.TryGetString("screen", out var screen) && Enum.TryParse<VgRequestsScreen>(screen, true, out var s):
                SetScreen(ent, s);
                break;
            case "prompt" when args.TryGetString("to", out var to):
                args.TryGetBool("high", out var high);
                comp.Prompts[args.Actor] = (++comp.PromptCount, to, high);
                break;
            case "cancel":
                comp.Prompts.Remove(args.Actor);
                break;
            case "write" when comp.Prompts.Remove(args.Actor, out var p):
                args.TryGetString("text", out var text);
                if (p.To == "announcement")
                    WriteAnnouncement(ent, args.Actor, text ?? "");
                else
                    Write(ent, args.Actor, p.To, p.High, text ?? "");
                break;
            case "send" when comp.Screen == VgRequestsScreen.Authentication && comp.Message.Length > 0:
                Send(ent, args.Actor);
                break;
            case "silent":
                comp.Silent = !comp.Silent;
                break;
            case "announce" when comp.AnnounceAuth && comp.Message.Length > 0:
                MakeAnnouncement(ent, comp.Message, args.Actor);
                break;
            default:
                return;
        }
        UpdateUi(ent);
    }

    private bool CanUse(EntityUid uid)
    {
        return _power.IsPowered(uid);
    }

    private void ResetMain(VgRequestsConsoleComponent comp)
    {
        comp.Dpt = "";
        comp.MsgVerified = "";
        comp.MsgStamped = "";
        comp.Message = "";
        comp.Priority = -1;
        comp.Screen = VgRequestsScreen.Main;
    }

    private void SetScreen(Entity<VgRequestsConsoleComponent> ent, VgRequestsScreen screen)
    {
        switch (screen)
        {
            case VgRequestsScreen.Announcement when !ent.Comp.AnnouncementConsole:
                return;
            case VgRequestsScreen.Assistance or VgRequestsScreen.Supplies or VgRequestsScreen.Information
                or VgRequestsScreen.Messages or VgRequestsScreen.Announcement:
                ent.Comp.Screen = screen;
                break;
            default:
                ResetMain(ent.Comp);
                break;
        }
    }

    private void Write(Entity<VgRequestsConsoleComponent> ent, EntityUid user, string department, bool high, string typed)
    {
        var dpt = Ckey(department);
        var text = Clean(typed);
        if (dpt.Length == 0 || text.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-requests-console-invalid"), ent, user, PopupType.SmallCaution);
            ResetMain(ent.Comp);
        }
        else
        {
            ent.Comp.Dpt = dpt;
            ent.Comp.Message = text;
            ent.Comp.Priority = high ? 2 : -1;
            ent.Comp.Screen = VgRequestsScreen.Authentication;
        }
    }

    /// <summary>vg13 Topic "department": sends the message to every console of that department.</summary>
    public void Send(Entity<VgRequestsConsoleComponent> ent, EntityUid? user)
    {
        var comp = ent.Comp;
        var sending = new StringBuilder(comp.Message).Append("<br>");
        if (comp.MsgVerified.Length > 0)
            sending.Append(comp.MsgVerified).Append("<br>");
        if (comp.MsgStamped.Length > 0)
            sending.Append(comp.MsgStamped).Append("<br>");

        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(user):user} sent a message through {ToPrettyString(ent):console} ({comp.Department}) to {comp.Dpt}: \"{comp.Message}\". Stamped: {comp.MsgStamped}. Verified: {comp.MsgVerified}. Priority: {comp.Priority}");

        comp.Screen = VgRequestsScreen.Failed;
        var high = comp.Priority == 2;
        var query = EntityQueryEnumerator<VgRequestsConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (Ckey(console.Department) != comp.Dpt)
                continue;
            comp.Screen = VgRequestsScreen.Sent;
            var priority = high ? 2 : 1;
            if (console.NewMessagePriority < priority)
            {
                console.NewMessagePriority = priority;
                UpdateIcon((uid, console));
            }
            if (!console.Silent)
            {
                var alert = high
                    ? Loc.GetString("vg-requests-console-beep-priority", ("console", uid), ("department", comp.Department))
                    : Loc.GetString("vg-requests-console-beep", ("console", uid), ("department", comp.Department));
                _vgPopup.Visible(uid, VgHtml.ToMarkup(alert), null, null, PopupType.Medium);
                console.Beeps = 3;
                console.UrgentBeeps = high;
                console.NextBeep = _timing.CurTime;
            }
            var header = high
                ? Loc.GetString("vg-requests-console-from-priority", ("department", comp.Department))
                : Loc.GetString("vg-requests-console-from", ("department", comp.Department));
            console.Messages.Add(new VgRequestsMessage(header + "<br>" + sending, comp.Department, high));
            if (uid != ent.Owner)
                UpdateUi((uid, console));
        }
        if (comp.Screen == VgRequestsScreen.Sent)
        {
            comp.Messages.Add(new VgRequestsMessage(
                Loc.GetString("vg-requests-console-sent-to", ("department", comp.Dpt)) + "<br>" + comp.Message, null, false));
        }
    }

    private void WriteAnnouncement(Entity<VgRequestsConsoleComponent> ent, EntityUid user, string typed)
    {
        if (ent.Comp.Screen != VgRequestsScreen.Announcement)
            return;
        var text = Clean(typed);
        if (text.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-requests-console-invalid"), ent, user, PopupType.SmallCaution);
            ent.Comp.Message = "";
            ent.Comp.AnnounceAuth = false;
            ent.Comp.Screen = VgRequestsScreen.Main;
        }
        else
        {
            ent.Comp.Message = text;
        }
    }

    /// <summary>vg13 make_announcement(): every player reads it, with the vox bloop.</summary>
    public void MakeAnnouncement(Entity<VgRequestsConsoleComponent> ent, string message, EntityUid? user)
    {
        if (!ent.Comp.AnnouncementConsole)
            return;
        var html = Loc.GetString("vg-requests-console-announcement", ("department", ent.Comp.Department), ("message", message));
        var markup = VgHtml.ToMarkup(html);
        _chat.ChatMessageToAll(ChatChannel.Server, FormattedMessage.RemoveMarkupPermissive(markup), markup,
            EntityUid.Invalid, false, true);
        _audio.PlayGlobal(AnnounceSound, Filter.Broadcast(), true);
        _adminLog.Add(LogType.Chat, LogImpact.Medium,
            $"{ToPrettyString(user):user} made an announcement from {ToPrettyString(ent):console}: {message}");
        ent.Comp.AnnounceAuth = false;
        ent.Comp.Message = "";
        ent.Comp.Screen = VgRequestsScreen.Main;
    }

    /// <summary>vg13 attackby(): an ID or PDA verifies a message or authorises an announcement; a stamp stamps it.</summary>
    private void OnInteractUsing(Entity<VgRequestsConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var comp = ent.Comp;

        if (_idCard.TryGetIdCard(args.Used, out var id))
        {
            switch (comp.Screen)
            {
                case VgRequestsScreen.Authentication:
                    args.Handled = true;
                    comp.MsgVerified = Loc.GetString("vg-requests-console-verified",
                        ("name", id.Comp.FullName ?? ""), ("job", id.Comp.LocalizedJobTitle ?? ""));
                    UpdateUi(ent);
                    break;
                case VgRequestsScreen.Announcement:
                    args.Handled = true;
                    comp.AnnounceAuth = TryComp<AccessComponent>(id, out var access) && access.Tags.Contains(AnnounceAccess);
                    if (!comp.AnnounceAuth)
                        _popup.PopupEntity(Loc.GetString("vg-requests-console-unauthorised"), ent, args.User, PopupType.SmallCaution);
                    UpdateUi(ent);
                    break;
            }
            return;
        }

        if (TryComp<StampComponent>(args.Used, out _) && comp.Screen == VgRequestsScreen.Authentication)
        {
            args.Handled = true;
            comp.MsgStamped = Loc.GetString("vg-requests-console-stamped", ("stamp", Name(args.Used)));
            UpdateUi(ent);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgRequestsConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Beeps <= 0 || now < console.NextBeep)
                continue;
            console.Beeps--;
            console.NextBeep = now + BeepDelay;
            _audio.PlayPvs(console.UrgentBeeps ? UrgentSound : RequestSound, uid, AudioParams.Default.WithVariation(0.125f));
        }
    }
}
