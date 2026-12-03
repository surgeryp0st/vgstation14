using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Overlays;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's medical HUD records (human examine.dm, human.dm Topic "medical"/"medicalsanity"): someone wearing a medical
///     HUD sees a crewmember's physical and mental status on examine, and can set them.
/// </summary>
public sealed class VgMedicalRecordSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    /// <summary>
    ///     vg13's choices for p_stat.
    /// </summary>
    public static readonly string[] PhysicalStatuses = { "*SSD*", "*Deceased*", "Physically Unfit", "Active", "Disabled" };

    /// <summary>
    ///     vg13's choices for m_stat.
    /// </summary>
    public static readonly string[] MentalStatuses = { "*Insane*", "*Unstable*", "*Watch*", "Stable" };

    private static readonly VerbCategory PhysicalCategory = new("vg-medical-record-verb-physical", null);
    private static readonly VerbCategory MentalCategory = new("vg-medical-record-verb-mental", null);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<VgMedicalRecordComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        // vg13 data_core.manifest(): crew get records.
        if (ev.JobId != null)
            EnsureComp<VgMedicalRecordComponent>(ev.Mob);
    }

    /// <summary>
    ///     vg13 hasHUD(HUD_MEDICAL): health scanner glasses or a helmet HUD.
    /// </summary>
    public bool WearsMedicalHud(EntityUid examiner)
    {
        if (HasComp<ShowHealthBarsComponent>(examiner) || HasComp<ShowHealthIconsComponent>(examiner))
            return true;

        foreach (var slot in new[] { "eyes", "head", "mask" })
        {
            if (_inventory.TryGetSlotEntity(examiner, slot, out var item) &&
                (HasComp<ShowHealthBarsComponent>(item) || HasComp<ShowHealthIconsComponent>(item)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     vg13 examine with a medical HUD: "Medical Data" and the statuses, or just "None" with no record.
    /// </summary>
    public void Examine(EntityUid target, ref ExaminedEvent args)
    {
        if (!WearsMedicalHud(args.Examiner))
            return;

        var physical = "None";
        var mental = "None";
        if (TryComp<VgMedicalRecordComponent>(target, out var record))
        {
            args.PushMarkup(Chat.VgChatFormat.Wrap("vg-examine-medical-data"));
            physical = record.Physical;
            mental = record.Mental;
        }

        args.PushMarkup(Chat.VgChatFormat.Wrap("vg-examine-medical-status",
            ("physical", FormattedMessage.EscapeText(physical)), ("mental", FormattedMessage.EscapeText(mental))));

        if (!string.IsNullOrWhiteSpace(record?.Notes))
        {
            args.PushMarkup(Chat.VgChatFormat.Wrap("vg-examine-medical-notes",
                ("notes", FormattedMessage.EscapeText(record.Notes))));
        }
    }

    private void OnGetVerbs(Entity<VgMedicalRecordComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User == ent.Owner || !WearsMedicalHud(args.User))
            return;

        foreach (var status in PhysicalStatuses)
        {
            var value = status;
            args.Verbs.Add(new Verb
            {
                Text = value,
                Category = PhysicalCategory,
                Disabled = ent.Comp.Physical == value,
                Act = () => SetStatus(ent, value, ent.Comp.Mental),
            });
        }

        foreach (var status in MentalStatuses)
        {
            var value = status;
            args.Verbs.Add(new Verb
            {
                Text = value,
                Category = MentalCategory,
                Disabled = ent.Comp.Mental == value,
                Act = () => SetStatus(ent, ent.Comp.Physical, value),
            });
        }
    }

    /// <summary>
    ///     vg13 med_record, from character setup.
    /// </summary>
    public void SetNotes(Entity<VgMedicalRecordComponent> ent, string notes)
    {
        ent.Comp.Notes = notes;
        Dirty(ent);
    }

    public void SetStatus(Entity<VgMedicalRecordComponent> ent, string physical, string mental)
    {
        ent.Comp.Physical = physical;
        ent.Comp.Mental = mental;
        Dirty(ent);
    }
}
