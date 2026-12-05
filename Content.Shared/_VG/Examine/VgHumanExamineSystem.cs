using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Overlays;
using Content.Shared.Security.Components;
using Content.Shared.SSDIndicator;
using Robust.Shared.Network;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.HealthExaminable;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;

namespace Content.Shared._VG.Examine;

/// <summary>
///     vg13's human examine() (code/modules/mob/living/carbon/human/examine.dm), the parts before and after the
///     injuries (which <see cref="SharedVgBodySystem"/> writes): what they wear and hold, cuffs, shaking, skin colour,
///     radiation blotches, being out cold or not breathing, hunger and weight, and the brain. Predicted.
/// </summary>
public sealed partial class VgHumanExamineSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;

    // vg13 JITTER_MEDIUM and JITTER_HIGH.
    private const float JitterMedium = 100;
    private const float JitterHigh = 300;

    // Worn slots in vg13's order, with the line each uses.
    private static readonly (string Slot, string Line)[] WornSlots =
    {
        ("jumpsuit", "vg-examine-wearing"),
        ("head", "vg-examine-wearing-head"),
        ("outerClothing", "vg-examine-wearing"),
        ("suitstorage", "vg-examine-suit-storage"),
        ("back", "vg-examine-back"),
    };

    private static readonly (string Slot, string Line)[] WornSlotsAfterHands =
    {
        ("gloves", "vg-examine-gloves"),
        ("belt", "vg-examine-belt"),
        ("shoes", "vg-examine-shoes"),
        ("mask", "vg-examine-mask"),
        ("eyes", "vg-examine-glasses"),
        ("ears", "vg-examine-ears"),
        ("id", "vg-examine-wearing"),
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HealthExaminableComponent, MapInitEvent>(OnHealthExaminableMapInit);
    }

    private void OnHealthExaminableMapInit(Entity<HealthExaminableComponent> ent, ref MapInitEvent args)
    {
        // vg13 describes injuries by wound (SharedVgBodySystem); SS14's damage description would say it twice.
        if (HasComp<VgBodyComponent>(ent))
            RemComp<HealthExaminableComponent>(ent);
    }

    /// <summary>
    ///     The lines before the injuries; called from <see cref="SharedVgBodySystem"/>'s examine.
    /// </summary>
    public void ExamineBeforeInjuries(Entity<VgBodyComponent> ent, ref ExaminedEvent args)
    {
        var target = Identity.Entity(ent, EntityManager);

        var obscured = Obscured(ent);

        using (args.PushGroup(nameof(VgHumanExamineSystem), 10))
        {
            foreach (var (slot, line) in WornSlots)
            {
                if (!obscured.Contains(slot))
                    Worn(ref args, ent, target, slot, line);
            }

            // vg13 bloody_hands: bare hands only, gloves show their own stain.
            if (!obscured.Contains("gloves") && !_inventory.TryGetSlotEntity(ent, "gloves", out _) &&
                TryComp<VgBloodStainedComponent>(ent, out var bloodyHands))
            {
                args.PushMarkup(VgChatFormat.Wrap("vg-examine-bloody-hands", ("target", target),
                    ("color", bloodyHands.Color.ToHexNoAlpha())));
            }

            if (TryComp<HandsComponent>(ent, out var hands))
            {
                foreach (var hand in _hands.EnumerateHands((ent, hands)))
                {
                    if (!_hands.TryGetHeldItem((ent, hands), hand, out var held) ||
                        !_hands.TryGetHand((ent, hands), hand, out var handInfo))
                        continue;

                    var handName = Loc.GetString(handInfo.Value.Location switch
                    {
                        HandLocation.Left => "vg-examine-hand-left",
                        HandLocation.Right => "vg-examine-hand-right",
                        _ => "vg-examine-hand-other",
                    });
                    Push(ref args, "vg-examine-holding", target, held.Value, ("hand", handName));
                }
            }

            foreach (var (slot, line) in WornSlotsAfterHands)
            {
                if (!obscured.Contains(slot))
                    Worn(ref args, ent, target, slot, line);
            }

            if (TryComp<CuffableComponent>(ent, out var cuffs) && cuffs.CuffedHandCount > 0)
                Push(ref args, "vg-examine-cuffed", target);

            var jitter = _status.Jitteriness(ent);
            if (jitter >= JitterHigh)
                Push(ref args, "vg-examine-jitter-high", target);
            else if (jitter >= JitterMedium)
                Push(ref args, "vg-examine-jitter-medium", target);
            else if (jitter > 0)
                Push(ref args, "vg-examine-jitter-low", target);

            var damage = _damageable.GetAllDamage(ent.Owner).DamageDict;
            if (damage.GetValueOrDefault("Oxygen") > 30)
                Push(ref args, "vg-examine-oxygen", target);
            if (damage.GetValueOrDefault("Toxin") > 30)
                Push(ref args, "vg-examine-toxin", target);

            if (TryComp<VgRadiationComponent>(ent, out var radiation) &&
                (radiation.Radiation > 30 || radiation.RadTick > 200) &&
                _species.Get(ent)?.RadAbsorb != true)
            {
                Push(ref args, "vg-examine-radiation", target);
            }

            // vg13 M_DWARF.
            if (TryComp<Content.Shared._VG.Genetics.VgDnaComponent>(ent, out var dna) &&
                dna.Mutations.Contains(Content.Shared._VG.Genetics.VgMutations.Dwarf))
            {
                Push(ref args, "vg-examine-dwarf", target);
            }

            if (_mobState.IsIncapacitated(ent) || _status.IsAsleep(ent))
            {
                Push(ref args, "vg-examine-unconscious", target);
                if ((_mobState.IsDead(ent) || _mobState.IsCritical(ent)) && args.IsInDetailsRange)
                    Push(ref args, "vg-examine-not-breathing", target);

                CheckPulse(ent, args.Examiner);
            }

            if (TryComp<VgNutritionComponent>(ent, out var nutrition))
            {
                if (nutrition.Nutrition < 100)
                    Push(ref args, "vg-examine-malnourished", target);
                else if (nutrition.Nutrition >= 500)
                    Push(ref args, "vg-examine-chubby", target);
            }

            // vg13 show_client_status_on_examine: nobody in there at all, or a player who has disconnected.
            if (!_mobState.IsDead(ent) && ent.Comp.Organs.ContainsKey(VgOrgans.Brain))
            {
                if (!TryComp<MindContainerComponent>(ent, out var mind) || !mind.HasMind)
                    Push(ref args, "vg-examine-catatonic", target);
                else if (TryComp<SSDIndicatorComponent>(ent, out var ssd) && ssd.IsSSD)
                    Push(ref args, "vg-examine-ssd", target);
            }
        }
    }

    /// <summary>
    ///     The lines after the injuries; called from <see cref="SharedVgBodySystem"/>'s examine.
    /// </summary>
    public void ExamineAfterInjuries(Entity<VgBodyComponent> ent, ref ExaminedEvent args)
    {
        var target = Identity.Entity(ent, EntityManager);

        using (args.PushGroup(nameof(VgHumanExamineSystem) + "Brain", -10))
        {
            if (ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting)
            {
                if (ent.Comp.BrainLoss >= 60)
                    Push(ref args, "vg-examine-brain-damage", target);

                if (args.IsInDetailsRange && !ent.Comp.Organs.ContainsKey(VgOrgans.Brain))
                    Push(ref args, "vg-examine-no-brain", target);
            }
        }

        // vg13's security HUD block. SS14 keeps the criminal status on the person (for the HUD icon), so it's read
        // from there.
        if (WearsSecurityHud(args.Examiner))
        {
            using (args.PushGroup(nameof(VgHumanExamineSystem) + "Records", -20))
            {
                var status = TryComp<CriminalRecordComponent>(ent, out var record)
                    ? record.StatusIcon.Id.Replace("SecurityIcon", "")
                    : "None";
                var statusName = Loc.TryGetString("vg-examine-criminal-status-" + status.ToLowerInvariant(), out var named)
                    ? named
                    : status;
                args.PushMarkup(VgChatFormat.Wrap("vg-examine-security-data"));
                args.PushMarkup(VgChatFormat.Wrap("vg-examine-criminal-status", ("status", Robust.Shared.Utility.FormattedMessage.EscapeText(statusName))));
            }
        }

        // vg13's medical HUD block.
        using (args.PushGroup(nameof(VgHumanExamineSystem) + "Medical", -21))
        {
            EntityManager.System<Content.Shared._VG.Medical.VgMedicalRecordSystem>().Examine(ent, ref args);
        }
    }

    /// <summary>
    ///     vg13 hasHUD(HUD_SECURITY): the examiner sees criminal records, through security glasses or a helmet HUD.
    /// </summary>
    private bool WearsSecurityHud(EntityUid examiner)
    {
        if (HasComp<ShowCriminalRecordIconsComponent>(examiner))
            return true;

        foreach (var slot in new[] { "eyes", "head", "mask" })
        {
            if (_inventory.TryGetSlotEntity(examiner, slot, out var item) && HasComp<ShowCriminalRecordIconsComponent>(item))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 check_obscured_slots(): what the suit and headgear hide. vg13 sets flags_inv by hand; it follows what
    ///     the clothing covers, so it's read from the vgClothing coverage (a full-body suit hides the jumpsuit, gloves
    ///     and shoes; a full helmet hides the mask, glasses and ears).
    /// </summary>
    private HashSet<string> Obscured(EntityUid uid)
    {
        var hidden = new HashSet<string>();
        if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && _clothing.Get(suit.Value) is { } suitProto)
        {
            var covers = suitProto.CoverageFlags;
            if ((covers & (VgBodyParts.FullTorso | VgBodyParts.Arms | VgBodyParts.Legs)) == (VgBodyParts.FullTorso | VgBodyParts.Arms | VgBodyParts.Legs))
                hidden.Add("jumpsuit");
            if ((covers & VgBodyParts.Hands) == VgBodyParts.Hands)
                hidden.Add("gloves");
            if ((covers & VgBodyParts.Feet) == VgBodyParts.Feet)
                hidden.Add("shoes");
        }

        if (_inventory.TryGetSlotEntity(uid, "head", out var head) && _clothing.Get(head.Value) is { } headProto)
        {
            var covers = headProto.CoverageFlags;
            if ((covers & VgBodyParts.Mouth) != 0)
                hidden.Add("mask");
            if ((covers & VgBodyParts.Eyes) != 0)
                hidden.Add("eyes");
            if ((covers & VgBodyParts.Ears) != 0)
                hidden.Add("ears");
        }

        return hidden;
    }

    /// <summary>
    ///     vg13: examining someone out cold from beside them checks their pulse, and 1.5 s later you know.
    /// </summary>
    private void CheckPulse(EntityUid patient, EntityUid user)
    {
        if (!_net.IsServer || user == patient || !HasComp<VgBodyComponent>(user) || _mobState.IsIncapacitated(user) ||
            !_interaction.InRangeUnobstructed(user, patient, 1.5f))
        {
            return;
        }

        var check = VgChatFormat.Wrap("vg-examine-pulse-check", ("user", Identity.Entity(user, EntityManager)),
            ("target", Identity.Entity(patient, EntityManager)));
        _popup.Visible(user, check, check, null, Content.Shared.Popups.PopupType.Small);

        Robust.Shared.Timing.Timer.Spawn(1500, () =>
        {
            if (TerminatingOrDeleted(patient) || TerminatingOrDeleted(user) || _mobState.IsIncapacitated(user) ||
                !_interaction.InRangeUnobstructed(user, patient, 1.5f))
            {
                return;
            }

            var target = Identity.Entity(patient, EntityManager);
            var key = !_mobState.IsDead(patient) ? "vg-examine-pulse"
                : TryComp<MindContainerComponent>(patient, out var mind) && mind.HasMind ? "vg-examine-no-pulse"
                : "vg-examine-no-pulse-soulless";
            _popup.Self(user, VgChatFormat.Wrap(key, ("target", target)), null, Content.Shared.Popups.PopupType.Small);
        });
    }

    private void Worn(ref ExaminedEvent args, EntityUid uid, EntityUid target, string slot, string line)
    {
        if (!_inventory.TryGetSlotEntity(uid, slot, out var item))
            return;

        var extra = ("suit", (object) "");
        if (slot == "suitstorage" && _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit))
            extra = ("suit", Name(suit.Value));

        Push(ref args, line, target, item.Value, extra);
    }

    private void Push(ref ExaminedEvent args, string key, EntityUid target, EntityUid? item = null, (string, object)? extra = null)
    {
        var locArgs = new List<(string, object)> { ("target", target) };
        if (item is { } i)
        {
            // vg13 a_stained(): "a blood-stained jumpsuit!" in a warning.
            if (TryComp<VgBloodStainedComponent>(i, out var stain) && Loc.HasString(key + "-stained"))
            {
                key += "-stained";
                locArgs.Add(("stain", VgChatFormat.Wrap("vg-examine-stain", ("color", stain.Color.ToHexNoAlpha()))));
            }

            locArgs.Add(("item", i));
            // vg13 bicon() before the item and format_examine() after it.
            var net = GetNetEntity(i).Id;
            locArgs.Add(("icon", $"[vgicon=\"i\" entity={net}] "));
            locArgs.Add(("examine", $"[vgexamine=\"{Robust.Shared.Utility.FormattedMessage.EscapeStringParameter(Loc.GetString("vg-examine-link"))}\" entity={net}]"));
        }
        if (extra is { } e)
            locArgs.Add(e.Item2 is string s ? (e.Item1, Robust.Shared.Utility.FormattedMessage.EscapeText(s)) : e);

        args.PushMarkup(VgChatFormat.Wrap(key, locArgs.ToArray()));
    }
}
