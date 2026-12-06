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
    }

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

    public void Render()
    {
        _renderErrors.Clear();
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

        if (node.Has("local"))
        {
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

        OnAction?.Invoke(act, args);
        return true;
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
}
