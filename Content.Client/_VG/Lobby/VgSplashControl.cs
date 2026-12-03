using System.Numerics;
using Content.Shared._VG.Lobby;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.ContentPack;
using Robust.Shared.Timing;

namespace Content.Client._VG.Lobby;

/// <summary>
///     Draws a vg13 title screen, animated, as large as fits, on black.
/// </summary>
public sealed partial class VgSplashControl : Control
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IResourceManager _resources = default!;

    private VgSplashPrototype? _splash;
    private readonly List<OwnedTexture> _sheets = new();
    private int _frame;
    private float _time;

    public VgSplashControl()
    {
        IoCManager.InjectDependencies(this);
    }

    public string? SplashId => _splash?.ID;

    public void SetSplash(VgSplashPrototype? splash)
    {
        if (splash?.ID == _splash?.ID)
            return;

        foreach (var sheet in _sheets)
        {
            sheet.Dispose();
        }

        _sheets.Clear();
        _splash = splash;
        _frame = 0;
        _time = 0;

        if (splash == null)
            return;

        foreach (var path in splash.Sheets)
        {
            using var stream = _resources.ContentFileRead(path);
            _sheets.Add(_clyde.LoadTextureFromPNGStream(stream, path.ToString()));
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_splash is not { Delays.Count: > 1 })
            return;

        _time += args.DeltaSeconds;
        // Never more than one pass, so a long stall doesn't spin through the animation.
        for (var i = 0; i < _splash.Delays.Count && _time >= _splash.Delays[_frame]; i++)
        {
            _time -= _splash.Delays[_frame];
            _frame = (_frame + 1) % _splash.Delays.Count;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, Color.Black);

        var sheet = _frame / VgSplashPrototype.FramesPerSheet;
        if (sheet >= _sheets.Count)
            return;

        var cell = _frame % VgSplashPrototype.FramesPerSheet;
        const int size = VgSplashPrototype.FrameSize;
        var source = UIBox2.FromDimensions(
            new Vector2(cell % VgSplashPrototype.Columns, cell / VgSplashPrototype.Columns) * size,
            new Vector2(size, size));

        var side = Math.Min(PixelSize.X, PixelSize.Y);
        var target = UIBox2.FromDimensions((new Vector2(PixelSize.X, PixelSize.Y) - new Vector2(side, side)) / 2, new Vector2(side, side));
        handle.DrawTextureRectRegion(_sheets[sheet], target, source);
    }
}
