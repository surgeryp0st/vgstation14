using Robust.Shared.Configuration;

namespace Content.Shared._VG.CCVar;

/// <summary>
///     vgstation14 CVars. Most mirror vgstation13's config/game_options.txt, with its shipped values as defaults.
///     Gameplay ones are replicated so clients can predict with the same values.
/// </summary>
[CVarDefs]
public sealed class VgCCVars
{
    /// <summary>
    ///     vg13 NO_LOBBY_MUSIC, inverted: its shipped config.txt never plays music in the lobby.
    /// </summary>
    /// <summary>
    ///     vg13 storage: what fits in bags, boxes and belts by vg13's item sizes, total size and slots, shown as vg13's
    ///     row of boxes. Off: SS14's grid storage and windows. Takes effect for storages created after it changes.
    /// </summary>
    public static readonly CVarDef<bool> Storage =
        CVarDef.Create("vg.storage", true, CVar.SERVER | CVar.REPLICATED);

    public static readonly CVarDef<bool> LobbyMusic =
        CVarDef.Create("vg.lobby_music", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 BONES_CAN_BREAK: limbs fracture after enough brute damage.
    /// </summary>
    public static readonly CVarDef<bool> BonesCanBreak =
        CVarDef.Create("vg.bones_can_break", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 LIMBS_CAN_BREAK: limbs can be severed or blown apart, and limb damage is capped at max damage.
    /// </summary>
    public static readonly CVarDef<bool> LimbsCanBreak =
        CVarDef.Create("vg.limbs_can_break", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 ORGAN_HEALTH_MULTIPLIER (as a fraction): scales how much damage limbs take before breaking or falling off.
    /// </summary>
    public static readonly CVarDef<float> OrganHealthMultiplier =
        CVarDef.Create("vg.organ_health_multiplier", 1f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 ORGAN_REGENERATION_MULTIPLIER (as a fraction): scales natural wound healing.
    /// </summary>
    public static readonly CVarDef<float> OrganRegenerationMultiplier =
        CVarDef.Create("vg.organ_regeneration_multiplier", 2f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 ZAS airflow_lightest_pressure: percent of an atmosphere two connected areas must differ by before air
    ///     blows anything (or makes SS14's space wind sound) between them.
    /// </summary>
    public static readonly CVarDef<float> AirflowLightestPressure =
        CVarDef.Create("vg.airflow_lightest_pressure", 20f, CVar.SERVER);

    /// <summary>
    ///     vg13 ZAS in place of SS14's tile-by-tile atmos (LINDA, Monstermos, excited groups, space wind): rooms are
    ///     zones with one mixture, sharing air through doors and breaches every 2 s. Off: SS14's atmos.
    /// </summary>
    public static readonly CVarDef<bool> Zas =
        CVarDef.Create("vg.zas", true, CVar.SERVERONLY);

    /// <summary>
    ///     vg13 ZAS CLOTH_CONTAMINATION: plasma in the air gets into the clothes of people not sealed against it.
    /// </summary>
    public static readonly CVarDef<bool> PlasmaClothContamination =
        CVarDef.Create("vg.plasma.cloth_contamination", true, CVar.SERVER);

    /// <summary>
    ///     vg13 ZAS CONTAMINATION_LOSS: toxin damage a Life() tick for each contaminated thing someone has on them.
    /// </summary>
    public static readonly CVarDef<float> PlasmaContaminationLoss =
        CVarDef.Create("vg.plasma.contamination_loss", 0.02f, CVar.SERVER);

    /// <summary>
    ///     vg13 ZAS EYE_BURNS: plasma in the air burns uncovered eyes.
    /// </summary>
    public static readonly CVarDef<bool> PlasmaEyeBurns =
        CVarDef.Create("vg.plasma.eye_burns", true, CVar.SERVER);

    /// <summary>
    ///     vg13 tile movement: mobs move a tile per step with vg13's delays and glide, and vg13's rules for what blocks
    ///     them. Off, they move as SS14 mobs do.
    /// </summary>
    public static readonly CVarDef<bool> TileMovement =
        CVarDef.Create("vg.tile_movement", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     The chat's look: goonchat's "dark" theme (the default) or its "light" one.
    /// </summary>
    public static readonly CVarDef<string> ChatTheme =
        CVarDef.Create("vg.chat_theme", "dark", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     goonchat's messageCombining: a line identical to the one before it stacks onto it with an x2, x3 badge.
    /// </summary>
    public static readonly CVarDef<bool> ChatCombine =
        CVarDef.Create("vg.chat_combine", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     The chat text's size in pixels; goonchat's message area is 14px Verdana.
    /// </summary>
    public static readonly CVarDef<int> ChatFontSize =
        CVarDef.Create("vg.chat_font_size", 14, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Floating speech text over heads (vg13's runechat): on by default, as decided for the chat overhaul.
    /// </summary>
    public static readonly CVarDef<bool> SpeechBubbles =
        CVarDef.Create("vg.speech_bubbles", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Popups shown to this player are also printed in chat, as vg13 prints its messages there.
    /// </summary>
    public static readonly CVarDef<bool> PopupsToChat =
        CVarDef.Create("vg.popups_to_chat", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     vg13's "Attack animations" preference: "item" (vg13's default: a see-through copy of what hit slides onto
    ///     the target), "person" (the attacker's sprite bumps towards the target) or "none".
    /// </summary>
    public static readonly CVarDef<string> AttackAnimation =
        CVarDef.Create("vg.attack_animation", "item", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Own-step prediction: the client draws its own mob's tile steps at once instead of a round trip later, and the
    ///     server still decides (a step it didn't make glides back). Only plain steps onto clear tiles are predicted;
    ///     bumps, pushes, swaps, pulls, space and vehicles wait for the server.
    /// </summary>
    public static readonly CVarDef<bool> StepPrediction =
        CVarDef.Create("vg.step_prediction", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     vg13's "Stumble" preference (off by default): starting to walk after standing still half a second, the second
    ///     step waits at least 3 deciseconds, so a tap moves exactly one tile on a laggy connection.
    /// </summary>
    public static readonly CVarDef<bool> Stumble =
        CVarDef.Create("vg.stumble", false, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);

    /// <summary>
    ///     A paint roller's stroke on a floor faces the part of the tile you click (its corner or nearest edge) instead of
    ///     vg13's rule (your facing on the tile, else the way from the tile to you). Off by default, as in vg13.
    /// </summary>
    public static readonly CVarDef<bool> PaintStrokeByClick =
        CVarDef.Create("vg.paint_stroke_by_click", false, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);

    /// <summary>
    ///     Whether SS14's floating popups show at all. Off by default: vg13 floats only speech (runechat), so popups
    ///     are only in chat (<see cref="PopupsToChat"/>).
    /// </summary>
    public static readonly CVarDef<bool> ShowPopups =
        CVarDef.Create("vg.show_popups", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     vg13 tile throws (a line tile by tile, landing on a tile, flying on in zero-g) and zero-g drift of loose
    ///     objects. Off: SS14's physics throwing, which still hits with vg13's hitby() (catching, pies, doors). Off by default
    ///     since 2026-12-08 (the user: physics throws, as in SS14, capped by <see cref="MaxPhysicsSpeed"/> so nothing goes
    ///     through walls).
    /// </summary>
    public static readonly CVarDef<bool> TileThrows =
        CVarDef.Create("vg.tile_throws", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     The fastest anything loose (thrown, blown by airflow or an explosion) moves under SS14's physics, in tiles a
    ///     second, so it can't skip past a wall or a window between two ticks. Shot projectiles are exempt. Measured at 60
    ///     ticks a second: full walls, windows and grilles hold at 90; a thin directional window lets a crowbar through at
    ///     40. 30 is above SS14's 20 for high-speed impact damage.
    /// </summary>
    public static readonly CVarDef<float> MaxPhysicsSpeed =
        CVarDef.Create("vg.max_physics_speed", 30f, CVar.SERVER);

    /// <summary>
    ///     Which version of vg's network timing (VgNetTimingSystem) this client has had applied, so a config saved with
    ///     SS14's values is moved over once and the player's own changes after that stay.
    /// </summary>
    public static readonly CVarDef<int> NetTimingVersion =
        CVarDef.Create("vg.net_timing_version", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     vg13 ENABLE_WAGES: payroll runs every <see cref="WageInterval"/>, paid from the station account.
    /// </summary>
    public static readonly CVarDef<bool> WagesEnabled =
        CVarDef.Create("vg.economy.wages", true, CVar.SERVERONLY);

    /// <summary>
    ///     Seconds between paydays (vg13's WageLoop: 15 minutes).
    /// </summary>
    public static readonly CVarDef<float> WageInterval =
        CVarDef.Create("vg.economy.wage_interval", 900f, CVar.SERVERONLY);

    /// <summary>
    ///     Whether implants you can set off also get a button on the hotbar, besides their emote (vg13 has only the
    ///     emote).
    /// </summary>
    public static readonly CVarDef<bool> ImplantButtons =
        CVarDef.Create("vg.implant_buttons", true, CVar.SERVER | CVar.ARCHIVE);

    /// <summary>
    ///     BYOND's view: from the tile you're on, each tile is seen or black, walls seen and nothing behind them,
    ///     instead of SS14's soft field-of-view shadows. Off for now (the user, 2026-12-03): SS14's plays better with
    ///     SS14's lighting.
    /// </summary>
    public static readonly CVarDef<bool> ByondView =
        CVarDef.Create("vg.byond_view", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13's lighting on SS14's lighting engine: every light falls off in vg13's straight line and the light on a
    ///     spot is capped at fully lit, so lit rooms show their sprites as drawn (the user, 2026-12-07).
    /// </summary>
    public static readonly CVarDef<bool> ByondLighting =
        CVarDef.Create("vg.byond_lighting", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     vg13 ROUNDSTART_LIGHTS_ON (set in config-example): desk lamps are lit when the round starts.
    /// </summary>
    public static readonly CVarDef<bool> RoundstartLightsOn =
        CVarDef.Create("vg.roundstart_lights_on", true, CVar.SERVERONLY);

    /// <summary>
    ///     vg13 map.broken_lights: a light fixture that spawns with a bulb breaks it 2% of the time (5% for small ones).
    /// </summary>
    public static readonly CVarDef<bool> BrokenLights =
        CVarDef.Create("vg.broken_lights", true, CVar.SERVERONLY);

    /// <summary>
    ///     vg13 world.view (15x15): how many tiles out BYOND's view reaches (more while zoomed out, as vg13's scopes
    ///     widen it). 0 for as far as the screen goes.
    /// </summary>
    public static readonly CVarDef<int> ViewRange =
        CVarDef.Create("vg.view_range", 7, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Development: with the lobby off, everyone joining is given this job (if the station has it open), e.g.
    ///     "Captain" for an all-access ID. Empty for the normal pick from the character's job priorities.
    /// </summary>
    public static readonly CVarDef<string> DevJoinJob =
        CVarDef.Create("vg.dev_join_job", "", CVar.SERVERONLY);

    /// <summary>
    ///     Development: with the lobby off, everyone joins as this species with its default look (a bald human for
    ///     "Human"), whatever their profile or ic.random_characters says. Empty for the normal character.
    /// </summary>
    public static readonly CVarDef<string> DevJoinSpecies =
        CVarDef.Create("vg.dev_join_species", "", CVar.SERVERONLY);

    /// <summary>
    ///     vg13 JOBS_HAVE_MINIMAL_ACCESS: jobs get their minimal access list, for where each department is staffed.
    ///     Off: the wide lists, for low population.
    /// </summary>
    public static readonly CVarDef<bool> JobsMinimalAccess =
        CVarDef.Create("vg.jobs_minimal_access", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Seconds between power network updates (vg13's power controller ticks every 2 s). SS14 solved every network
    ///     every tick, a third of Box's server time; batteries and loads still integrate the whole interval. 0 for
    ///     every tick.
    /// </summary>
    public static readonly CVarDef<float> PowerInterval =
        CVarDef.Create("vg.power_interval", 0.25f, CVar.SERVERONLY);
}
