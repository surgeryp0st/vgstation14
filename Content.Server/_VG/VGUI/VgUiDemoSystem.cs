using System.IO;
using Content.Shared._VG.VGUI;
using Robust.Shared.ContentPack;

namespace Content.Server._VG.VGUI;

/// <summary>
/// A debug machine for trying VGUI templates in game: its data is a sample file
/// (Resources/_VG/VGUI/samples/&lt;sample&gt;.yml), and an action with a <c>value</c> argument sets the
/// field named after the action, so number, toggle, checkbox and input tags change what's shown.
/// Every action is also shown as <c>lastAction</c> and <c>lastArgs</c>.
/// </summary>
public sealed partial class VgUiDemoSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgUiDemoComponent, VgUiDataEvent>(OnData);
        SubscribeLocalEvent<VgUiDemoComponent, VgUiActionEvent>(OnAction);
    }

    private void OnData(Entity<VgUiDemoComponent> ent, ref VgUiDataEvent args)
    {
        if (ent.Comp.Data == null)
        {
            ent.Comp.Data = new Dictionary<string, VgUiValue>();
            var path = new Robust.Shared.Utility.ResPath($"/_VG/VGUI/samples/{ent.Comp.Sample}.yml");
            if (_resources.TryContentFileRead(path, out var stream))
            {
                using var reader = new StreamReader(stream);
                var sample = VgUiYaml.Parse(reader.ReadToEnd());
                if (sample.Kind == VgUiKind.Map)
                    ent.Comp.Data = new Dictionary<string, VgUiValue>(sample.Fields!);
            }
        }

        args.Data = VgUiValue.Map(new Dictionary<string, VgUiValue>(ent.Comp.Data));
    }

    private void OnAction(Entity<VgUiDemoComponent> ent, ref VgUiActionEvent args)
    {
        ent.Comp.Data ??= new Dictionary<string, VgUiValue>();
        var data = ent.Comp.Data;
        data["lastAction"] = VgUiValue.Of(args.Action);
        var argMap = new Dictionary<string, VgUiValue>();
        foreach (var (k, v) in args.Args)
        {
            argMap[k] = VgUiValue.Of(v);
        }
        data["lastArgs"] = VgUiValue.Map(argMap);

        if (!args.Args.TryGetValue("value", out var text) || args.Action.Length > 64)
            return;

        // Keep the field's kind: numbers stay numbers, bools stay bools.
        var old = data.TryGetValue(args.Action, out var o) ? o : VgUiValue.Null;
        if (old.Kind == VgUiKind.Bool && args.TryGetBool("value", out var b))
            data[args.Action] = VgUiValue.Of(b);
        else if (old.Kind == VgUiKind.Number && args.TryGetFloat("value", out var n))
            data[args.Action] = VgUiValue.Of(n);
        else
            data[args.Action] = VgUiValue.Of(text.Length > 200 ? text[..200] : text);
    }
}
