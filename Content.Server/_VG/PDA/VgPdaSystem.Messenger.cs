using System.Linq;
using Content.Shared.GameTicking;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.PDA;
using Content.Shared.Database;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Content.Shared.Popups;
using Robust.Shared.Utility;

namespace Content.Server._VG.PDA;

// vg13 apps/messenger.dm: SpaceMessenger (messages, money transfers, polls) and the Department Messenger.
public sealed partial class VgPdaSystem
{
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>vg13 multimessage_department_list.</summary>
    public static readonly string[] Departments = { "Security", "Engineering", "Medical", "Research", "Cargo", "Service", "Everyone" };

    /// <summary>vg13 message_cooldown.</summary>
    private static readonly TimeSpan MessageCooldown = TimeSpan.FromSeconds(0.5);

    /// <summary>vg13 get_viewable_pdas(): PDAs with an owner whose messenger is on, by name.</summary>
    public List<Entity<VgPdaComponent>> ViewablePdas(EntityUid? except = null)
    {
        var result = new List<Entity<VgPdaComponent>>();
        var query = EntityQueryEnumerator<VgPdaComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (uid == except || comp.Hidden || comp.ReceiverOff || !comp.Apps.Contains(Messenger) || !HasOwner((uid, comp)))
                continue;
            result.Add((uid, comp));
        }
        result.Sort((a, b) => string.Compare(Name(a), Name(b), StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private void MessengerData(Entity<VgPdaComponent> ent, EntityUid user, Dictionary<string, object?> data)
    {
        var comp = ent.Comp;
        data["mode"] = comp.MessengerMode;
        data["silent"] = comp.Silent;
        data["toff"] = comp.ReceiverOff;
        data["ttone"] = comp.Ttone;
        data["hasPolls"] = comp.Polls.Count > 0;
        data["hasId"] = IdOf(ent) != null;

        switch (comp.MessengerMode)
        {
            case 0:
                // vg13: the cartridge's viruses, with their charges, and a link beside each PDA that takes them.
                var viruses = Viruses(ent);
                var charges = CartridgeOf(ent)?.Comp.Charges ?? 0;
                data["virusLines"] = viruses.Select(v => (object?) $"{charges} {AppInfo[v].Virus} left.").ToList();
                data["pdas"] = comp.ReceiverOff
                    ? new List<object?>()
                    : ViewablePdas(ent).Select(p => (object?) new Dictionary<string, object?>
                    {
                        ["id"] = GetNetEntity(p.Owner).Id,
                        ["name"] = Name(p),
                        ["viruses"] = viruses.Where(v => Accepts(p, v)).Select(v => (object?) new Dictionary<string, object?>
                        {
                            ["app"] = v,
                            ["name"] = AppInfo[v].Name,
                            ["icon"] = AppInfo[v].Icon,
                        }).ToList(),
                    }).ToList();
                break;

            case 1:
                foreach (var message in comp.Messages)
                {
                    _photo.Send(user, message.Image);
                }
                data["messages"] = comp.Messages.Select(m => (object?) new Dictionary<string, object?>
                {
                    ["image"] = m.Image > 0 ? _photo.SceneOf(m.Image).Id : null,
                    ["imageSize"] = m.ImageSize,
                    ["incoming"] = m.Incoming,
                    ["header"] = m.Header,
                    ["text"] = m.Text,
                    ["replyTo"] = m.ReplyTo is { } reply && !TerminatingOrDeleted(reply) ? GetNetEntity(reply).Id : null,
                    ["options"] = m.Options,
                }).ToList();
                break;

            case 2:
                data["polls"] = comp.Polls.Select(p => (object?) new Dictionary<string, object?>
                {
                    ["name"] = p.Key,
                    ["answers"] = p.Value.Select(a => (object?) new Dictionary<string, object?> { ["answer"] = a.Key, ["votes"] = a.Value }).ToList(),
                }).ToList();
                break;
        }
    }

    private void MessengerAction(Entity<VgPdaComponent> ent, EntityUid user, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        switch (args.Action)
        {
            case "mode" when args.TryGetInt("value", out var mode) && mode is 1 or 2:
                comp.MessengerMode = mode;
                break;

            case "toggleMessenger":
                comp.ReceiverOff = !comp.ReceiverOff;
                break;

            case "toggleRinger":
                comp.Silent = !comp.Silent;
                break;

            case "clear":
                comp.Messages.Clear();
                break;

            case "clearPolls":
                comp.Polls.Clear();
                comp.PollVoters.Clear();
                break;

            case "ringtone" when args.TryGetString("value", out var tone) && tone.Trim().Length > 0:
                SetRingtone(ent, user, tone.Trim());
                break;

            case "message" when TryGetPda(args, out var target) && args.TryGetString("value", out var text):
                args.TryGetString("poll", out var poll);
                SendMessage(ent, user, target, text, poll: poll);
                break;

            case "virus" when TryGetPda(args, out var target) && args.TryGetString("app", out var virus):
                SendVirus(ent, user, target, virus);
                break;

            case "transfer" when TryGetPda(args, out var target) && args.TryGetFloat("value", out var amount):
                TransferFunds(ent, user, target, (int) MathF.Round(amount));
                break;
        }
    }

    private bool TryGetPda(VgNanoActionEvent args, out Entity<VgPdaComponent> pda)
    {
        pda = default;
        if (!args.TryGetInt("target", out var id) || !TryGetEntity(new NetEntity(id), out var uid) || !TryComp<VgPdaComponent>(uid, out var comp))
            return false;
        pda = (uid.Value, comp);
        return true;
    }

    /// <summary>
    ///     vg13 "Ringtone": the new tone, unless it is the uplink's code (vg13's pda_change_ringtone event), which
    ///     unlocks it instead: "The PDA softly beeps." SS14's code is six notes, typed as the traitor is told it (A-B-C#-D-E-F).
    /// </summary>
    private void SetRingtone(Entity<VgPdaComponent> ent, EntityUid user, string tone)
    {
        if (TryComp<RingerUplinkComponent>(ent, out var uplink) && ParseNotes(tone) is { } notes
                                                                 && _ringer.TryToggleUplink((ent.Owner, uplink), notes, user))
        {
            _popup.PopupEntity(Loc.GetString("vg-pda-softly-beeps"), ent, user);
            ent.Comp.CurrentApp = null;
            if (uplink.Unlocked)
                OpenUplink(ent, user);
            return;
        }

        ent.Comp.Ttone = tone.Length > 20 ? tone[..20] : tone;
    }

    private static Note[]? ParseNotes(string text)
    {
        var notes = new List<Note>();
        foreach (var c in text.ToUpperInvariant())
        {
            if (c is >= 'A' and <= 'G')
                notes.Add(Enum.Parse<Note>(c.ToString()));
            else if (c == '#' && notes.Count > 0 && Enum.TryParse<Note>(notes[^1] + "sharp", out var sharp))
                notes[^1] = sharp;
            else if (c is not ('-' or ' ' or ','))
                return null;
        }
        return notes.Count == SharedRingerSystem.RingtoneLength ? notes.ToArray() : null;
    }

    /// <summary>Names and messages are the players' own: no markup from them in chat.</summary>
    private static string Esc(string text) => FormattedMessage.EscapeText(text);

    /// <summary>The beep and *tone* of a PDA that got something, unless its ringer is off.</summary>
    private void Ring(Entity<VgPdaComponent> pda)
    {
        if (pda.Comp.Silent)
            return;
        _audio.PlayPvs(TwoBeep, pda);
        _popup.PopupEntity($"*{pda.Comp.Ttone}*", Holder(pda) ?? pda.Owner);
    }

    /// <summary>
    ///     vg13 /datum/event/pda_spam: a message from nobody. The Spam Filter application blocks it (2), lets it into
    ///     the log without a ring or a chat line (1, what a new filter does), or does nothing (0).
    /// </summary>
    public void ReceiveSpam(Entity<VgPdaComponent> target, string sender, string message)
    {
        var filter = target.Comp.Apps.Contains(SpamFilter) ? target.Comp.SpamFilter : 0;
        if (filter == 2)
            return;

        target.Comp.Messages.Add(new VgPdaMessage(true, Loc.GetString("vg-pda-message-from", ("name", sender), ("job", "Unknown")), message));
        _nano.Update(target);
        if (filter != 0)
            return;
        Ring(target);
        Tell(Holder(target), Loc.GetString("vg-pda-message-received", ("name", Esc(sender)), ("job", "Unknown"), ("message", Esc(message))));
    }

    /// <summary>
    ///     vg13 create_message(). <paramref name="replyTo"/> and <paramref name="from"/> are the Department
    ///     Messenger's: the message comes from CAMO in the sender's name, and answers go to the sender.
    /// </summary>
    public bool SendMessage(Entity<VgPdaComponent> ent, EntityUid? user, Entity<VgPdaComponent> target, string text,
        string? poll = null, List<string>? options = null, bool multicast = false)
    {
        var comp = ent.Comp;
        if (!multicast)
        {
            if (_timing.CurTime - comp.LastText < MessageCooldown && comp.LastText != TimeSpan.Zero)
            {
                Tell(user, Loc.GetString("vg-pda-message-wait"));
                return false;
            }
            if (comp.ReceiverOff)
                return false;
        }

        text = Truncate(text.Trim());
        if (text.Length == 0 || target.Comp.ReceiverOff || !target.Comp.Apps.Contains(Messenger) || !HasOwner(ent) || !HasOwner(target))
            return false;

        var safe = FormattedMessage.EscapeText(text);
        var (image, imageSize) = MessagePhoto(ent);
        if (!multicast)
        {
            comp.LastText = _timing.CurTime;
            comp.Messages.Add(new VgPdaMessage(false, Loc.GetString("vg-pda-message-to", ("name", target.Comp.Owner!)), text, Image: image, ImageSize: imageSize));
        }

        var fromName = multicast ? "CAMO" : comp.Owner!;
        var fromJob = multicast ? comp.Owner! : comp.OwnJob;
        target.Comp.Messages.Add(new VgPdaMessage(true, Loc.GetString("vg-pda-message-from", ("name", fromName), ("job", fromJob)), text, ent.Owner, options, image, imageSize));

        // vg13: an answer to a poll counts on the PDA that asked, once for each PDA and option.
        if (poll != null && target.Comp.Polls.TryGetValue(poll, out var answers) && answers.ContainsKey(text))
        {
            var voters = target.Comp.PollVoters.GetOrNew($"{poll}\n{text}");
            if (!voters.Add(ent.Owner))
                return false;
            answers[text]++;
        }

        Ring(target);
        Tell(Holder(target), Loc.GetString("vg-pda-message-received", ("name", Esc(fromName)), ("job", Esc(fromJob)), ("message", safe)));
        if (!multicast)
            Tell(user, Loc.GetString("vg-pda-message-sent", ("pda", Esc(Name(target)))));
        if (user != null)
            _adminLog.Add(LogType.PdaInteract, LogImpact.Low, $"{ToPrettyString(user.Value):user} (PDA: {Name(ent)}) sent \"{text}\" to {Name(target)}");

        _appearance.SetData(target, VgPdaVisuals.Alert, true);
        _nano.Update(target);
        return true;
    }

    /// <summary>vg13 "transferFunds": money from this PDA's ID's virtual wallet to another PDA's.</summary>
    public void TransferFunds(Entity<VgPdaComponent> ent, EntityUid user, Entity<VgPdaComponent> target, int amount)
    {
        if (IdOf(ent) is not { } id || !HasOwner(ent) || !HasOwner(target))
            return;
        var wallet = _economy.GetWallet(id);
        if (amount <= 0 || wallet.Money <= 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-pda-invalid-value"), ent, user, PopupType.SmallCaution);
            return;
        }
        amount = Math.Min(amount, wallet.Money);

        if (!target.Comp.Apps.Contains(Messenger) || !target.Comp.Apps.Contains(Balance))
        {
            _popup.PopupEntity(Loc.GetString("vg-pda-transfer-canceled"), ent, user, PopupType.SmallCaution);
            return;
        }

        // vg13 receive_funds().
        Ring(target);
        var targetId = IdOf(target);
        Tell(Holder(target), Loc.GetString(targetId != null ? "vg-pda-transfer-received" : "vg-pda-transfer-received-no-id",
            ("name", Esc(ent.Comp.Owner!)), ("amount", amount)));
        target.Comp.Messages.Add(new VgPdaMessage(true, Loc.GetString("vg-pda-transfer-note", ("name", ent.Comp.Owner!), ("amount", amount)), string.Empty));
        if (targetId is { } card)
        {
            var theirs = _economy.GetWallet(card);
            theirs.Money += amount;
            _economy.Log(theirs, "Money transfer", amount, Name(ent), ent.Comp.Owner);
            _popup.PopupEntity(Loc.GetString("vg-pda-transfer-complete"), ent, user);
        }
        else
        {
            target.Comp.Incoming.Add(new VgPdaTransfer(ent.Comp.Owner!, amount, Name(ent)));
            _popup.PopupEntity(Loc.GetString("vg-pda-transfer-complete-no-id"), ent, user);
        }

        wallet.Money -= amount;
        _economy.Log(wallet, "Money transfer", -amount, Name(ent), target.Comp.Owner);
        _nano.Update(target);
    }

    /// <summary>vg13 receive_incoming_transactions(): what was sent while the PDA had no ID.</summary>
    private void ReceiveIncoming(Entity<VgPdaComponent> ent, EntityUid card)
    {
        Tell(Holder(ent), Loc.GetString("vg-pda-transactions-received"));
        var wallet = _economy.GetWallet(card);
        foreach (var transfer in ent.Comp.Incoming)
        {
            wallet.Money += transfer.Amount;
            _economy.Log(wallet, "Money transfer", transfer.Amount, transfer.Terminal, transfer.Creditor);
        }
        ent.Comp.Incoming.Clear();
    }

    /// <summary>vg13 /datum/pda_app/multimessage/Topic().</summary>
    private void MultimessageAction(Entity<VgPdaComponent> ent, EntityUid user, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        switch (args.Action)
        {
            case "togglePoll":
                comp.SendPoll = !comp.SendPoll;
                break;

            case "multicast" when args.TryGetString("target", out var department) && Departments.Contains(department)
                                  && args.TryGetString("value", out var text):
                text = Truncate(text.Trim());
                if (text.Length == 0 || comp.ReceiverOff || !comp.Apps.Contains(Messenger))
                    return;
                if (comp.LastText != TimeSpan.Zero && _timing.CurTime < comp.LastText + MessageCooldown)
                    return;
                comp.LastText = _timing.CurTime;

                // vg13: two to five options make a poll; a blank one cancels it.
                List<string>? options = null;
                if (comp.SendPoll)
                {
                    options = new List<string>();
                    for (var i = 1; i <= 5; i++)
                    {
                        if (args.TryGetString($"option{i}", out var option) && option.Trim().Length > 0)
                            options.Add(Truncate(option.Trim()));
                    }
                    if (options.Count < 2)
                        options = null;
                }
                if (options != null)
                    comp.Polls[text] = options.Distinct().ToDictionary(o => o, _ => 0);

                Multicast(ent, user, department, text, options);
                comp.Messages.Add(new VgPdaMessage(false, Loc.GetString("vg-pda-message-to", ("name", department)), text));
                break;
        }
    }

    /// <summary>vg13 pda_multicaster/multicast(): a copy to every PDA of the department.</summary>
    public void Multicast(Entity<VgPdaComponent> ent, EntityUid? user, string department, string text, List<string>? options = null)
    {
        foreach (var target in ViewablePdas(ent))
        {
            if (department != "Everyone" && TypeOf(target)?.Departments.Contains(department) != true)
                continue;
            SendMessage(ent, user, target, text, options: options, multicast: true);
        }
    }
}
