using System.Linq;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.NanoUI.Templates;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// Draws a NanoUI template with its data, and turns clicks into actions. Used by
/// <see cref="VgNanoWindow"/>.
/// </summary>
public sealed partial class VgNanoView : BoxContainer
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly VgNanoRenderer _renderer;
    private readonly Label _errors = new() { Visible = false, FontColorOverride = VgNanoStyle.Bad };
    private Control? _root;
    private Control? _maskRoot;
    private readonly List<NanoNode> _masks = new();
    private readonly BoxContainer _maskContent = new()
    {
        Orientation = LayoutOrientation.Vertical,
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(16),
    };

    /// <summary>
    /// Where <c>&lt;mask&gt;</c> content is drawn. The window lays it over everything under the title bar; it is only
    /// visible, and only takes clicks, while the template has a mask.
    /// </summary>
    public readonly PanelContainer MaskLayer = new()
    {
        Visible = false,
        MouseFilter = MouseFilterMode.Stop,
        PanelOverride = new Robust.Client.Graphics.StyleBoxFlat { BackgroundColor = new Color(0, 0, 0, 0.82f) },
    };
    private readonly List<string> _renderErrors = new();
    private readonly HashSet<Control> _pending = new();
    private TimeSpan _confirmUntil;

    public string Template = string.Empty;
    public VgNanoValue Data = VgNanoValue.Map(new Dictionary<string, VgNanoValue>());
    public VgNanoStatus Status = VgNanoStatus.Interactive;
    public string Title = string.Empty;
    public string User = string.Empty;

    /// <summary>Client-side state (<c>local.x</c>), kept across updates.</summary>
    public readonly Dictionary<string, VgNanoValue> Locals = new();

    /// <summary>Controls with an <c>id</c> that other tags refer to (a <c>&lt;painting&gt;</c>).</summary>
    public readonly Dictionary<string, Control> Named = new();

    /// <summary>A preview: nothing is sent and only client-side inputs work.</summary>
    public bool Preview;

    /// <summary>The button waiting for its second click (a <c>confirm</c> button).</summary>
    public Control? Confirming { get; private set; }

    /// <summary>An action to send: name and arguments.</summary>
    public event Action<string, Dictionary<string, string>>? OnAction;

    /// <summary>Problems from the last render (template errors, unknown tags and functions).</summary>
    public IReadOnlyList<string> Errors => _renderErrors;

    public bool Interactive => !Preview && Status == VgNanoStatus.Interactive;

    public VgNanoView()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        _renderer = new VgNanoRenderer(this);
        _errors.FontOverride = VgNanoStyle.Font();
        AddChild(_errors);
        MaskLayer.AddChild(_maskContent);
    }

    /// <summary>The renderer met a <c>&lt;mask&gt;</c>.</summary>
    public void AddMask(NanoNode node) => _masks.Add(node);

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _systems.GetEntitySystem<VgNanoTemplateSystem>().TemplatesChanged += Render;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _systems.GetEntitySystem<VgNanoTemplateSystem>().TemplatesChanged -= Render;
    }

    /// <summary>New data or status from the server: buttons stop showing as pending.</summary>
    public void Update(VgNanoValue data, VgNanoStatus status)
    {
        Data = data;
        Status = status;
        _pending.Clear();
        Render();
    }

    /// <summary>The look the window's data asks for with its <c>theme</c> value.</summary>
    public VgNanoTheme Theme { get; private set; } = VgNanoTheme.Default;

    public void Render()
    {
        Theme = VgNanoTheme.Get(Data.Kind == VgNanoKind.Map ? Data.Get("theme").AsText() : null);
        VgNanoStyle.Current = Theme;
        try
        {
            RenderThemed();
        }
        finally
        {
            VgNanoStyle.Current = VgNanoTheme.Default;
        }
    }

    private void RenderThemed()
    {
        _renderErrors.Clear();
        _masks.Clear();
        var templates = _systems.GetEntitySystem<VgNanoTemplateSystem>();
        var context = new NanoContext
        {
            Ui = VgNanoValue.Map(new Dictionary<string, VgNanoValue>
            {
                ["status"] = VgNanoValue.Of((int) Status),
                ["title"] = VgNanoValue.Of(Title),
                ["user"] = VgNanoValue.Of(User),
                ["interactive"] = VgNanoValue.Of(Interactive),
            }),
            Locals = Locals,
            Resolve = name => templates.Get(name).Template,
        };

        List<NanoNode> nodes;
        var (template, error) = templates.Get(Template);
        if (template == null)
        {
            nodes = new List<NanoNode>();
            _renderErrors.Add(error ?? $"no template '{Template}'");
        }
        else
        {
            try
            {
                nodes = template.Evaluate(Data, context);
            }
            catch (Exception e)
            {
                nodes = new List<NanoNode>();
                _renderErrors.Add($"{Template}: {e.Message}");
            }
        }
        _renderErrors.AddRange(context.Errors.Select(e => $"{Template}: {e}"));

        var built = _renderer.Block(nodes, VgNanoTextStyle.Body, _root);
        if (built != _root)
        {
            _root?.Orphan();
            _root = built;
            AddChild(built);
        }

        MaskLayer.Visible = _masks.Count > 0;
        if (_masks.Count > 0)
        {
            var width = _masks[0].Has("width") ? (float) _masks[0].AttrNumber("width", 0) : 0;
            _maskContent.SetWidth = width > 0 ? width : float.NaN;
            var mask = _renderer.Block(_masks.SelectMany(m => m.Children).ToList(), VgNanoTextStyle.Body, _maskRoot);
            if (mask != _maskRoot)
            {
                _maskRoot?.Orphan();
                _maskRoot = mask;
                _maskContent.AddChild(mask);
            }
        }

        _errors.Text = string.Join("\n", _renderErrors);
        _errors.Visible = _renderErrors.Count > 0;
    }

    public void Error(string message)
    {
        if (_renderErrors.Count < 20 && !_renderErrors.Contains(message))
            _renderErrors.Add(message);
    }

    public bool IsPending(Control control) => _pending.Contains(control);

    public void SetLocal(string name, VgNanoValue value)
    {
        if (name.Length == 0)
            return;
        Locals[name] = value;
        Render();
    }

    /// <summary>A button was clicked: set its client-side state, or send its action.</summary>
    public void Press(VgNanoButton button)
    {
        var node = button.Node;
        if (node == null)
            return;

        if (node.Has("choose"))
        {
            Choose(node);
            return;
        }

        if (node.Has("local"))
        {
            // With an act too, the action goes out and the state changes with it (a pick from a list that closes it).
            if (node.Has("act"))
                SendAction(node, null);
            SetLocal(node.AttrText("local"), node.Has("value") ? node.Attr("value") : VgNanoValue.True);
            return;
        }

        if (node.Has("confirm") && Confirming != button)
        {
            Confirming = button;
            _confirmUntil = _timing.RealTime + TimeSpan.FromSeconds(3);
            Render();
            return;
        }

        Confirming = null;
        if (SendAction(node, null))
        {
            _pending.Add(button);
            button.Pending = true;
        }
    }

    /// <summary>
    /// Sends a tag's action with its <c>args</c> map, its <c>arg-*</c> attributes and <paramref name="extra"/>.
    /// Without <c>act</c>, the action is the <c>args</c> map's first key (vg13's <c>helper.link</c> params).
    /// </summary>
    public bool SendAction(NanoNode node, Dictionary<string, string>? extra)
    {
        if (!Interactive)
            return false;

        var args = new Dictionary<string, string>();
        var act = node.AttrText("act");
        if (node.Attr("args") is { Kind: VgNanoKind.Map, Fields: { } fields })
        {
            foreach (var (key, value) in fields)
            {
                if (act.Length == 0)
                    act = key;
                args[key] = value.AsText();
            }
        }
        if (act.Length == 0)
            return false;

        foreach (var (key, value) in node.Attrs)
        {
            if (key.StartsWith("arg-") && key.Length > 4)
                args[key[4..]] = value.AsText();
        }
        if (extra != null)
        {
            foreach (var (k, v) in extra)
            {
                args[k] = v;
            }
        }

        // include="id": a control's own arguments go with it (a painting's pixels with its save button).
        if (node.Has("include") && Named.TryGetValue(node.AttrText("include"), out var included) && included is IVgNanoArgs source)
            source.AddArgs(args);

        OnAction?.Invoke(act, args);
        return true;
    }

    /// <summary>Sends an action that is not a tag's own (a picture of a canvas).</summary>
    public void SendAction(string act, Dictionary<string, string> args)
    {
        if (Interactive)
            OnAction?.Invoke(act, args);
    }

    public void SendNumber(NanoNode? node, double value)
    {
        if (node == null)
            return;
        var min = node.AttrNumber("min", double.NegativeInfinity);
        var max = node.AttrNumber("max", double.PositiveInfinity);
        value = Math.Clamp(value, min, max);
        SendAction(node, new Dictionary<string, string> { ["value"] = VgNanoValue.FormatNumber(value) });
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Confirming != null && _timing.RealTime > _confirmUntil)
        {
            Confirming = null;
            Render();
        }
    }

    /// <summary>
    ///     A button with <c>choose="local"</c> asks, as vg13's <c>input() as anything in list</c> does, which of its
    ///     <c>options</c> (strings, or maps of value and text) to set that local to; <c>prompt</c> is the question.
    /// </summary>
    private void Choose(NanoNode node)
    {
        var values = new List<VgNanoValue>();
        var texts = new List<string>();
        var options = node.Attr("options");
        foreach (var item in options.Kind == VgNanoKind.List ? options.Items! : new List<VgNanoValue>())
        {
            var map = item.Kind == VgNanoKind.Map;
            var value = map ? item.Get("value") : item;
            values.Add(value);
            texts.Add(map && !item.Get("text").IsNull ? item.Get("text").AsText() : value.AsText());
        }

        var local = node.AttrText("choose");
        var current = Locals.TryGetValue(local, out var now) ? now.AsText() : node.AttrText("value");
        var window = new VgInputListWindow(Title, node.AttrText("prompt"), texts, values.FindIndex(v => v.AsText() == current),
            index => SetLocal(local, values[index]));
        window.OpenCentered();
    }
}

/// <summary>A control whose state goes with an action that names it in <c>include</c>.</summary>
public interface IVgNanoArgs
{
    void AddArgs(Dictionary<string, string> args);

}
