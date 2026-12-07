// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client._VG.UserInterface.Hud;
using Content.Shared._VG.Holomap;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Holomap;

/// <summary>
///     Draws vg13's station holomap over the game view (vg13 holomap_obj at "SOUTH,WEST": the 480 px picture covers
///     the 15 tile view), with the Find Workplace button of a wall station map at "CENTER+3,CENTER-4".
/// </summary>
public sealed class VgHolomapUIController : UIController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [UISystemDependency] private readonly VgHolomapSystem? _holomap = default;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;
    [UISystemDependency] private readonly SharedAudioSystem? _audio = default;

    private static readonly SoundSpecifier Click = new SoundPathSpecifier("/Audio/_VG/Misc/click.ogg");
    private static readonly SoundSpecifier Ping = new SoundPathSpecifier("/Audio/_VG/Effects/ping_warning.ogg", AudioParams.Default.WithVolume(-6));

    private VgHudLayout? _layout;
    private HolomapControl? _map;
    private VgScreenButton? _workplace;

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_holomap == null || _sprite == null)
            return;

        var layout = UIManager.GetUIController<VgHudUIController>().Layout;
        if (layout != _layout)
        {
            _map?.Orphan();
            _workplace?.Orphan();
            _map = null;
            _workplace = null;
            _layout = layout;
        }
        if (_layout == null)
            return;

        // vg13 fades the map in and out over half a second.
        var since = (float) (_timing.RealTime - _holomap.Changed).TotalSeconds * 2;
        var alpha = Math.Clamp(_holomap.Shown ? since : 1 - since, 0, 1);
        if (alpha <= 0 && _map == null)
            return;

        if (_map == null)
        {
            _map = new HolomapControl(_holomap, _sprite, _timing);
            _layout.Place(_map, "SOUTH,WEST", new Vector2(VgScreenLoc.View, VgScreenLoc.View));
            _workplace = new VgScreenButton
            {
                Layers = new Texture?[] { _sprite.Frame0(new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/effects/64x32.rsi"), "workplace")) },
                ToolTip = Loc.GetString("vg-holomap-find-workplace"),
            };
            _workplace.OnClicked += _ => FindWorkplace();
            _layout.Place(_workplace, "CENTER+3,CENTER-4", new Vector2(2, 1));
        }

        _map.Alpha = alpha;
        _map.Visible = alpha > 0;
        _workplace!.Visible = alpha > 0;
        _workplace.Shown = _holomap.Shown && _holomap.Workplaces.Length > 0;
        _workplace.Modulate = Color.White.WithAlpha(alpha);
    }

    /// <summary>vg13 interface_act("Find Workplace"): one of the job's workplaces lights up on the map.</summary>
    private void FindWorkplace()
    {
        if (_holomap == null || _holomap.Workplaces.Length == 0)
            return;
        _holomap.Workplace = _random.Pick(_holomap.Workplaces);
        _audio?.PlayGlobal(Click, Filter.Local(), false);
        _audio?.PlayGlobal(Ping, Filter.Local(), false);
    }

    private sealed class HolomapControl : Control
    {
        private static readonly ResPath Markers = new("/Textures/_VG/holomap_markers.rsi");
        private static readonly SpriteSpecifier Background = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/480x480.rsi"), "stationmap");
        private static readonly SpriteSpecifier You = new SpriteSpecifier.Rsi(Markers, "you");
        private static readonly SpriteSpecifier Legend = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/effects/64x64.rsi"), "legend");
        private static readonly SpriteSpecifier NotFound = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/effects/64x64.rsi"), "notfound");
        private static readonly SpriteSpecifier WorkplaceMarker = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/holomap_markers_32x32.rsi"), "workplace");

        private readonly VgHolomapSystem _holomap;
        private readonly SpriteSystem _sprite;
        private readonly IGameTiming _timing;

        public float Alpha;

        public HolomapControl(VgHolomapSystem holomap, SpriteSystem sprite, IGameTiming timing)
        {
            _holomap = holomap;
            _sprite = sprite;
            _timing = timing;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (Alpha <= 0)
                return;

            var color = Color.White.WithAlpha(Alpha);
            var scale = PixelSize.X / (float) VgHolomap.Size;

            // A texture with its bottom left corner at a pixel of the picture, counted from the picture's bottom left.
            void Put(Texture texture, int x, int y)
            {
                var left = x * scale;
                var bottom = PixelSize.Y - y * scale;
                handle.DrawTextureRect(texture, new UIBox2(left, bottom - texture.Height * scale, left + texture.Width * scale, bottom), color);
            }

            Put(_sprite.Frame0(Background), 0, 0);
            if (_holomap.Bogus || _holomap.Picture == null)
            {
                // vg13 initialize_holomap_bogus().
                Put(_sprite.Frame0(NotFound), 7 * 32, 7 * 32);
                return;
            }

            Put(_holomap.Picture, 0, 0);
            foreach (var marker in _holomap.Markers)
            {
                Put(_sprite.Frame0(new SpriteSpecifier.Rsi(Markers, marker.State)), marker.X, marker.Y);
            }

            // vg13 cursor and workplaceMarker pixel offsets.
            if (_holomap.Workplace is { } workplace)
                Put(_sprite.GetFrame(WorkplaceMarker, _timing.RealTime), workplace.X - 6, workplace.Y - 4);
            if (_holomap.Cursor is { } cursor)
                Put(_sprite.GetFrame(You, _timing.RealTime), cursor.X - 6, cursor.Y - 6);
            Put(_sprite.GetFrame(Legend, _timing.RealTime), 3 * 32, 3 * 32);
        }
    }
}
