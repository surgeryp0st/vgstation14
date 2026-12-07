namespace Content.Server._VG.PDA;

/// <summary>
///     vg13's PDA (code/game/objects/items/devices/PDA/): the owner, the installed applications and what each of them
///     keeps. It sits on SS14's PDA entities, which keep their ID, pen and pAI slots and their flashlight; the window
///     is vg13's (NanoUI <c>pda</c>). See <see cref="VgPdaSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgPdaComponent : Component
{
    /// <summary>vg13 owner: the name off the first ID swiped on it. Nothing works until there is one.</summary>
    [DataField]
    public string? Owner;

    [DataField]
    public string OwnJob = string.Empty;

    /// <summary>vg13 applications, by <see cref="VgPdaSystem.AppInfo"/> id, in menu order.</summary>
    [DataField]
    public List<string> Apps = new()
    {
        VgPdaSystem.Alarm, VgPdaSystem.Notekeeper, VgPdaSystem.Messenger, VgPdaSystem.Multimessage, VgPdaSystem.Events,
        VgPdaSystem.Manifest, VgPdaSystem.Balance, VgPdaSystem.AtmosScan, VgPdaSystem.Light,
    };

    /// <summary>vg13 current_app; null on the main menu.</summary>
    public string? CurrentApp;

    /// <summary>vg13 app.mode of the messenger: 0 the PDA list, 1 messages, 2 polls.</summary>
    public int MessengerMode;

    /// <summary>vg13 scanning_app: the cartridge scanner that is switched on; the PDA scans what it is used on.</summary>
    public string? ScanningApp;

    /// <summary>vg13 honkamt: honks left from the clown's virus.</summary>
    public int HonkAmount;

    /// <summary>vg13 hidden: not listed by other PDAs.</summary>
    [DataField]
    public bool Hidden;

    // Alarm
    public bool AlarmOn = true;
    public TimeSpan? AlarmTarget;
    public bool AlarmPending;
    public int AlarmLast;

    // Notekeeper
    public string Note = "Congratulations, your station has chosen the Thinktronic 5230 Personal Data Assistant!";

    // Messenger
    /// <summary>vg13 silent: no beep when a message comes in.</summary>
    [DataField]
    public bool Silent;

    /// <summary>vg13 toff: sending and receiving is off.</summary>
    [DataField]
    public bool ReceiverOff;

    [DataField]
    public string Ttone = "beep";

    public List<VgPdaMessage> Messages = new();
    public TimeSpan LastText;

    /// <summary>vg13 incoming_transactions: money sent while there was no ID in it, paid out when one goes in.</summary>
    public List<VgPdaTransfer> Incoming = new();

    /// <summary>vg13 polls: question -> option -> votes, on the PDA that asked.</summary>
    public Dictionary<string, Dictionary<string, int>> Polls = new();

    /// <summary>Who voted for what already.</summary>
    public Dictionary<string, HashSet<EntityUid>> PollVoters = new();

    // Department Messenger
    public bool SendPoll;

    // Ringer (bought)
    public bool RingerOn = true;
    public int RingerFrequency = 1457;

    /// <summary>vg13 spam_filter.function: 0 does nothing, 1 conceals the spam (it only reaches the log), 2 blocks it.</summary>
    public int SpamFilter = 1;

    /// <summary>The Station Holo-Map application's map is up for this mob.</summary>
    public EntityUid? MapWatcher;

    /// <summary>vg13 /datum/pda_app/spesspets (bought).</summary>
    public VgSpessPet Pet = new();

    // Minesweeper (bought)
    public VgMinesweeperGame Mines = new();

    /// <summary>vg13 ingame: the mines are laid.</summary>
    public bool MineIngame;
    public bool MineSettings;
    public TimeSpan? MineResetAt;
    public TimeSpan MineNextSecond;

    // Snake II (bought)
    public VgSnakeGame Snake = new();
    public bool SnakeIngame;
    public bool SnakePaused;
    public int SnakeLabyrinth;

    /// <summary>vg13 volume: 0 to 6.</summary>
    public int SnakeVolume = 6;

    /// <summary>The PDA's own best scores, by speed and maze.</summary>
    public int[,] SnakeScores = new int[10, 8];
    public TimeSpan SnakeNextTick;

    /// <summary>Which blink of vg13's game_over() it is on; 0 while playing.</summary>
    public int SnakeOverPhase;
    public EntityUid? SnakePlayer;

    // Current Events
    public string[] CurrentEvents = Array.Empty<string>();
    public string OnThisDay = string.Empty;
    public string Fact = string.Empty;
}

/// <summary>One line of vg13's tnote. A poll's question comes with its options to answer with.</summary>
public sealed record VgPdaMessage(bool Incoming, string Header, string Text, EntityUid? ReplyTo = null, List<string>? Options = null,
    int Image = 0, int ImageSize = 3);

public sealed record VgPdaTransfer(string Creditor, int Amount, string Terminal);
