// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.PDA;
using Content.Shared._VG.Jobs;
using Content.Shared.Abilities.Mime;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Database;
using Content.Shared.Dataset;
using Content.Shared.GameTicking;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Jobs;

/// <summary>
///     vg13 job post_equip() extras from the <see cref="VgJobPrototype"/>: the clown's name from clown_names, the
///     spells (add_spell()), and mob_rename_self(): the "Pick a name" alert for a minute, which asks for a new name
///     (rename_self(): three tries at a name reject_bad_name() takes and nobody living has). Also the mime's
///     /spell/targeted/oathbreak.
/// </summary>
public sealed class VgNamePickSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MimePowersSystem _mime = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly ProtoId<AlertPrototype> NamePickAlert = "VgNamePick";

    /// <summary>vg13 name_pick timeout.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>vg13 rename_self(): tries at a suitable name.</summary>
    private const int Tries = 3;

    /// <summary>vg13 MAX_NAME_LEN.</summary>
    private const int MaxNameLength = 52;

    /// <summary>vg13 reject_bad_name(): names too much like a thing on the map.</summary>
    private static readonly string[] BadNames = { "space", "floor", "wall", "r-wall", "monkey", "unknown", "inactive ai", "plating" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<VgNamePickComponent, VgNamePickAlertEvent>(OnNamePickClicked);
        SubscribeLocalEvent<MimePowersComponent, VgMimeOathbreakActionEvent>(OnOathbreak);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId == null || !_prototypes.TryIndex<VgJobPrototype>(ev.JobId, out var job))
            return;

        // vg13 clown: fully_replace_character_name(real_name, pick(clown_names)).
        if (job.RandomName is { } names && _prototypes.TryIndex(names, out var dataset) && dataset.Values.Count > 0)
            _meta.SetEntityName(ev.Mob, _random.Pick(dataset.Values));

        foreach (var spell in job.Spells)
        {
            _actions.AddAction(ev.Mob, spell);
        }

        if (job.NamePick is { } role)
            OfferNamePick(ev.Mob, role);
    }

    /// <summary>vg13 mob_rename_self(): the alert, which goes after a minute.</summary>
    public void OfferNamePick(EntityUid mob, string role)
    {
        var comp = EnsureComp<VgNamePickComponent>(mob);
        comp.Role = role;
        comp.Expires = _timing.CurTime + Timeout;
        _alerts.ShowAlert(mob, NamePickAlert);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgNamePickComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Expires <= now)
                Clear(uid);
        }
    }

    private void Clear(EntityUid uid)
    {
        _alerts.ClearAlert(uid, NamePickAlert);
        RemCompDeferred<VgNamePickComponent>(uid);
    }

    private void OnNamePickClicked(Entity<VgNamePickComponent> ent, ref VgNamePickAlertEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var role = ent.Comp.Role;
        Clear(ent);
        if (_players.TryGetSessionByEntity(ent, out var session))
            Ask(ent, session, role, Tries);
    }

    /// <summary>vg13 rename_self(): <c>input(src, namepick_message, "Name change", oldname) as text</c>.</summary>
    private void Ask(EntityUid mob, ICommonSession session, string role, int tries)
    {
        var old = Name(mob);
        _dialog.OpenText(session, Loc.GetString("vg-name-pick-title"), Loc.GetString("vg-name-pick-prompt", ("role", role)), old,
            text =>
            {
                if (TerminatingOrDeleted(mob))
                    return;

                var name = RejectBadName(text);
                if (name != null && Taken(mob, name))
                    name = null;
                if (name == null)
                {
                    _chat.DispatchServerMessage(session, Loc.GetString("vg-name-pick-bad"));
                    if (tries > 1)
                        Ask(mob, session, role, tries - 1);
                    return;
                }

                _chat.DispatchServerMessage(session, Loc.GetString("vg-name-pick-done", ("name", name)));
                _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} picked the name {name} (was {old})");
                // fully_replace_character_name(): SS14 renames the ID card, PDA and mind with it.
                _meta.SetEntityName(mob, name);
            });
    }

    /// <summary>vg13 rename_self(): no other living player has the name.</summary>
    private bool Taken(EntityUid mob, string name)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } other && other != mob && HasComp<MindContainerComponent>(other) &&
                string.Equals(Name(other), name, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    ///     vg13 reject_bad_name(): letters (capitalised after a space), common name punctuation, single spaces; anything
    ///     else rejects the name, as does one shorter than two letters, longer than 52 characters, or like a thing.
    /// </summary>
    public static string? RejectBadName(string? input, bool allowNumbers = false)
    {
        if (string.IsNullOrEmpty(input) || input.Length > MaxNameLength)
            return null;

        var space = true;
        var started = false;
        var letters = 0;
        var output = new StringBuilder();
        foreach (var c in input.Trim())
        {
            if (char.IsLetter(c))
            {
                output.Append(space ? char.ToUpperInvariant(c) : c);
                started = true;
                space = false;
                letters++;
            }
            else if (char.IsAsciiDigit(c) || "~|@:#$%&*+".Contains(c))
            {
                if (!allowNumbers || !started)
                    continue;
                output.Append(c);
                space = false;
                if (char.IsAsciiDigit(c))
                    letters++;
            }
            else if (c is '\'' or '-' or '.')
            {
                if (!started)
                    continue;
                output.Append(c);
                space = false;
            }
            else if (c == ' ')
            {
                if (space)
                    continue;
                space = true;
                output.Append(c);
            }
            else
            {
                return null;
            }
        }

        var result = output.ToString().Trim();
        foreach (var bad in BadNames)
        {
            if (string.Equals(result, bad, StringComparison.OrdinalIgnoreCase))
                return null;
        }

        return letters < 2 ? null : result;
    }

    /// <summary>vg13 /spell/targeted/oathbreak cast(): asked first; then the walls and the oath are gone for good.</summary>
    private void OnOathbreak(Entity<MimePowersComponent> ent, ref VgMimeOathbreakActionEvent args)
    {
        if (args.Handled || ent.Comp.VowBroken)
            return;
        args.Handled = true;

        if (!_players.TryGetSessionByEntity(ent, out var session))
            return;

        var action = args.Action.Owner;
        _dialog.OpenConfirm(session, Loc.GetString("vg-mime-oathbreak-confirm"), () =>
        {
            if (TerminatingOrDeleted(ent) || ent.Comp.VowBroken)
                return;

            _mime.BreakVow(ent, ent.Comp);
            // vg13 has no taking it back: SS14's retake alert never comes.
            ent.Comp.VowRepentTime = _timing.CurTime + TimeSpan.FromDays(36500);
            _alerts.ClearAlert(ent.Owner, ent.Comp.VowBrokenAlert);
            _actions.RemoveAction(ent.Owner, action);
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} has broken their oath of silence");
            _popup.PopupEntity(Loc.GetString("vg-mime-oathbreak-done"), ent, ent, PopupType.Medium);
        }, () => { });
    }

    private string Name(EntityUid uid) => MetaData(uid).EntityName;
}

/// <summary>vg13 /obj/abstract/screen/alert/name_pick on a mob: its role, and when it goes.</summary>
[RegisterComponent]
public sealed partial class VgNamePickComponent : Component
{
    [ViewVariables]
    public string Role = string.Empty;

    [ViewVariables]
    public TimeSpan Expires;
}
