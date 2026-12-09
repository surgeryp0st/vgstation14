using System.Numerics;
using Content.Client.Alerts;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Status;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     vg13's status indicators down the right of the screen, in place of SS14's alert column: the internals button
///     (ui_internal), the health doll with its damaged limbs (ui_health, handle_regular_hud_updates()), and up to five
///     screen alerts above them (ui_alert1-5, screen_alarms.dm). The alerts are SS14's, drawn as vg13's; clicking one
///     does what SS14's does (unbuckle, stop drop and roll, internals).
/// </summary>
public sealed class VgStatusHudUIController : UIController
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;
    [UISystemDependency] private readonly ClientAlertsSystem? _alerts = default;
    [UISystemDependency] private readonly MobStateSystem? _mobState = default;
    [UISystemDependency] private readonly DamageableSystem? _damageable = default;

    private static readonly ResPath AlarmsRsi = new("/Textures/_VG/mob/screen_alarms.rsi");
    private static readonly ResPath OrganRsi = new("/Textures/_VG/mob/organdmg.rsi");
    private static readonly ResPath Screen1Rsi = new("/Textures/_VG/mob/screen1.rsi");

    private static readonly ProtoId<AlertPrototype> InternalsAlert = "Internals";

    /// <summary>vg13 screen_alarms_locs: ui_alert1 to ui_alert5, top down.</summary>
    private static readonly string[] AlertLocs =
    {
        "EAST-1:28,CENTER+4.5:27",
        "EAST-1:28,CENTER+3.5:25",
        "EAST-1:28,CENTER+2.5:23",
        "EAST-1:28,CENTER+1.5:21",
        "EAST-1:28,CENTER+0.5:19",
    };

    /// <summary>SS14 alerts vg13 has no alert for: shown elsewhere on the vg HUD, or not at all.</summary>
    private static readonly HashSet<string> Hidden = new()
    {
        "Internals", "HumanHealth", "HumanCrit", "HumanDead", "Walking", "Pulled", "Pulling", "Knockdown", "Stamina",
        "Thirsty", "Parched", "Bleed", "Handcuffed", "Ensnared", "Stun", "VowOfSilence", "VowBroken",
    };

    /// <summary>
    ///     vg13 organ_damage_overlays: the limbs drawn on the health doll, by vg limb id. vg13's own mistakes are kept:
    ///     its l_arm_mid draws l_hand_mid, and organdmg.dmi's r_arm_min is misnamed, so it draws nothing.
    /// </summary>
    private static readonly string[] DollLimbs =
    {
        "l_hand", "r_hand", "l_arm", "r_arm", "l_leg", "r_leg", "r_foot", "l_foot", "chest", "head", "groin",
    };

    private VgHudLayout? _layout;
    private VgScreenButton? _internals;
    private VgScreenButton? _health;
    private readonly List<VgActionButton> _alertButtons = new();
    private AlertsUI? _ss14Alerts;

    /// <summary>vg13 mob.alerts: in the order they were thrown.</summary>
    private readonly List<ProtoId<AlertPrototype>> _order = new();

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_sprite == null)
            return;
        var layout = UIManager.GetUIController<VgHudUIController>().Layout;
        if (layout != _layout)
        {
            Detach();
            if (layout == null)
                return;
            Attach(layout);
        }
        if (_layout == null)
            return;

        var player = _player.LocalEntity;
        UpdateInternals(player);
        UpdateHealth(player);
        UpdateAlerts(player);
    }

    private void Attach(VgHudLayout layout)
    {
        _layout = layout;

        _internals = new VgScreenButton { ToolTip = Loc.GetString("vg-hud-internals") };
        _internals.OnClicked += _ =>
        {
            if (HasAlert(InternalsAlert))
                _alerts?.AlertClicked(InternalsAlert);
        };
        layout.Place(_internals, "EAST-1:28,CENTER-0.5:17", Vector2.One);

        _health = new VgScreenButton { ToolTip = Loc.GetString("vg-hud-health") };
        layout.Place(_health, "EAST-1:28,CENTER-1.5:15", Vector2.One);

        for (var i = 0; i < AlertLocs.Length; i++)
        {
            var button = new VgActionButton { Visible = false };
            var index = i;
            button.OnPressed += () => ClickAlert(index);
            layout.Place(button, AlertLocs[i], Vector2.One);
            _alertButtons.Add(button);
        }

        // SS14's own column goes while vg13's is up.
        _ss14Alerts = UIManager.ActiveScreen?.GetWidget<AlertsUI>();
        if (_ss14Alerts != null)
            _ss14Alerts.Visible = false;
    }

    private void Detach()
    {
        _internals?.Orphan();
        _health?.Orphan();
        foreach (var button in _alertButtons)
        {
            button.Orphan();
        }
        _alertButtons.Clear();
        _internals = _health = null;
        _layout = null;
        _order.Clear();
        if (_ss14Alerts != null)
            _ss14Alerts.Visible = true;
        _ss14Alerts = null;
    }

    private Texture Icon(ResPath rsi, string state)
    {
        return _sprite!.Frame0(new SpriteSpecifier.Rsi(rsi, state));
    }

    private bool HasAlert(ProtoId<AlertPrototype> alert)
    {
        if (_alerts?.ActiveAlerts is not { } active)
            return false;
        foreach (var state in active.Values)
        {
            if (state.Type == alert)
                return true;
        }
        return false;
    }

    private short? Severity(ProtoId<AlertPrototype> alert)
    {
        if (_alerts?.ActiveAlerts is not { } active)
            return null;
        foreach (var state in active.Values)
        {
            if (state.Type == alert)
                return state.Severity ?? 0;
        }
        return null;
    }

    /// <summary>vg13 update_internals(): "internal-[gas]-[on]".</summary>
    private void UpdateInternals(EntityUid? player)
    {
        if (_internals == null)
            return;
        if (!EntityManager.HasComponent<InternalsComponent>(player))
        {
            _internals.Shown = false;
            return;
        }

        // SS14's internals alert: severity 2 is off, 1 on, 0 on with the tank running low.
        var on = Severity(InternalsAlert) is 0 or 1;
        _internals.Shown = true;
        _internals.Layers = new[] { Icon(Screen1Rsi, $"internal-{BreathGas(player)}-{(on ? 1 : 0)}") };
    }

    private string BreathGas(EntityUid? player)
    {
        return EntityManager.GetComponentOrNull<VgBreathingComponent>(player)?.BreathGas switch
        {
            Gas.Nitrogen => "nitro",
            Gas.Plasma => "plasma",
            _ => "oxy",
        };
    }

    /// <summary>vg13 handle_regular_hud_updates(): the health doll.</summary>
    private void UpdateHealth(EntityUid? player)
    {
        if (_health == null)
            return;
        if (player is not { } uid || !EntityManager.TryGetComponent<DamageableComponent>(uid, out var damageable) ||
            !EntityManager.HasComponent<MobStateComponent>(uid))
        {
            _health.Shown = false;
            return;
        }

        _health.Shown = true;
        if (_mobState?.IsDead(uid) == true)
        {
            _health.Layers = new[] { Icon(VgHudUIController.ScreenRsi, "health7") };
            return;
        }

        var status = EntityManager.GetComponentOrNull<VgStatusComponent>(uid);
        if (status is { PainNumb: > 0 })
        {
            _health.Layers = new[] { Icon(VgHudUIController.ScreenRsi, "health_numb") };
            return;
        }

        var layers = new List<Texture?>();
        var health = 100 - (_damageable?.GetTotalDamage((uid, damageable)).Float() ?? 0) - (status?.Halloss ?? 0);
        var state = health switch
        {
            >= 105 => "health0",
            >= 104 => "health104",
            >= 100 => "health0",
            >= 80 => "health1",
            >= 60 => "health2",
            >= 40 => "health3",
            >= 20 => "health4",
            >= 0 => "health5",
            _ => "health6",
        };
        layers.Add(Icon(VgHudUIController.ScreenRsi, state));

        if (EntityManager.TryGetComponent<VgBodyComponent>(uid, out var body))
        {
            foreach (var id in DollLimbs)
            {
                if (!body.Limbs.TryGetValue(id, out var limb))
                    continue;

                string? overlay;
                if (!limb.IsExisting)
                {
                    overlay = $"{id}_gone";
                }
                else
                {
                    var damage = limb.BruteDamage + limb.BurnDamage;
                    overlay = damage switch
                    {
                        >= 30 => $"{id}_max",
                        >= 15 => $"{id}_mid",
                        >= 5 => $"{id}_min",
                        _ => null,
                    };
                    if (overlay == "l_arm_mid")
                        overlay = "l_hand_mid";
                }

                if (overlay != null && overlay != "r_arm_min")
                    layers.Add(Icon(OrganRsi, overlay));
            }
        }

        _health.Layers = layers.ToArray();
    }

    private void UpdateAlerts(EntityUid? player)
    {
        var shown = new List<(ProtoId<AlertPrototype> Type, short? Severity)>();
        if (_alerts?.ActiveAlerts is { } active)
        {
            foreach (var state in active.Values)
            {
                if (!Hidden.Contains(state.Type))
                    shown.Add((state.Type, state.Severity));
            }
        }

        // vg13 i_slep: asleep.
        if (EntityManager.HasComponent<SleepingComponent>(player))
            shown.Add(("VgAsleep", null));

        // Keep vg13's order: the oldest first, new ones after.
        _order.RemoveAll(type => !shown.Exists(s => s.Type == type));
        foreach (var (type, _) in shown)
        {
            if (!_order.Contains(type))
                _order.Add(type);
        }

        // vg13 reorganize_alerts(): five places; any more wait their turn.
        for (var i = 0; i < _alertButtons.Count; i++)
        {
            var button = _alertButtons[i];
            if (i >= _order.Count)
            {
                button.Visible = false;
                button.Icon.SetEntity(null);
                continue;
            }

            var type = _order[i];
            var severity = shown.Find(s => s.Type == type).Severity;
            button.Visible = true;
            DrawAlert(button, player, type, severity);
        }
    }

    private void DrawAlert(VgActionButton button, EntityUid? player, ProtoId<AlertPrototype> type, short? severity)
    {
        var sev = severity ?? 0;
        string? state = null;
        string? name = null;
        EntityUid? master = null;
        switch (type.Id)
        {
            case "LowOxygen":
            case "LowNitrogen":
                state = type.Id == "LowNitrogen" ? "carbon_nitro" : BreathGas(player) == "plasma" ? "carbon_plasma" : "carbon_oxy";
                name = "breath";
                break;
            case "Toxins":
                state = "carbon_tox";
                name = "tox";
                break;
            case "Fire":
                state = "carbon_burn2";
                name = "fire";
                break;
            case "Hot":
                state = $"carbon_temp{Math.Clamp((int) sev, 2, 4)}";
                name = "hot";
                break;
            case "Cold":
                state = $"carbon_temp-{Math.Clamp((int) sev, 2, 4)}";
                name = "cold";
                break;
            case "LowPressure":
                state = $"carbon_pressure-{Math.Clamp((int) sev, 1, 2)}";
                name = "low-pressure";
                break;
            case "HighPressure":
                state = $"carbon_pressure{Math.Clamp((int) sev, 1, 2)}";
                name = "high-pressure";
                break;
            case "Peckish":
                state = "nutrition3";
                name = "hungry";
                break;
            case "Starving":
                state = "nutrition4";
                name = "starving";
                break;
            case "Weightless":
                state = "weightless";
                break;
            case "VgNamePick":
                state = "text";
                break;
            case "VgAsleep":
                state = "asleep";
                name = "sleep";
                break;
            case "Buckled":
                // vg13 /obj/abstract/screen/alert/object/buckled: the template with what you're buckled to on it.
                master = EntityManager.GetComponentOrNull<BuckleComponent>(player)?.BuckledTo;
                name = "buckled";
                break;
        }

        if (name != null)
            button.ToolTip = $"{Loc.GetString($"vg-alert-{name}-name")}\n{Loc.GetString($"vg-alert-{name}-desc")}";
        else if (_proto.TryIndex(type, out var proto))
            button.ToolTip = $"{Loc.GetString(proto.Name)}\n{Loc.GetString(proto.Description)}";

        if (type.Id == "Buckled")
        {
            button.Background = Icon(VgHudUIController.ScreenRsi, "template");
            button.Overlay.Texture = null;
            button.Icon.SetEntity(master);
            return;
        }

        button.Icon.SetEntity(null);
        // vg13 emph: a flashy outline on alerts that want clicking.
        button.Overlay.Texture = type.Id == "VgNamePick" ? Icon(AlarmsRsi, "emph_outline") : null;
        if (state != null)
        {
            button.Background = Icon(AlarmsRsi, state);
        }
        else if (_proto.TryIndex(type, out var proto))
        {
            // An alert vg13 doesn't have: SS14's icon in vg13's place.
            button.Background = _sprite!.Frame0(proto.GetIcon(severity));
        }
    }

    private void ClickAlert(int index)
    {
        if (index >= _order.Count)
            return;
        var type = _order[index];
        if (type == "VgAsleep")
            return;
        _alerts?.AlertClicked(type);
    }
}
