using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     vg13's screen: covers the game view and places each HUD control at its BYOND screen_loc, a tile being a
///     fifteenth of the view as in BYOND, so the HUD lines up with the map and its edges as vg13's does.
/// </summary>
public sealed class VgHudLayout : Control
{
    private readonly Dictionary<Control, (VgScreenLoc Loc, Vector2? Tiles)> _placed = new();

    /// <summary>One screen tile, in UI units.</summary>
    public float Tile { get; private set; } = SlotControl.DefaultButtonSize;

    public VgHudLayout()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    /// <summary>
    ///     Puts a control at a screen_loc, its bottom left corner there. With <paramref name="tiles"/> it's sized in
    ///     tiles; without, it keeps the size it asks for.
    /// </summary>
    public void Place(Control control, VgScreenLoc loc, Vector2? tiles = null)
    {
        if (control.Parent != this)
        {
            control.Orphan();
            AddChild(control);
        }
        _placed[control] = (loc, tiles);
        ApplySize(control, tiles);
        InvalidateArrange();
    }

    public void Place(Control control, string loc, Vector2? tiles = null)
    {
        Place(control, VgScreenLoc.Parse(loc), tiles);
    }

    private void ApplySize(Control control, Vector2? tiles)
    {
        if (tiles is not { } t)
            return;
        var size = t * Tile;
        if (control is SlotControl slot)
            slot.VgSetSize(size.X);
        else
            control.MinSize = control.SetSize = size;
    }

    protected override void ChildRemoved(Control child)
    {
        base.ChildRemoved(child);
        _placed.Remove(child);
    }

    protected override void Resized()
    {
        base.Resized();
        var tile = Size.X / VgScreenLoc.View;
        if (tile <= 0 || MathHelper.CloseTo(tile, Tile))
            return;
        Tile = tile;
        foreach (var (control, (_, tiles)) in _placed)
        {
            ApplySize(control, tiles);
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(availableSize);
        }
        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var child in Children)
        {
            if (!_placed.TryGetValue(child, out var placed))
                continue;
            var size = child.DesiredSize;
            var left = placed.Loc.X * Tile;
            var top = finalSize.Y - placed.Loc.Y * Tile - size.Y;
            child.Arrange(UIBox2.FromDimensions(left, top, size.X, size.Y));
        }
        return finalSize;
    }
}
