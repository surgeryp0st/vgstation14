// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Client._VG.NanoUI;
using Content.Client.Viewport;
using Content.Shared._VG.NanoUI;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using Color = Robust.Shared.Maths.Color;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VG.Render;

/// <summary>
///     Runs a <c>vg_render</c> job: shows each thing the job lists as the player would see it, waits for layout,
///     presses the buttons it names, then draws the windows that are open into a render texture and saves it as a PNG.
///     Paths are in user data, beside the job file.
/// </summary>
/// <remarks>
///     A job is YAML (or JSON):
///     <code>
///     out: out                      # folder for the PNGs and report.txt, beside the job
///     renders:
///     - name: supply_console        # PNG name
///       nano: supply_console        # a NanoUI template (optional with a dump, which names its own)
///       data: supply_console.json   # its data, beside the job (a vg_render dump or plain data),
///       sample: atm                 #   or Resources/_VG/NanoUI/samples/&lt;sample&gt;.yml
///       title: Supply console       # optional: title, width, height, status (interactive/update/disabled), user
///       locals: { sort: name }      # optional: client-side state (local.x)
///       press: [ "Sort:" ]          # optional: click these buttons, by their text, in order
///     - name: sort_dialog
///       list: { title: Sort, prompt: "Sort by?", choices: [a, b], selected: 0 }
///     - name: crowbar
///       entity: Crowbar             # an entity prototype's sprite
///       scale: 4                    # optional, default 2
///       dirs: [south, north, east, west]
///     - name: cargo
///       map: /Maps/_VG/tgstation.yml  # loaded on this client alone: what the map file says, with no server, so
///                                     # looks that come from server state (appearance, some windows) can be off
///       near: VgSupplyConsole         # centre on the first of these on the map, or
///       center: [10.5, -3.5]          #   these world coordinates
///       tiles: [15, 11]               # optional, default 15x15
///       scale: 1                      # optional
///       light: false                  # optional: draw lighting (default off, everything lit)
///     </code>
///     Every PNG is the windows the step left open, as they lie on screen; with more than one, each is also saved on
///     its own as <c>name.1.png</c>, <c>name.2.png</c>, ... A render can set <c>background: "#rrggbb"</c>.
/// </remarks>
public sealed partial class VgRenderRunner : Control
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private const int SettleFrames = 4;

    private readonly List<VgNanoValue> _renders;
    private readonly ResPath _jobDir;
    private readonly ResPath _outDir;
    private readonly bool _quit;
    private readonly StringBuilder _report = new();

    private int _index = -1;
    private Stage _stage = Stage.Next;
    private int _wait;
    private int _press;
    private VgNanoValue _current = VgNanoValue.Null;
    private string _name = string.Empty;
    private readonly List<Control> _opened = new();
    private HashSet<Control> _before = new();
    private VgNanoWindow? _nano;
    private ScalingViewport? _viewport;
    private string? _mapPath;
    private MapId _mapId = MapId.Nullspace;

    private enum Stage
    {
        Next,
        Settle,
        Press,
        Capture,
        Saving,
        Done,
    }

    public VgRenderRunner(VgNanoValue job, ResPath jobDir, bool quit)
    {
        IoCManager.InjectDependencies(this);
        _jobDir = jobDir;
        _quit = quit;
        var outName = job.Get("out").IsNull ? "out" : job.Get("out").AsText();
        _outDir = jobDir / outName;
        _renders = job.Get("renders") is { Kind: VgNanoKind.List, Items: { } items } ? items : new List<VgNanoValue>();
        SetSize = new Vector2(1, 1);
        MouseFilter = MouseFilterMode.Ignore;

        if (!_resources.UserData.IsDir(_outDir))
            _resources.UserData.CreateDir(_outDir);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        switch (_stage)
        {
            case Stage.Next:
                Close();
                _index++;
                if (_index >= _renders.Count)
                {
                    Finish();
                    return;
                }
                Start(_renders[_index]);
                break;
            case Stage.Settle:
                if (--_wait > 0)
                    return;
                _stage = Stage.Press;
                break;
            case Stage.Press:
                var presses = _current.Get("press");
                if (presses.Kind == VgNanoKind.List && _press < presses.Items!.Count)
                {
                    Press(presses.Items[_press++].AsText());
                    _wait = SettleFrames;
                    _stage = Stage.Settle;
                    return;
                }
                _stage = Stage.Capture;
                break;
        }
    }

    private void Start(VgNanoValue render)
    {
        _current = render;
        _press = 0;
        _name = render.Get("name").IsNull ? $"render{_index}" : render.Get("name").AsText();
        _before = OpenWindows().ToHashSet();
        _wait = SettleFrames;
        _stage = Stage.Settle;

        try
        {
            if (!render.Get("nano").IsNull || !render.Get("data").IsNull)
                StartNano(render);
            else if (!render.Get("list").IsNull)
                StartList(render.Get("list"));
            else if (!render.Get("entity").IsNull)
                StartEntity(render);
            else if (!render.Get("map").IsNull)
                StartMap(render);
            else
                throw new InvalidOperationException("nothing to render (nano, list or entity)");
        }
        catch (Exception e)
        {
            Report($"{_name}: {e}");
            _stage = Stage.Next;
        }
    }

    private void StartNano(VgNanoValue render)
    {
        var data = VgNanoValue.Map(new Dictionary<string, VgNanoValue>());
        var meta = VgNanoValue.Null;
        if (!render.Get("data").IsNull)
        {
            using var reader = _resources.UserData.OpenText(_jobDir / render.Get("data").AsText());
            data = VgNanoYaml.Parse(reader.ReadToEnd());
            // A dump from the server (VgRenderDumpTest) carries the window's template, title and size too.
            if (data.Get("vgNanoDump").Truthy)
            {
                meta = data;
                data = data.Get("data");
            }
        }
        else if (!render.Get("sample").IsNull)
        {
            var path = new ResPath("/_VG/NanoUI/samples") / $"{render.Get("sample").AsText()}.yml";
            using var reader = new StreamReader(_resources.ContentFileRead(path));
            data = VgNanoYaml.Parse(reader.ReadToEnd());
        }

        string Text(string key, string fallback)
        {
            if (!render.Get(key).IsNull)
                return render.Get(key).AsText();
            if (key == "nano")
                return fallback;
            return meta.Get(key).IsNull ? fallback : meta.Get(key).AsText();
        }

        var template = Text("nano", Text("template", string.Empty));
        var status = Text("status", "interactive").ToLowerInvariant() switch
        {
            "update" => VgNanoStatus.Update,
            "disabled" => VgNanoStatus.Disabled,
            _ => VgNanoStatus.Interactive,
        };

        var window = new VgNanoWindow();
        foreach (var (key, value) in render.Get("locals").Fields ?? new Dictionary<string, VgNanoValue>())
        {
            window.View.Locals[key] = value;
        }
        window.Apply(new VgNanoUpdateMessage
        {
            Template = template,
            Title = Text("title", template),
            Width = int.Parse(Text("width", "480")),
            Height = int.Parse(Text("height", "400")),
            Status = status,
            User = Text("user", "John Doe"),
        }, data);
        // Clicks go nowhere: there is no machine. Client-side inputs (local state, choose lists) still work.
        window.View.OnAction += (act, args) =>
            Report($"{_name}: action {act} {string.Join(" ", args.Select(a => $"{a.Key}={a.Value}"))}");
        window.OpenCentered();
        _nano = window;
    }

    private void StartList(VgNanoValue list)
    {
        var choices = list.Get("choices").Items?.Select(c => c.AsText()).ToList() ?? new List<string>();
        var selected = list.Get("selected").IsNull ? -1 : (int) list.Get("selected").AsNumber();
        var window = new VgInputListWindow(list.Get("title").AsText(), list.Get("prompt").AsText(), choices, selected, _ => { });
        window.OpenCentered();
    }

    private void StartEntity(VgNanoValue render)
    {
        var proto = render.Get("entity").AsText();
        if (!_protos.HasIndex<EntityPrototype>(proto))
            throw new InvalidOperationException($"no entity prototype {proto}");

        var scale = render.Get("scale").IsNull ? 2f : (float) render.Get("scale").AsNumber();
        var dirs = render.Get("dirs").Items?.Select(d => Enum.Parse<Direction>(d.AsText(), true)).ToList()
                   ?? new List<Direction> { Direction.South };

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 0,
        };
        foreach (var dir in dirs)
        {
            var view = new EntityPrototypeView
            {
                Scale = new Vector2(scale, scale),
                OverrideDirection = dir,
                Stretch = SpriteView.StretchMode.None,
                SetSize = new Vector2(32 * scale, 32 * scale),
            };
            view.SetPrototype(proto);
            row.AddChild(view);
        }

        _ui.WindowRoot.AddChild(row);
        LayoutContainer.SetPosition(row, new Vector2(16, 16));
    }

    private void StartMap(VgNanoValue render)
    {
        var path = render.Get("map").AsText();
        if (_mapPath != path)
        {
            if (_mapId != MapId.Nullspace)
                _entMan.System<SharedMapSystem>().DeleteMap(_mapId);
            _mapId = MapId.Nullspace;
            _mapPath = null;
            if (!_entMan.System<MapLoaderSystem>().TryLoadMap(new ResPath(path), out var map, out var grids))
                throw new InvalidOperationException($"could not load {path}");
            _mapId = map.Value.Comp.MapId;
            _mapPath = path;
            FixSprites();
            foreach (var grid in grids)
            {
                var bounds = _entMan.System<SharedTransformSystem>().GetWorldMatrix(grid.Owner);
                Report($"{_name}: grid {grid.Owner} at {bounds.Translation}, local bounds {grid.Comp.LocalAABB}");
            }
        }

        Vector2 center;
        if (!render.Get("near").IsNull)
        {
            var proto = render.Get("near").AsText();
            var query = _entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            EntityUid? found = null;
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == proto && xform.MapID == _mapId)
                {
                    found = uid;
                    break;
                }
            }
            if (found == null)
                throw new InvalidOperationException($"no {proto} on {path}");
            center = _entMan.System<SharedTransformSystem>().GetWorldPosition(found.Value);
        }
        else
        {
            var at = render.Get("center");
            center = new Vector2((float) at.Index(VgNanoValue.Of(0)).AsNumber(), (float) at.Index(VgNanoValue.Of(1)).AsNumber());
        }

        var tiles = render.Get("tiles").IsNull
            ? new Vector2i(15, 15)
            : new Vector2i((int) render.Get("tiles").Index(VgNanoValue.Of(0)).AsNumber(), (int) render.Get("tiles").Index(VgNanoValue.Of(1)).AsNumber());
        var scale = render.Get("scale").IsNull ? 1 : (int) render.Get("scale").AsNumber();
        Report($"{_name}: centred on {center}");

        var eye = new Robust.Shared.Graphics.Eye
        {
            Position = new MapCoordinates(center, _mapId),
            Zoom = Vector2.One,
            DrawFov = false,
            DrawLight = render.Get("light").Truthy,
        };
        var size = tiles * EyeManager.PixelsPerMeter;
        _viewport = new ScalingViewport
        {
            Eye = eye,
            ViewportSize = size,
            SetSize = size * scale,
            StretchMode = ScalingViewportStretchMode.Nearest,
            RenderScaleMode = ScalingViewportRenderScaleMode.Fixed,
            FixedRenderScale = 1,
        };
        _ui.WindowRoot.AddChild(_viewport);
        LayoutContainer.SetPosition(_viewport, Vector2.Zero);
        _wait = 10; // sprites and tiles settle over a few frames
    }

    /// <summary>
    ///     Entities loaded from a map file on the client start with empty sprites (their layers are only read when the
    ///     component is added, before the map's data is in it), so each gets its prototype's sprite, copied from a
    ///     freshly spawned one.
    /// </summary>
    private void FixSprites()
    {
        var sprites = _entMan.System<SpriteSystem>();
        var templates = new Dictionary<string, EntityUid>();
        var fixedCount = 0;
        var query = _entMan.AllEntityQueryEnumerator<SpriteComponent, MetaDataComponent, TransformComponent>();
        var broken = new List<(EntityUid, string)>();
        while (query.MoveNext(out var uid, out var sprite, out var meta, out var xform))
        {
            if (xform.MapID == _mapId && sprite.AllLayers.Any() == false && meta.EntityPrototype is { } proto)
                broken.Add((uid, proto.ID));
        }
        foreach (var (uid, proto) in broken)
        {
            if (!templates.TryGetValue(proto, out var template))
                templates[proto] = template = _entMan.Spawn(proto, MapCoordinates.Nullspace);
            sprites.CopySprite(template, uid);
            fixedCount++;
        }
        foreach (var template in templates.Values)
        {
            _entMan.DeleteEntity(template);
        }

        Report($"{_name}: gave {fixedCount} map entities their prototype's sprite");
    }

    /// <summary>Clicks the first button whose text is, or else contains, <paramref name="text"/>.</summary>
    private void Press(string text)
    {
        var buttons = OpenWindows().Where(w => !_before.Contains(w)).SelectMany(Descendants).ToList();

        var nano = buttons.OfType<VgNanoButton>().ToList();
        var hit = nano.FirstOrDefault(b => Same(b.Label.Text, text, true)) ?? nano.FirstOrDefault(b => Same(b.Label.Text, text, false));
        if (hit != null && _nano != null)
        {
            _nano.View.Press(hit);
            return;
        }

        Report($"{_name}: no NanoUI button '{text}'");
    }

    private static bool Same(string? label, string text, bool exact)
    {
        if (label == null)
            return false;
        label = label.Trim();
        return exact
            ? string.Equals(label, text.Trim(), StringComparison.OrdinalIgnoreCase)
            : label.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    private IEnumerable<Control> OpenWindows()
    {
        return _ui.WindowRoot.Children.Concat(_ui.PopupRoot.Children).Concat(_ui.ModalRoot.Children)
            .Where(c => c.Visible).ToList();
    }

    protected override void Draw(IRenderHandle handle)
    {
        base.Draw(handle);
        if (_stage != Stage.Capture)
            return;

        _stage = Stage.Saving;
        var shown = OpenWindows().Where(w => !_before.Contains(w)).ToList();
        if (_nano != null)
        {
            foreach (var error in _nano.View.Errors)
            {
                Report($"{_name}: template: {error}");
            }
        }

        if (shown.Count == 0)
        {
            Report($"{_name}: nothing opened");
            _stage = Stage.Next;
            return;
        }

        var background = _current.Get("background").IsNull
            ? Color.Transparent
            : Color.FromHex(_current.Get("background").AsText(), Color.Transparent);

        var shots = new List<(string File, List<Control> Controls)> { ($"{_name}.png", shown) };
        if (shown.Count > 1)
        {
            for (var i = 0; i < shown.Count; i++)
            {
                shots.Add(($"{_name}.{i + 1}.png", new List<Control> { shown[i] }));
            }
        }

        var pending = shots.Count;
        foreach (var (file, controls) in shots)
        {
            var box = UIBox2i.FromDimensions(controls[0].GlobalPixelPosition, controls[0].PixelSize);
            foreach (var control in controls)
            {
                var rect = UIBox2i.FromDimensions(control.GlobalPixelPosition, control.PixelSize);
                box = new UIBox2i(Vector2i.ComponentMin(box.TopLeft, rect.TopLeft), Vector2i.ComponentMax(box.BottomRight, rect.BottomRight));
            }
            var target = _clyde.CreateRenderTarget(box.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "vg-render");
            handle.RenderInRenderTarget(target, () =>
            {
                foreach (var control in controls)
                {
                    _ui.RenderControl(handle, control, control.GlobalPixelPosition - box.TopLeft);
                }
            }, background);

            var path = _outDir / file;
            target.CopyPixelsToMemory<Rgba32>(image =>
            {
                using (var stream = _resources.UserData.Open(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    image.SaveAsPng(stream);
                }
                Report($"{_name}: wrote {path} ({image.Width}x{image.Height})");
                target.Dispose();
                if (--pending == 0)
                    _stage = Stage.Next;
            });
        }
    }

    private void Close()
    {
        foreach (var window in OpenWindows().Where(w => !_before.Contains(w)).ToList())
        {
            if (window is BaseWindow baseWindow)
                baseWindow.Close();
            else
                window.Orphan();
        }
        _nano = null;
        _viewport = null;
    }

    private void Finish()
    {
        _stage = Stage.Done;
        Report("done");
        using (var writer = _resources.UserData.OpenWriteText(_outDir / "report.txt"))
        {
            writer.Write(_report.ToString());
        }
        Visible = false; // not Orphan(): this runs inside the UI's frame update of the root's children
        if (_quit)
            _console.ExecuteCommand("quit");
    }

    private void Report(string line)
    {
        Logger.GetSawmill("vg.render").Info(line); // not Control.Log: its sawmill is the UI's
        _report.AppendLine(line);
    }
}
