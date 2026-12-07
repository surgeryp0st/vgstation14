using System.Linq;
using Content.Server._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared.Atmos;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server._VG.PDA;

// vg13 apps/general.dm: alarm, notekeeper, current events, crew manifest, balance check, atmospheric scan.
public sealed partial class VgPdaSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    /// <summary>vg13 get_dat(): what the open application shows.</summary>
    private void AppData(Entity<VgPdaComponent> ent, EntityUid user, Dictionary<string, object?> data)
    {
        var comp = ent.Comp;
        switch (comp.CurrentApp)
        {
            case Alarm:
                data["alarmOn"] = comp.AlarmOn;
                data["alarmTime"] = comp.AlarmTarget is { } target ? TimeString(target) : null;
                data["alarmLast"] = comp.AlarmLast;
                data["alarmDone"] = comp.AlarmTarget != null && !comp.AlarmPending;
                break;

            case Notekeeper:
                data["note"] = comp.Note;
                break;

            case Messenger:
                MessengerData(ent, user, data);
                break;

            case Multimessage:
                data["sendPoll"] = comp.SendPoll;
                data["departments"] = Departments;
                break;

            case Events:
                // vg13: Empire Date MM/DD/game_year.
                data["date"] = $"{DateTime.UtcNow.Month}/{DateTime.UtcNow.Day}/{VgEconomySystem.GameYear()}";
                data["events"] = comp.CurrentEvents;
                data["onThisDay"] = comp.OnThisDay;
                data["fact"] = comp.Fact;
                break;

            case Manifest:
                data["manifest"] = ManifestData(ent);
                break;

            case Balance:
                BalanceData(ent, data);
                break;

            case AtmosScan:
                AtmosData(user, data);
                break;

            case Ringer:
                data["ringerOn"] = comp.RingerOn;
                data["frequency"] = Content.Server._VG.Assemblies.VgSignalerSystem.FormatFrequency(comp.RingerFrequency);
                break;

            case SpamFilter:
                data["spamFilter"] = comp.SpamFilter;
                break;

            case Minesweeper:
                MinesweeperData(ent, data);
                break;

            case Snake:
                SnakeData(ent, data);
                break;

            case SpessPets:
                PetData(ent, data);
                break;

            default:
                CartridgeData(ent, user, data);
                break;
        }
    }

    /// <summary>vg13 /datum/pda_app/Topic() of the open application.</summary>
    private void AppAction(Entity<VgPdaComponent> ent, EntityUid user, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        switch (comp.CurrentApp)
        {
            case Alarm:
                switch (args.Action)
                {
                    case "toggleAlarm":
                        comp.AlarmOn = !comp.AlarmOn;
                        break;
                    case "setAlarm" when args.TryGetFloat("value", out var seconds):
                        if (SetAlarm(ent, (int) MathF.Round(seconds)))
                            _popup.PopupEntity(Loc.GetString("vg-pda-alarm-confirm", ("seconds", comp.AlarmLast)), ent, user);
                        break;
                    case "restartAlarm":
                        // vg13 restart_alarm(): only once it has gone off.
                        if (comp.AlarmOn && !comp.AlarmPending && comp.AlarmLast > 0 && SetAlarm(ent, comp.AlarmLast))
                            _popup.PopupEntity(Loc.GetString("vg-pda-alarm-confirm", ("seconds", comp.AlarmLast)), ent, user);
                        break;
                }
                break;

            case Notekeeper when args.Action == "note" && args.TryGetString("value", out var note):
                comp.Note = Truncate(note);
                _adminLog.Add(LogType.PdaInteract, LogImpact.Low, $"{ToPrettyString(user):user} changed the notes of {ToPrettyString(ent):pda} to: {comp.Note}");
                break;

            case Messenger:
                MessengerAction(ent, user, ref args);
                break;

            case Multimessage:
                MultimessageAction(ent, user, ref args);
                break;

            case Balance when args.Action == "printCurrency" && args.TryGetFloat("value", out var amount):
                PrintCurrency(ent, user, (int) MathF.Round(amount));
                break;

            case Ringer when args.Action == "toggleRinger":
                comp.RingerOn = !comp.RingerOn;
                break;

            case Ringer when args.Action == "freq" && args.TryGetInt("d", out var d):
                // vg13: 1201 to 1599.
                comp.RingerFrequency = Math.Clamp(comp.RingerFrequency + d, 1201, 1599);
                break;

            case SpamFilter when args.Action == "setFilter" && args.TryGetInt("filter", out var filter):
                comp.SpamFilter = Math.Clamp(filter, 0, 2);
                break;

            case Minesweeper:
                MinesweeperAction(ent, ref args);
                break;

            case Snake:
                SnakeAction(ent, user, ref args);
                break;

            case SpessPets:
                PetAction(ent, ref args);
                break;

            default:
                CartridgeAction(ent, user, ref args);
                break;
        }
    }

    /// <summary>vg13 worldtime2text(time): station time starts at 12:00.</summary>
    private string TimeString(TimeSpan at)
    {
        var time = at - _timing.CurTime + _ticker.RoundDuration() + TimeSpan.FromHours(12);
        return $"{(int) time.TotalHours % 24:D2}:{time.Minutes:D2}";
    }

    #region Alarm

    /// <summary>vg13 set_alarm().</summary>
    public bool SetAlarm(Entity<VgPdaComponent> ent, int seconds)
    {
        if (seconds <= 0)
            return false;
        ent.Comp.AlarmTarget = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        ent.Comp.AlarmLast = seconds;
        ent.Comp.AlarmPending = true;
        return true;
    }

    /// <summary>vg13 alarm(): the chime, and a line for whoever carries it.</summary>
    private void FireAlarm(Entity<VgPdaComponent> ent)
    {
        ent.Comp.AlarmPending = false;
        if (!ent.Comp.AlarmOn)
            return;
        _audio.PlayPvs(Chime, ent);
        Tell(Holder(ent), Loc.GetString("vg-pda-alarm-finished", ("seconds", ent.Comp.AlarmLast)));
        _nano.Update(ent);
    }

    #endregion

    #region Crew manifest

    private List<Dictionary<string, object?>> ManifestData(EntityUid pda)
    {
        var result = new List<Dictionary<string, object?>>();
        EntityUid? station = _station.GetOwningStation(pda);
        if (station == null && _station.GetStations() is { Count: > 0 } stations)
            station = stations[0];
        if (station == null || _manifest.GetCrewManifest(station.Value).entries is not { } entries)
            return result;
        foreach (var entry in entries.Entries)
        {
            result.Add(new() { ["name"] = entry.Name, ["rank"] = entry.JobTitle });
        }
        return result;
    }

    #endregion

    #region Virtual wallet and balance check

    private void BalanceData(EntityUid pda, Dictionary<string, object?> data)
    {
        data["hasId"] = false;
        if (IdOf(pda) is not { } id)
            return;

        data["hasId"] = true;
        data["date"] = $"{DateTime.UtcNow.Month}/{DateTime.UtcNow.Day}/{VgEconomySystem.GameYear()}";
        var wallet = _economy.GetWallet(id);
        data["walletOwner"] = wallet.OwnerName;
        data["wallet"] = wallet.Money;
        data["walletLog"] = LogData(wallet);

        // vg13 attempt_account_access(number, 0, 2, 0): the card's account, whatever its security level.
        var bank = _economy.GetCardAccount(id);
        data["hasBank"] = bank != null;
        if (bank == null)
            return;
        data["bankOwner"] = bank.OwnerName;
        data["bank"] = bank.Money;
        data["bankLog"] = LogData(bank);
    }

    /// <summary>Newest first, as vg13 lists them.</summary>
    private static List<Dictionary<string, object?>> LogData(VgMoneyAccount account)
    {
        return Enumerable.Reverse(account.Log)
            .Select(t => new Dictionary<string, object?>
            {
                ["time"] = t.Time,
                ["amount"] = t.Amount,
                ["purpose"] = t.Purpose,
                ["terminal"] = t.SourceTerminal,
            })
            .ToList();
    }

    /// <summary>vg13 printCurrency: money from the virtual wallet as cash, into a worn wallet or the hands.</summary>
    private void PrintCurrency(EntityUid pda, EntityUid user, int amount)
    {
        if (IdOf(pda) is not { } id)
            return;
        var wallet = _economy.GetWallet(id);
        if (amount <= 0 || wallet.Money <= 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-pda-invalid-value"), pda, user, PopupType.SmallCaution);
            return;
        }

        amount = Math.Min(amount, wallet.Money);
        if (amount > 10000)
        {
            _popup.PopupEntity(Loc.GetString("vg-pda-withdraw-limit"), pda, user);
            amount = 10000;
        }

        // vg13 withdraw_arbitrary_sum().
        var toWallet = _inventory.TryGetSlotEntity(user, "id", out var worn) && !HasComp<PdaComponent>(worn)
                                                                               && TryComp<StorageComponent>(worn, out var storage)
            ? (worn.Value, storage)
            : ((EntityUid, StorageComponent)?) null;
        foreach (var chip in _cash.DispenseCash(amount, Transform(user).Coordinates))
        {
            if (toWallet is not { } target || !_storage.Insert(target.Item1, chip, out _, user, target.Item2, playSound: false))
                _hands.PickupOrDrop(user, chip);
        }
        if (toWallet != null)
            _popup.PopupEntity(Loc.GetString("vg-pda-to-physical-wallet"), pda, user);

        wallet.Money -= amount;
        _audio.PlayPvs(Polaroid, pda);
        _economy.Log(wallet, "Currency printed", -amount, Name(pda), Name(user));
    }

    /// <summary>
    ///     vg13 /datum/transaction/New(): a PDA holding the ID of a bank account beeps when money moves on it.
    /// </summary>
    private void OnTransaction(ref VgTransactionLoggedEvent args)
    {
        var query = EntityQueryEnumerator<VgPdaComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Apps.Contains(Balance) || IdOf(uid) is not { } id || _economy.GetCardAccount(id) != args.Account)
                continue;
            Ring((uid, comp));
            Tell(Holder(uid), Loc.GetString("vg-pda-money-transfer", ("source", Esc(args.Terminal)), ("amount", args.Amount)));
        }
    }

    #endregion

    #region Atmospheric scan

    private void AtmosData(EntityUid user, Dictionary<string, object?> data)
    {
        var air = _atmos.GetContainingMixture(user, true);
        data["hasAir"] = air != null;
        if (air == null)
            return;

        var total = air.TotalMoles;
        data["pressure"] = MathF.Round(air.Pressure, 1);
        data["hasGas"] = total > 0;
        if (total > 0)
        {
            var o2 = air.GetMoles(Gas.Oxygen) / total;
            var n2 = air.GetMoles(Gas.Nitrogen) / total;
            var co2 = air.GetMoles(Gas.CarbonDioxide) / total;
            var plasma = air.GetMoles(Gas.Plasma) / total;
            var unknown = 1 - (o2 + n2 + co2 + plasma);
            data["n2"] = MathF.Round(n2 * 100);
            data["o2"] = MathF.Round(o2 * 100);
            data["co2"] = MathF.Round(co2 * 100);
            data["plasma"] = MathF.Round(plasma * 100);
            data["other"] = unknown > 0.01f ? MathF.Round(unknown * 100) : null;
        }
        data["temperature"] = MathF.Round(air.Temperature - Atmospherics.T0C);
    }

    #endregion
}
