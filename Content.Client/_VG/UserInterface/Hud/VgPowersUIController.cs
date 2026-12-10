using System.Numerics;
using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Shared._VG.Actions;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     vg13's powers on the vg HUD, in place of SS14's action bar:
///     <list type="bullet">
///         <item>
///             spells (actions with <see cref="VgSpellComponent"/>) in their spell master's menu in the top right
///             (code/_onclick/hud/spell_screen_objects.dm): the master opens and closes it, each spell's background
///             refills from the bottom as it recharges;
///         </item>
///         <item>
///             every other action as a vg13 action button along the top left (hud/action_button.dm), ten to a row,
///             with the hide/show button after them.
///         </item>
///     </list>
///     A click does what SS14's action bar does: casts it, or starts picking a target.
/// </summary>
public sealed class VgPowersUIController : UIController
{
    [Dependency] private IGameTiming _timing = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;
    [UISystemDependency] private readonly ActionsSystem? _actions = default;

    private static readonly ResPath SpellsRsi = new("/Textures/_VG/mob/screen_spells.rsi");
    private static readonly ResPath ActionsRsi = new("/Textures/_VG/mob/actions.rsi");

    /// <summary>vg13 spell_master length: spells to a row.</summary>
    private const int Length = 9;

    /// <summary>vg13 AB_MAX_COLUMNS.</summary>
    private const int MaxColumns = 10;

    /// <summary>vg13 world.view + 1: the middle tile of the screen, counted from 1.</summary>
    private const int Middle = VgScreenLoc.View / 2 + 1;

    /// <summary>
    ///     Each spell master's screen_loc (tile counted from 1 at the west/south edge, and pixels), name and icon states.
    /// </summary>
    private static readonly Dictionary<VgSpellMaster, MasterInfo> Masters = new()
    {
        [VgSpellMaster.Spells] = new(14, 16, 14, 16, "vg-spell-master-spells", "wiz_spell_ready", "master_open", "master_closed"),
        [VgSpellMaster.Genetic] = new(14, 16, 12, 16, "vg-spell-master-genetic", "genetic_spell_ready", "genetics_open", "genetics_closed"),
        [VgSpellMaster.Alien] = new(15, -4, 15, -6, "vg-spell-master-alien", "alien_spell_ready", "alien_open", "alien_closed"),
        [VgSpellMaster.Racial] = new(15, -4, 13, -6, "vg-spell-master-racial", "racial_spell_ready", "genetics_open", "genetics_closed"),
    };

    private sealed record MasterInfo(int X, int PixelX, int Y, int PixelY, string Name, string State, string Open, string Closed);

    private sealed class Master
    {
        public required VgActionButton Button;
        public readonly List<EntityUid> Spells = new();
        public readonly List<VgActionButton> SpellButtons = new();

        /// <summary>vg13 showing. Menus start open, as vg13's do once a spell is added.</summary>
        public bool Showing = true;
    }

    private VgHudLayout? _layout;
    private readonly Dictionary<VgSpellMaster, Master> _masters = new();
    private readonly List<EntityUid> _buttonActions = new();
    private readonly List<VgActionButton> _actionButtons = new();
    private VgActionButton? _hideToggle;

    private int _togglePlace;

    /// <summary>vg13 hud_used.action_buttons_hidden.</summary>
    private bool _buttonsHidden;

