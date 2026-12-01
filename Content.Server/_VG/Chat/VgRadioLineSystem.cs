using Content.Shared._VG.Chat;
using Content.Shared.Access.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Utility;

namespace Content.Server._VG.Chat;

/// <summary>
///     The parts of vg13's radio line SS14 doesn't have (code/game/objects/items/devices/radio/radio.dm,
///     code/game/procs/say.dm render_speech()): the speaker's job after the name and channel, and the icon of the radio
///     the message came through. Used from the <c>// VG</c> radio line in <c>RadioSystem</c>.
/// </summary>
public sealed partial class VgRadioLineSystem : EntitySystem
{
    [Dependency] private SharedIdCardSystem _idCard = default!;

    /// <summary>
    ///     vg13's job for a radio speaker: a human's ID card assignment ("No id" without one), "AI", "Cyborg",
    ///     "Unknown" for other mobs and "Machine" for objects, unless the speaker says otherwise
    ///     (<see cref="VgRadioJobComponent"/>).
    /// </summary>
    public string Job(EntityUid speaker)
    {
        if (TryComp<VgRadioJobComponent>(speaker, out var fixedJob))
            return Loc.GetString(fixedJob.Job);

        if (HasComp<HumanoidProfileComponent>(speaker))
        {
            if (!_idCard.TryFindIdCard(speaker, out var card))
                return Loc.GetString("vg-radio-job-no-id");

            var title = card.Comp.LocalizedJobTitle;
            return string.IsNullOrWhiteSpace(title) ? Loc.GetString("vg-radio-job-no-job") : title;
        }

        if (HasComp<StationAiHeldComponent>(speaker))
            return Loc.GetString("vg-radio-job-ai");

        if (HasComp<BorgChassisComponent>(speaker))
            return Loc.GetString("vg-radio-job-cyborg");

        return Loc.GetString(HasComp<MobStateComponent>(speaker) ? "vg-radio-job-unknown" : "vg-radio-job-machine");
    }

    /// <summary>
    ///     Markup for the radio's icon, drawn from its prototype so listeners far from it still see it; empty for a
    ///     radio without one.
    /// </summary>
    public string Icon(EntityUid radio)
    {
        if (MetaData(radio).EntityPrototype is not { } proto || !proto.Components.ContainsKey("Sprite"))
            return "";

        return $"[vgicon=\"i\" proto=\"{FormattedMessage.EscapeStringParameter(proto.ID)}\"] ";
    }
}
