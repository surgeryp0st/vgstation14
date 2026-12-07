using Content.Shared._VG.Vending;

namespace Content.Server._VG.PDA;

/// <summary>
///     vg13 /obj/machinery/computer/pda_terminal (pda_terminal.dm): put a PDA in it and buy applications for it, or
///     buy a new PDA. Payments go through the card's virtual wallet and bank account to the vendor account, as a
///     vending machine's do. See <see cref="VgPdaTerminalSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgPdaTerminalComponent : Component
{
    /// <summary>The item slot the PDA sits in.</summary>
    [DataField]
    public string Slot = "pda";

    /// <summary>vg13 machine_id: "[station] PDA Terminal #0001", on the transaction logs.</summary>
    public string MachineId = string.Empty;

    /// <summary>What a PIN or wallet question is about: an application's id, or <see cref="VgPdaTerminalSystem.NewPda"/>.</summary>
    public string? Pending;

    public EntityUid? PendingCard;

    public VgVendPrompt Prompt;
}

/// <summary>Something that rings the PDAs whose Ringer application listens on its frequency (vg13 deskbell.dm ring()).</summary>
[RegisterComponent]
public sealed partial class VgDeskBellComponent : Component
{
    [DataField]
    public int Frequency = 1457;

    public TimeSpan LastRing;
}
