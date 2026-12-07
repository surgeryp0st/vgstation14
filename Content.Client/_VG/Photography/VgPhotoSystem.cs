// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Shared._VG.Photography;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Map;

namespace Content.Client._VG.Photography;

/// <summary>vg13's photos on the client: puts up a photo's window. The picture is <see cref="VgPhotoView"/>.</summary>
public sealed class VgPhotoSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeNetworkEvent<VgPhotoShowEvent>(OnShow);
    }

    private void OnShow(VgPhotoShowEvent ev)
    {
        new VgPhotoWindow(ev).OpenCentered();
    }
}

/// <summary>
///     A photo's picture: a view of the copy of the photographed scene that the server keeps on a hidden map,
///     square to its tiles, unlit, a tile 32 pixels. Black until the scene has reached this client.
/// </summary>
public sealed class VgPhotoView : Control
{
    /// <summary>vg13 ImagePDA(), roughly: a PDA screen's olive.</summary>
    private static readonly Color PdaTint = Color.FromHex("#b4b450");

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entMan = default!;

    private IClydeViewport? _viewport;
    private NetEntity _scene;
    private int _size;

    public bool Tint;

    public VgPhotoView()
    {
        IoCManager.InjectDependencies(this);
    }

    /// <summary>Which scene, and how many tiles a side (vg13 photo_size).</summary>
    public void Show(NetEntity scene, int size)
    {
        if (!VgPhotography.ValidSize(size))
            size = 3;
        if (scene == _scene && size == _size)
            return;
        _scene = scene;
        _size = size;
        _viewport?.Dispose();
        _viewport = null;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _viewport?.Dispose();
        _viewport = null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, Color.Black);
        if (!_scene.IsValid() || !_entMan.TryGetEntity(_scene, out var root) || !_entMan.TryGetComponent(root, out TransformComponent? xform)
            || xform.MapID == MapId.Nullspace)
            return;

        if (_viewport == null)
        {
            var pixels = _size * VgPhotography.TilePixels;
            // Unfiltered: the picture is shown at twice its size, pixel for pixel, as vg13 shows it.
            _viewport = _clyde.CreateViewport(new Vector2i(pixels, pixels), new Robust.Shared.Graphics.TextureSampleParameters { Filter = false }, "vg-photo");
            _viewport.RenderScale = Vector2.One;
        }
        _viewport.Eye = new Robust.Shared.Graphics.Eye
        {
            Position = _entMan.System<SharedTransformSystem>().GetMapCoordinates(root.Value, xform),
            // An eye starts zoomed out to half size; a photo's tile is 32 pixels.
            Zoom = Vector2.One,
            DrawFov = false,
            DrawLight = false,
        };
        _viewport.Render();
        handle.DrawTextureRect(_viewport.RenderTarget.Texture, PixelSizeBox, Tint ? PdaTint : null);
    }
}

/// <summary>vg13 /obj/item/weapon/photo/show(): the picture, and what is written on the back.</summary>
public sealed class VgPhotoWindow : DefaultWindow
{
    public VgPhotoWindow(VgPhotoShowEvent ev)
    {
        Title = ev.Title;
        Resizable = false;

        var length = VgPhotography.DisplayLength(ev.Size);
        var picture = new VgPhotoView { SetSize = new Vector2(length, length) };
        picture.Show(ev.Scene, ev.Size);
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        box.AddChild(picture);
        if (!string.IsNullOrEmpty(ev.Scribble))
        {
            box.AddChild(new Label { Text = Loc.GetString("vg-photo-written-on-back"), HorizontalAlignment = HAlignment.Center });
            var scribble = new RichTextLabel { MaxWidth = length, HorizontalAlignment = HAlignment.Center };
            scribble.SetMessage(ev.Scribble);
            box.AddChild(scribble);
        }
        Contents.AddChild(box);
    }
}
