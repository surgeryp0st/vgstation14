using System.Numerics;
using Content.Shared._VG.Combat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's gun mode buttons (code/_onclick/hud/screen_objects.dm /obj/abstract/screen/gun): the gun mode toggle,
///     and while it's on, whether people held up may use items, walk, and (if they may walk) run. At the HUD's size
///     (vg13's 32 px icons at 2x), and always taking the room of all four so nothing moves when they hide.
/// </summary>
public sealed class VgGunModeButtons : BoxContainer
{
    public event Action<VgAimSetting>? OnPressed;

    private readonly Func<string, Texture> _texture;
    private readonly Button _mode;
    private readonly Button _click;
    private readonly Button _move;
    private readonly Button _run;

    public VgGunModeButtons(Func<string, Texture> texture)
    {
        _texture = texture;
        Orientation = LayoutOrientation.Horizontal;
        VerticalAlignment = VAlignment.Bottom;
        Margin = new Thickness(4, 0, 0, 0);

        _mode = Add(VgAimSetting.GunMode);
        _mode.ToolTip = Loc.GetString("vg-aim-button-gun-mode");
        _click = Add(VgAimSetting.TargetCanClick);
        _move = Add(VgAimSetting.TargetCanMove);
        _run = Add(VgAimSetting.TargetCanRun);
    }

    private Button Add(VgAimSetting setting)
    {
        var button = new Button();
        button.OnPressedSetting += () => OnPressed?.Invoke(setting);
        AddChild(button);
        return button;
    }

    public void Update(VgIntentComponent comp)
    {
        _mode.Icon = _texture(comp.GunMode ? "gun1" : "gun0");

        _click.Shown = _move.Shown = comp.GunMode;
        _run.Shown = comp.GunMode && comp.TargetCanMove;

        _click.Icon = _texture($"no_item{(comp.TargetCanClick ? 1 : 0)}");
        _click.ToolTip = _click.Shown ? Loc.GetString(comp.TargetCanClick ? "vg-aim-button-disallow-click" : "vg-aim-button-allow-click") : null;
        _move.Icon = _texture($"no_walk{(comp.TargetCanMove ? 1 : 0)}");
        _move.ToolTip = _move.Shown ? Loc.GetString(comp.TargetCanMove ? "vg-aim-button-disallow-move" : "vg-aim-button-allow-move") : null;
        _run.Icon = _texture($"no_run{(comp.TargetCanRun ? 1 : 0)}");
        _run.ToolTip = _run.Shown ? Loc.GetString(comp.TargetCanRun ? "vg-aim-button-disallow-run" : "vg-aim-button-allow-run") : null;
    }

    /// <summary>
    ///     One vg13 screen button: its 32 px icon at 2x. Hidden, it keeps its place but draws nothing and takes no clicks.
    /// </summary>
    private sealed class Button : Control
    {
        private const float Size = 64;

        public event Action? OnPressedSetting;
        public Texture? Icon;
        public bool Shown = true;

        public Button()
        {
            MinSize = SetSize = new Vector2(Size, Size);
            MouseFilter = MouseFilterMode.Stop;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (Shown && Icon != null)
                handle.DrawTextureRect(Icon, PixelSizeBox);
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (!Shown || args.Function != EngineKeyFunctions.UIClick)
                return;

            OnPressedSetting?.Invoke();
            args.Handle();
        }
    }
}