    private ActionsBar? _ss14Bar;

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_sprite == null || _actions == null)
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

        // What the local mob has, spells sorted to their masters.
        var spells = new Dictionary<VgSpellMaster, List<EntityUid>>();
        var others = new List<EntityUid>();
        foreach (var action in _actions.GetClientActions())
        {
            if (!EntityManager.HasComponent<ActionComponent>(action))
                continue;
            if (EntityManager.TryGetComponent<VgSpellComponent>(action, out var spell))
            {
                if (!spells.TryGetValue(spell.Master, out var list))
                    spells[spell.Master] = list = new List<EntityUid>();
                list.Add(action);
            }
            else
            {
                others.Add(action);
            }
        }

        UpdateMasters(spells);
        UpdateActionButtons(others);
    }

    private void Attach(VgHudLayout layout)
    {
        _layout = layout;
        _hideToggle = new VgActionButton { Visible = false };
        _hideToggle.OnPressed += () => _buttonsHidden = !_buttonsHidden;
        _ss14Bar = UIManager.ActiveScreen?.GetWidget<ActionsBar>();
        if (_ss14Bar != null)
            _ss14Bar.Visible = false;
    }

    private void Detach()
    {
        foreach (var master in _masters.Values)
        {
            master.Button.Orphan();
            foreach (var button in master.SpellButtons)
            {
                button.Orphan();
            }
        }
        _masters.Clear();
        foreach (var button in _actionButtons)
        {
            button.Orphan();
        }
        _actionButtons.Clear();
        _buttonActions.Clear();
        _hideToggle?.Orphan();
        _hideToggle = null;
        _togglePlace = 0;
        _layout = null;
        if (_ss14Bar != null)
            _ss14Bar.Visible = true;
        _ss14Bar = null;
    }

    private Texture Icon(ResPath rsi, string state)
    {
        return _sprite!.Frame0(new SpriteSpecifier.Rsi(rsi, state));
    }

    private void UpdateMasters(Dictionary<VgSpellMaster, List<EntityUid>> spells)
    {
        // vg13 remove_spell(): a master with no spells left goes.
        foreach (var kind in new List<VgSpellMaster>(_masters.Keys))
        {
            if (spells.ContainsKey(kind))
                continue;
            var master = _masters[kind];
            master.Button.Orphan();
            foreach (var button in master.SpellButtons)
            {
                button.Orphan();
            }
            _masters.Remove(kind);
        }

        foreach (var (kind, list) in spells)
        {
            var info = Masters[kind];
            if (!_masters.TryGetValue(kind, out var master))
            {
                var button = new VgActionButton
                {
                    ToolTip = $"{Loc.GetString(info.Name)}\n{Loc.GetString("vg-spell-master-tooltip")}",
                };
                master = new Master { Button = button };
                button.OnPressed += () => master.Showing = !master.Showing;
                button.Background = Icon(SpellsRsi, info.State);
                _layout!.Place(button, ScreenLoc(info.X, info.PixelX, info.Y, info.PixelY), Vector2.One);
                _masters[kind] = master;
            }

            master.Button.Overlay.Texture = Icon(SpellsRsi, master.Showing ? info.Open : info.Closed);

            if (!SameList(master.Spells, list))
            {
                master.Spells.Clear();
                master.Spells.AddRange(list);
                Resize(master.SpellButtons, list.Count);
                for (var i = 0; i < list.Count; i++)
                {
                    // vg13 open_spellmaster(): toward the middle of the screen from the master, a row of nine at a time.
                    var n = i + 1;
                    var x = info.X + (info.X < Middle ? 1 : -1) * (n % Length);
                    var y = info.Y + (info.Y < Middle ? n / Length : -(n / Length));
                    _layout!.Place(master.SpellButtons[i], ScreenLoc(x, info.PixelX, y, info.PixelY), Vector2.One);
                }
            }

            for (var i = 0; i < list.Count; i++)
            {
                var button = master.SpellButtons[i];
                button.Visible = master.Showing;
                DrawSpell(button, list[i]);
            }
        }
    }

    /// <summary>vg13 /obj/abstract/screen/spell update_charge().</summary>
    private void DrawSpell(VgActionButton button, EntityUid action)
    {
        if (!EntityManager.TryGetComponent<ActionComponent>(action, out var comp))
            return;

        var spellBase = EntityManager.GetComponentOrNull<VgSpellComponent>(action)?.Base ?? "wiz";
        var charge = Charge(comp);
        if (charge >= 1)
        {
            button.Background = Icon(SpellsRsi, $"{spellBase}_spell_ready");
            button.Charge = 0;
        }
        else
        {
            button.Background = Icon(SpellsRsi, $"{spellBase}_spell_base");
            button.Charged = Icon(SpellsRsi, $"{spellBase}_spell_ready");
            button.Charge = charge;
        }

        // vg13 channeling_image: on while it's cast and waiting for a target.
        button.Overlay.Texture = comp.Toggled ? Icon(SpellsRsi, "channeled") : null;
        button.Icon.SetEntity(action);
        button.ToolTip = ActionTooltip(action);
    }

    /// <summary>How far recharged, 0 to 1 (vg13 charge_counter / charge_cooldown_max).</summary>
    private float Charge(ActionComponent comp)
    {
        if (comp.Cooldown is not { } cooldown)
            return 1;
        var now = _timing.CurTime;
        if (now >= cooldown.End)
            return 1;
        var total = (cooldown.End - cooldown.Start).TotalSeconds;
        return total <= 0 ? 1 : (float) Math.Clamp((now - cooldown.Start).TotalSeconds / total, 0, 1);
    }

    private string ActionTooltip(EntityUid action)
    {
        var meta = EntityManager.GetComponent<MetaDataComponent>(action);
        return string.IsNullOrEmpty(meta.EntityDescription) ? meta.EntityName : $"{meta.EntityName}\n{meta.EntityDescription}";
    }

    /// <summary>vg13 update_action_buttons(): the action buttons along the top left.</summary>
    private void UpdateActionButtons(List<EntityUid> actions)
    {
        if (!SameList(_buttonActions, actions))
        {
            _buttonActions.Clear();
            _buttonActions.AddRange(actions);
            Resize(_actionButtons, actions.Count);
            for (var i = 0; i < actions.Count; i++)
            {
                _layout!.Place(_actionButtons[i], ButtonLoc(i + 1), Vector2.One);
            }
        }

        // vg13: hidden, the buttons leave the screen and the toggle takes the first place.
        if (_hideToggle != null)
        {
            _hideToggle.Visible = actions.Count > 0;
            _hideToggle.Background = Icon(ActionsRsi, "bg_default");
            _hideToggle.Overlay.Texture = Icon(ActionsRsi, _buttonsHidden ? "show" : "hide");
            _hideToggle.ToolTip = Loc.GetString(_buttonsHidden ? "vg-action-buttons-show" : "vg-action-buttons-hide");
            var place = _buttonsHidden ? 1 : actions.Count + 1;
            if (actions.Count > 0 && place != _togglePlace)
            {
                _togglePlace = place;
                _layout!.Place(_hideToggle, ButtonLoc(place), Vector2.One);
            }
        }

        for (var i = 0; i < actions.Count; i++)
        {
            var button = _actionButtons[i];
            var action = actions[i];
            button.Visible = !_buttonsHidden;
            if (!EntityManager.TryGetComponent<ActionComponent>(action, out var comp))
                continue;

            // vg13 UpdateButtonIcon(): the background, "_on" while it's on, and the item or the action's icon.
            button.Background = Icon(ActionsRsi, comp.Toggled ? "bg_default_on" : "bg_default");
            var charge = Charge(comp);
            button.Charged = null;
            button.Modulate = charge < 1 || !comp.Enabled ? new Color(1f, 1f, 1f, 0.5f) : Color.White;
            // The item's sprite, else the action's own icon: an item the client can't draw leaves no blank button.
            var icon = comp.EntityIcon is { } item && comp.ItemIconStyle != ItemActionIconStyle.NoItem && Drawable(item)
                ? item
                : action;
            button.Icon.SetEntity(Drawable(icon) ? icon : comp.EntityIcon is { } fallback && Drawable(fallback) ? fallback : null);
            button.ToolTip = ActionTooltip(action);
        }
    }

    private bool Drawable(EntityUid uid)
    {
        if (!EntityManager.TryGetComponent<SpriteComponent>(uid, out var sprite))
            return false;
        foreach (var layer in sprite.AllLayers)
        {
            if (layer.Visible)
                return true;
        }
        return false;
    }

    /// <summary>vg13 ButtonNumberToScreenCoords(): "WEST+[col-1]:[4 + 2 * col],NORTH-[row]:-6".</summary>
    private static VgScreenLoc ButtonLoc(int number)
    {
        var row = (number - 1) / MaxColumns;
        var col = (number - 1) % MaxColumns + 1;
        return ScreenLoc(col, 4 + 2 * col, VgScreenLoc.View - row, -6);
    }

    /// <summary>A screen_loc from a tile counted from 1 and a pixel offset, on each axis.</summary>
    private static VgScreenLoc ScreenLoc(int x, int pixelX, int y, int pixelY)
    {
        return new VgScreenLoc(x - 1 + pixelX / 32f, y - 1 + pixelY / 32f);
    }

    private void Resize(List<VgActionButton> buttons, int count)
    {
        while (buttons.Count > count)
        {
            buttons[^1].Orphan();
            buttons.RemoveAt(buttons.Count - 1);
        }
        while (buttons.Count < count)
        {
            var button = new VgActionButton();
            var index = buttons.Count;
            button.OnPressed += () => Press(buttons, index);
            buttons.Add(button);
        }
    }

    private void Press(List<VgActionButton> buttons, int index)
    {
        List<EntityUid>? actions = null;
        if (buttons == _actionButtons)
        {
            actions = _buttonActions;
        }
        else
        {
            foreach (var master in _masters.Values)
            {
                if (master.SpellButtons == buttons)
                    actions = master.Spells;
            }
        }

        if (actions == null || index >= actions.Count)
            return;
        UIManager.GetUIController<ActionUIController>().VgPress(actions[index]);
    }

    private static bool SameList(List<EntityUid> a, List<EntityUid> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }
}
