// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.GameTicking.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Silicons;

/// <summary>
/// vg13 /datum/event/ionstorm: no announcement, one ion law (<see cref="VgIonLawSystem.IonStorm"/>), every station bot
/// rolling to be emagged every event tick while it lasts, then half the time an alert to command 500-800 s later.
/// </summary>
public sealed partial class VgIonStormRuleSystem : StationEventSystem<VgIonStormRuleComponent>
{
    [Dependency] private VgIonLawSystem _ionLaw = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> BotTag = "Bot";

    protected override void Started(Entity<VgIonStormRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        var comp = ent.Comp1;

        if (Station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
            comp.Station = station.Value.Owner;

        var law = _ionLaw.IonStorm(comp.Station);
        AdminLogManager.Add(Shared.Database.LogType.EventStarted, Shared.Database.LogImpact.High, $"vg13 ion storm law: {law}");

        var now = Timing.CurTime;
        comp.StormEnd = now + TimeSpan.FromSeconds(RobustRandom.NextDouble(comp.MinDuration.TotalSeconds, comp.MaxDuration.TotalSeconds));
        comp.NextTick = now + comp.TickInterval;
        comp.AlertTime = comp.StormEnd + TimeSpan.FromSeconds(RobustRandom.NextDouble(comp.MinAlertDelay.TotalSeconds, comp.MaxAlertDelay.TotalSeconds));
        comp.Alert = RobustRandom.Prob(comp.AlertChance);
    }

    protected override void ActiveTick(EntityUid uid, VgIonStormRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);
        var now = Timing.CurTime;

        if (now < comp.StormEnd)
        {
            if (now < comp.NextTick)
                return;
            comp.NextTick += comp.TickInterval;
            EmagBots(comp);
            return;
        }

        if (now < comp.AlertTime)
            return;

        if (comp.Alert)
        {
            var message = Loc.GetString("vg-ion-alert-large");
            var sender = Loc.GetString("vg-ion-alert-sender");
            if (comp.Station is { } station && Exists(station))
                ChatSystem.DispatchStationAnnouncement(station, message, sender, announcementSound: comp.AlertSound);
            else
                ChatSystem.DispatchGlobalAnnouncement(message, sender, announcementSound: comp.AlertSound);
        }

        GameTicker.EndGameRule((uid, gameRule));
    }

    /// <summary>vg13 ionstorm tick(): each bot, prob(botEmagChance), emag_act().</summary>
    private void EmagBots(VgIonStormRuleComponent comp)
    {
        var query = EntityQueryEnumerator<TagComponent, TransformComponent>();
        while (query.MoveNext(out var bot, out var tags, out var xform))
        {
            // vg13 /obj/machinery/bot: simple bots, not law-bound silicons.
            if (!_tag.HasTag(tags, BotTag) || HasComp<SiliconLawBoundComponent>(bot) || _emag.CheckFlag(bot, EmagType.Interaction))
                continue;
            if (comp.Station != null && CompOrNull<StationMemberComponent>(xform.GridUid)?.Station != comp.Station)
                continue;
            if (!RobustRandom.Prob(comp.BotEmagChance))
                continue;

            EmagBot(bot);
        }
    }

    /// <summary>An emag with no one holding it (EmagSystem.TryEmagEffect without the user, charges or popups).</summary>
    public void EmagBot(EntityUid bot)
    {
        var ev = new GotEmaggedEvent(bot, EmagType.Interaction);
        RaiseLocalEvent(bot, ref ev);
        if (!ev.Handled)
            return;

        AdminLogManager.Add(Shared.Database.LogType.Emag, Shared.Database.LogImpact.Medium, $"{ToPrettyString(bot):target} was emagged by an ion storm");
        if (ev.Repeatable)
            return;

        var emagged = EnsureComp<EmaggedComponent>(bot);
        emagged.EmagType |= EmagType.Interaction;
        Dirty(bot, emagged);
    }
}
