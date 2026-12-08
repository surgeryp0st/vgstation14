using Content.Shared._VG.Input;
using System.Numerics;
using Content.Client._VG.UserInterface.Hud;
using Content.Client.Gameplay;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Movement;
using Content.Shared.Input;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's combat controls at their screen_locs (hud/human.dm, screen_objects.dm) in <see cref="VgHudLayout"/>: the
///     intent and zone selectors, kick and bite, and the gun mode buttons, kept showing the local mob's settings.
///     Clicks are sent as predictive events.
/// </summary>
public sealed partial class VgCombatUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IInputManager _inputManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;
    [UISystemDependency] private readonly InputSystem? _input = default;

    private static readonly ResPath ZoneRsi = new("/Textures/_VG/mob/zone_sel.rsi");
    private static readonly ResPath GunRsi = new("/Textures/_VG/mob/screen_gun.rsi");
    private static readonly ResPath KickBiteRsi = new("/Textures/_VG/mob/screen_kickbite.rsi");

    private VgHudLayout? _layout;
    private readonly List<VgScreenButton> _buttons = new();
    private VgScreenButton? _intent;
    private VgScreenButton? _zone;
    private VgScreenButton? _kick;
    private VgScreenButton? _bite;
    private VgScreenButton? _rest;
    private VgScreenButton? _gunMode;
    private VgScreenButton? _gunItem;
    private VgScreenButton? _gunMove;
    private VgScreenButton? _gunRun;
    private VgScreenButton? _move;
    private VgScreenButton? _drop;
    private VgScreenButton? _throw;
    private VgScreenButton? _resist;
    private VgScreenButton? _pull;

    /// <summary>vg13 in_throw_mode: the next click throws what's in the active hand there.</summary>
    private bool ThrowMode => EntityManager.TryGetComponent<VgIntentComponent>(_player.LocalEntity, out var intent) && intent.ThrowMode;

    private VgIntent? _shownIntent;
    private string? _shownZone;

    public void OnStateEntered(GameplayState state)
    {
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.Use, new PointerInputCmdHandler(ThrowModeClick, outsidePrediction: true),
                typeof(Content.Shared.Interaction.SharedInteractionSystem))
            .Register<VgCombatUIController>();
    }

    public void OnStateExited(GameplayState state)
    {
        CommandBinds.Unregister<VgCombatUIController>();
        Detach();
    }

    /// <summary>vg13 ClickOn() in throw mode: throw the held item at the clicked spot, then throw mode goes off.</summary>
    private bool ThrowModeClick(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!ThrowMode || args.State != BoundKeyState.Down || !_timing.IsFirstTimePredicted)
            return false;
        // vg13: an empty hand on disarm intent tackles instead (doTackle()); the server decides everything.
        if (_player.LocalEntity is { } player
            && EntityManager.TryGetComponent<VgIntentComponent>(player, out var intent) && intent.Intent == VgIntent.Disarm
            && EntityManager.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().GetActiveItem(player) == null)
        {
            EntityManager.RaisePredictiveEvent(new VgTackleRequestEvent(EntityManager.GetNetCoordinates(args.Coordinates)));
            return true;
        }
        // vg13 throw_item(): throw mode goes off whether or not there was anything to throw.
        EntityManager.RaisePredictiveEvent(new VgSetThrowModeEvent(false));
        PressKey(ContentKeyFunctions.ThrowItemInHand, args.Coordinates);
        return true;
    }

    /// <summary>Presses and lets go of a key function, as the key would.</summary>
    private void PressKey(BoundKeyFunction function, EntityCoordinates? at = null)
    {
        SendKey(function, BoundKeyState.Down, at);
        SendKey(function, BoundKeyState.Up, at);
    }

    private void SendKey(BoundKeyFunction function, BoundKeyState state, EntityCoordinates? at = null)
    {
        if (_input == null || _player.LocalSession is not { } session || _player.LocalEntity is not { } player)
            return;
        var coords = at ?? EntityManager.GetComponent<TransformComponent>(player).Coordinates;
        var id = _inputManager.NetworkBindMap.KeyFunctionID(function);
        var message = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction, id)
        {
            State = state,
            Coordinates = coords,
            ScreenCoordinates = default,
            Uid = EntityUid.Invalid,
        };
        _input.HandleInputCommand(session, function, message);
    }

    private Texture Icon(ResPath rsi, string state)
    {
        return _sprite!.Frame0(new SpriteSpecifier.Rsi(rsi, state));
    }

    private VgScreenButton Add(string loc, Vector2 tiles, UIBox2? region = null)
    {
        var button = new VgScreenButton { Region = region };
        _layout!.Place(button, loc, tiles);
        _buttons.Add(button);
        return button;
    }

    private void Attach(VgHudLayout layout)
    {
        _layout = layout;

        // ui_acti, ui_zonesel
        _intent = Add("EAST-2:26,SOUTH:5", Vector2.One);
        _intent.OnClicked += pos => EntityManager.RaisePredictiveEvent(new VgSetIntentEvent(IntentAt(pos)));
        _zone = Add("EAST-1:28,SOUTH:5", Vector2.One);
        _zone.OnClicked += pos =>
        {
            if (ZoneAt(pos) is { } zone)
                EntityManager.RaisePredictiveEvent(new VgSetZoneEvent(zone));
        };

        // ui_movi: vg13 m_intent, run or walk; here SS14's walk key held down or let go.
        _move = Add("EAST-3:24,SOUTH:5", Vector2.One);
        _move.OnClicked += _ =>
        {
            if (EntityManager.TryGetComponent<InputMoverComponent>(_player.LocalEntity, out var mover))
                SendKey(EngineKeyFunctions.Walk, mover.Sprinting ? BoundKeyState.Down : BoundKeyState.Up);
        };

        // ui_drop_throw: drop on the tile's left half, throw mode on its right.
        _drop = Add("EAST-1:28,SOUTH+1:7", new Vector2(0.5f, 1), new UIBox2(0, 0, 16, 32));
        _drop.ToolTip = Loc.GetString("vg-hud-drop");
        _drop.OnClicked += _ => PressKey(ContentKeyFunctions.Drop);
        _throw = Add("EAST-1:44,SOUTH+1:7", new Vector2(0.5f, 1), new UIBox2(16, 0, 32, 32));
        _throw.ToolTip = Loc.GetString("vg-hud-throw");
        _throw.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgSetThrowModeEvent(null));

        // ui_pull_resist: the pull icon (shown while pulling; a click lets go) on the left half, resist on the right.
        _pull = Add("EAST-2:26,SOUTH+1:7", new Vector2(0.5f, 1), new UIBox2(0, 0, 16, 32));
        _pull.ToolTip = Loc.GetString("vg-hud-pull");
        _pull.OnClicked += _ => PressKey(ContentKeyFunctions.ReleasePulledObject);
        _resist = Add("EAST-2:42,SOUTH+1:7", new Vector2(0.5f, 1), new UIBox2(16, 0, 32, 32));
        _resist.ToolTip = Loc.GetString("vg-hud-resist");
        _resist.OnClicked += _ => PressKey(VgKeyFunctions.VgResist);

        // ui_kick_bite (EAST-3:24,SOUTH+1:7): vg13 draws both in the tile's bottom half, bite on the left and kick on
        // the right.
        _bite = Add("EAST-3:24,SOUTH+1:7", new Vector2(0.5f, 0.5f), new UIBox2(0, 16, 16, 32));
        _bite.ToolTip = Loc.GetString("vg-bite-button");
        _bite.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAttackTypeEvent(VgAttackType.Bite));
        _kick = Add("EAST-3:40,SOUTH+1:7", new Vector2(0.5f, 0.5f), new UIBox2(16, 16, 32, 32));
        _kick.ToolTip = Loc.GetString("vg-kick-button");
        _kick.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAttackTypeEvent(VgAttackType.Kick));

        // ui_rest (EAST-3:24,SOUTH+1.5:7): the rest button, drawn in its tile's bottom half, over kick and bite.
        _rest = Add("EAST-3:24,SOUTH+1.5:7", new Vector2(1, 0.5f), new UIBox2(0, 16, 32, 32));
        _rest.OnClicked += _ => PressKey(ContentKeyFunctions.ToggleKnockdown);

        // ui_gun_select, ui_gun1 (item), ui_gun2 (move), ui_gun3 (run)
        _gunMode = Add("EAST-1:28,SOUTH+2:7", Vector2.One);
        _gunMode.ToolTip = Loc.GetString("vg-aim-button-gun-mode");
        _gunMode.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAimSettingEvent(VgAimSetting.GunMode));
        _gunItem = Add("EAST-2:26,SOUTH+2:7", Vector2.One);
        _gunItem.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAimSettingEvent(VgAimSetting.TargetCanClick));
        _gunMove = Add("EAST-1:28,SOUTH+3:7", Vector2.One);
        _gunMove.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAimSettingEvent(VgAimSetting.TargetCanMove));
        _gunRun = Add("EAST-2:26,SOUTH+3:7", Vector2.One);
        _gunRun.OnClicked += _ => EntityManager.RaisePredictiveEvent(new VgToggleAimSettingEvent(VgAimSetting.TargetCanRun));
    }

    private void Detach()
    {
        foreach (var button in _buttons)
        {
            button.Orphan();
        }
        _buttons.Clear();
        _layout = null;
        _intent = _zone = _kick = _bite = _rest = _gunMode = _gunItem = _gunMove = _gunRun = null;
        _move = _drop = _throw = _pull = _resist = null;
        _shownIntent = null;
        _shownZone = null;
    }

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

        var hasIntent = EntityManager.TryGetComponent<VgIntentComponent>(_player.LocalEntity, out var comp);
        foreach (var button in _buttons)
        {
            button.Shown = hasIntent;
        }
        if (comp == null)
            return;

        UpdateSelectors(comp);
        _kick!.Layers = new[] { Icon(KickBiteRsi, comp.AttackType == VgAttackType.Kick ? "act_kick_on" : "act_kick") };
        _bite!.Layers = new[] { Icon(KickBiteRsi, comp.AttackType == VgAttackType.Bite ? "act_bite_on" : "act_bite") };
        var resting = EntityManager.HasComponent<VgRestingComponent>(_player.LocalEntity);
        _rest!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, resting ? "act_rest_on" : "act_rest_off") };
        _rest.ToolTip = Loc.GetString("vg-hud-rest");
        UpdateGunButtons(comp);

        var walking = EntityManager.TryGetComponent<InputMoverComponent>(_player.LocalEntity, out var mover) && !mover.Sprinting;
        _move!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, walking ? "walking" : "running") };
        _move.ToolTip = Loc.GetString(walking ? "vg-hud-walking" : "vg-hud-running");
        _drop!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, "act_drop") };
        _resist!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, "act_resist") };
        _throw!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, ThrowMode ? "act_throw_on" : "act_throw_off") };
        var pulling = EntityManager.TryGetComponent<PullerComponent>(_player.LocalEntity, out var puller) && puller.Pulling != null;
        _pull!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, pulling ? "pull1" : "pull0") };
        _pull.Shown = pulling;
    }

    private void UpdateSelectors(VgIntentComponent comp)
    {
        var intent = comp.Intent;
        if (_shownIntent != intent)
        {
            _shownIntent = intent;
            _intent!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, $"intent_{IntentState(intent)}") };
            _intent.ToolTip = Loc.GetString("vg-intent-selector-tooltip",
                ("intent", Loc.GetString($"vg-intent-{intent.ToString().ToLowerInvariant()}")));
        }

        var zone = comp.Zone;
        if (_shownZone != zone)
        {
            _shownZone = zone;
            _zone!.Layers = new[] { Icon(VgHudUIController.ScreenRsi, "zone_sel"), Icon(ZoneRsi, zone) };
            _zone.ToolTip = Loc.GetString("vg-zone-selector-tooltip",
                ("zone", Loc.GetString($"vg-limb-{zone.Replace('_', '-')}")));
        }
    }

    /// <summary>
    ///     vg13's gun mode buttons (screen_objects.dm /obj/abstract/screen/gun): the toggle, and while it's on, whether
    ///     people held up may use items, walk, and (if they may walk) run.
    /// </summary>
    private void UpdateGunButtons(VgIntentComponent comp)
    {
        _gunMode!.Layers = new[] { Icon(GunRsi, comp.GunMode ? "gun1" : "gun0") };

        _gunItem!.Shown = _gunMove!.Shown = comp.GunMode;
        _gunRun!.Shown = comp.GunMode && comp.TargetCanMove;

        _gunItem.Layers = new[] { Icon(GunRsi, $"no_item{(comp.TargetCanClick ? 1 : 0)}") };
        _gunItem.ToolTip = _gunItem.Shown ? Loc.GetString(comp.TargetCanClick ? "vg-aim-button-disallow-click" : "vg-aim-button-allow-click") : null;
        _gunMove.Layers = new[] { Icon(GunRsi, $"no_walk{(comp.TargetCanMove ? 1 : 0)}") };
        _gunMove.ToolTip = _gunMove.Shown ? Loc.GetString(comp.TargetCanMove ? "vg-aim-button-disallow-move" : "vg-aim-button-allow-move") : null;
        _gunRun.Layers = new[] { Icon(GunRsi, $"no_run{(comp.TargetCanRun ? 1 : 0)}") };
        _gunRun.ToolTip = _gunRun.Shown ? Loc.GetString(comp.TargetCanRun ? "vg-aim-button-disallow-run" : "vg-aim-button-allow-run") : null;
    }

    /// <summary>
    ///     vg13 calls harm "hurt" in its icon states.
    /// </summary>
    private static string IntentState(VgIntent intent)
    {
        return intent == VgIntent.Harm ? "hurt" : intent.ToString().ToLowerInvariant();
    }

    /// <summary>
    ///     The intent quadrant clicked (vg13 human_hud): help top left, disarm top right, grab bottom right, harm bottom
    ///     left. Positions are DM icon pixels, 1-32 from the bottom left.
    /// </summary>
    private static VgIntent IntentAt(Vector2i pos)
    {
        var top = pos.Y > 16;
        var left = pos.X <= 16;
        return (top, left) switch
        {
            (true, true) => VgIntent.Help,
            (true, false) => VgIntent.Disarm,
            (false, false) => VgIntent.Grab,
            _ => VgIntent.Harm,
        };
    }

    /// <summary>
    ///     vg13 zone_sel/Click(). The doll faces you, so its right side is on the left.
    /// </summary>
    private static string? ZoneAt(Vector2i pos)
    {
        var (x, y) = pos;
        switch (y)
        {
            case >= 1 and <= 3:
                return x switch { >= 10 and <= 15 => VgLimbs.RightFoot, >= 17 and <= 22 => VgLimbs.LeftFoot, _ => null };
            case >= 4 and <= 9:
                return x switch { >= 10 and <= 15 => VgLimbs.RightLeg, >= 17 and <= 22 => VgLimbs.LeftLeg, _ => null };
            case >= 10 and <= 13:
                return x switch
                {
                    >= 8 and <= 11 => VgLimbs.RightHand,
                    >= 12 and <= 20 => VgLimbs.Groin,
                    >= 21 and <= 24 => VgLimbs.LeftHand,
                    _ => null,
                };
            case >= 14 and <= 22:
                return x switch
                {
                    >= 8 and <= 11 => VgLimbs.RightArm,
                    >= 12 and <= 20 => VgLimbs.Chest,
                    >= 21 and <= 24 => VgLimbs.LeftArm,
                    _ => null,
                };
            case >= 23 and <= 30:
                if (x is < 12 or > 20)
                    return null;
                if (y is 23 or 24 && x is >= 15 and <= 17)
                    return VgLimbs.Mouth;
                if (y == 26 && x is >= 14 and <= 18 || y is >= 25 and <= 27 && x is >= 15 and <= 17)
                    return VgLimbs.Eyes;
                return VgLimbs.Head;
            default:
                return null;
        }
    }
}
