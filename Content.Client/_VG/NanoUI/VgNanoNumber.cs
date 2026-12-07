using System.Globalization;
using System.Numerics;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.NanoUI.Templates;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// The <c>&lt;number&gt;</c> tag: a bar with the value on it. Click or drag to set it, scroll to nudge it
/// (Shift for ten steps), double-click to type it. The new value shows at once and is sent when the drag
/// ends (or shortly after the last scroll), instead of vg13's rows of -/+ buttons.
/// </summary>
public sealed partial class VgNanoNumber : Control
{
    private static readonly TimeSpan ScrollSendDelay = TimeSpan.FromSeconds(0.35);
    private static readonly TimeSpan HoldLocal = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan DoubleClick = TimeSpan.FromSeconds(0.35);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;

    public NanoNode? Node;
    public event Action<VgNanoNumber, double>? OnValueSet;

    public double Min;
    public double Max = 100;
    public double Step = 1;
    public int Places = 2;
    public string Unit = string.Empty;
    public Color Fill = VgNanoStyle.Link;
    private readonly VgNanoTheme _theme = VgNanoStyle.Current;
    public bool Disabled;

    private readonly Label _label = new() { Align = Label.AlignMode.Center, VAlign = Label.VAlignMode.Center };
    private readonly VgNanoLineEdit _edit = new() { Visible = false, SelectAllOnFocus = true, Margin = new Thickness(0) };

    private double _value;
    private bool _pressed;
    private bool _dragging;
    private float _pressX;
    private TimeSpan? _clickAt; // a click sets the value once it's clearly not the start of a double-click
    private double _clickValue;
    private TimeSpan? _sendAt;
    private TimeSpan _holdLocalUntil;
    private TimeSpan _lastClick;

    public VgNanoNumber()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(180, 18);
        Margin = new Thickness(0, 0, 5, 2);
        HorizontalExpand = true;
        _label.FontOverride = VgNanoStyle.Font();
        _label.FontColorOverride = VgNanoStyle.Text;
        _edit.OnTextEntered += args => FinishEdit(args.Text, true);
        _edit.OnFocusExit += args => FinishEdit(args.Text, false);
        AddChild(_label);
        AddChild(_edit);
    }

    public double Value => _value;

    /// <summary>The value from the server. A value the user just set stays shown until the server agrees or a moment passes.</summary>
    public void SetServerValue(double value)
    {
        if (_pressed || _dragging || _edit.Visible || _sendAt != null || _clickAt != null)
            return;
        if (_timing.RealTime < _holdLocalUntil && Math.Abs(value - _value) > Step / 2)
            return;
        _value = value;
        UpdateLabel();
    }

    public void UpdateLabel()
    {
        _label.Text = VgNanoValue.FormatNumber(NanoFunctions.Round(_value, Places)) + (Unit.Length > 0 ? " " + Unit : string.Empty);
        _label.FontColorOverride = Disabled ? _theme.Disabled : _theme.Text;
    }

    private double Snap(double value)
    {
        if (Step > 0)
            value = Min + Math.Round((value - Min) / Step) * Step;
        return Math.Clamp(Math.Round(value, 6), Min, Max);
    }

    private void SetLocal(double value)
    {
        _value = Snap(value);
        _holdLocalUntil = _timing.RealTime + HoldLocal;
        UpdateLabel();
    }

    private void Send()
    {
        _sendAt = null;
        _holdLocalUntil = _timing.RealTime + HoldLocal;
        OnValueSet?.Invoke(this, _value);
    }

    private double ValueAt(float pixelX)
    {
        var fraction = Math.Clamp(pixelX / MathF.Max(1, PixelSize.X), 0, 1);
        return Min + fraction * (Max - Min);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || Disabled || _edit.Visible)
            return;
        args.Handle();

        var now = _timing.RealTime;
        if (now - _lastClick < DoubleClick)
        {
            // A double-click types a value: the first click's pending change is dropped.
            _lastClick = TimeSpan.Zero;
            _clickAt = null;
            _pressed = false;
            _dragging = false;
            StartEdit();
            return;
        }
        _lastClick = now;
        _pressed = true;
        _pressX = args.RelativePixelPosition.X;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_pressed && !_dragging && MathF.Abs(args.RelativePixelPosition.X - _pressX) > 4 * UIScale)
        {
            _dragging = true;
            _clickAt = null;
        }
        if (_dragging)
            SetLocal(ValueAt(args.RelativePixelPosition.X));
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_pressed)
            return;
        _pressed = false;
        if (_dragging)
        {
            _dragging = false;
            Send();
            return;
        }
        // A plain click: wait out the double-click window before jumping to where it was.
        _clickValue = ValueAt(_pressX);
        _clickAt = _lastClick + DoubleClick;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (Disabled || _edit.Visible || args.Delta.Y == 0)
            return;
        args.Handle();
        var steps = Math.Sign(args.Delta.Y) * (_input.IsKeyDown(Keyboard.Key.Shift) ? 10 : 1);
        SetLocal(_value + steps * Step);
        _sendAt = _timing.RealTime + ScrollSendDelay;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_clickAt is { } clickAt && _timing.RealTime >= clickAt)
        {
            _clickAt = null;
            SetLocal(_clickValue);
            Send();
        }
        if (_sendAt is { } at && _timing.RealTime >= at)
        {
            Send();
        }
    }

    private void StartEdit()
    {
        _sendAt = null;
        _edit.Text = VgNanoValue.FormatNumber(NanoFunctions.Round(_value, Places));
        _edit.Visible = true;
        _label.Visible = false;
        _edit.GrabKeyboardFocus();
    }

    private void FinishEdit(string text, bool send)
    {
        if (!_edit.Visible)
            return;
        _edit.Visible = false;
        _label.Visible = true;
        if (send && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
        {
            _value = Math.Clamp(n, Min, Max); // typed values aren't snapped to the step
            UpdateLabel();
            Send();
        }
        else
        {
            UpdateLabel();
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = PixelSizeBox;
        var border = MathF.Max(1, MathF.Round(UIScale));
        handle.DrawRect(box, VgNanoStyle.BarBorder);
        var inner = new UIBox2(box.Left + border, box.Top + border, box.Right - border, box.Bottom - border);
        handle.DrawRect(inner, Color.Black);
        var fraction = Max > Min ? (float) ((_value - Min) / (Max - Min)) : 0;
        var fill = new UIBox2(inner.Left, inner.Top, inner.Left + inner.Width * Math.Clamp(fraction, 0, 1), inner.Bottom);
        if (fill.Width > 0)
            handle.DrawRect(fill, Disabled ? _theme.DisabledBorder : _dragging ? _theme.LinkHover : Fill);
    }
}
