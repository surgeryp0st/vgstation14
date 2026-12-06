using System.IO;
using Content.Shared._VG.NanoUI;
using Robust.Shared.ContentPack;

namespace Content.Server._VG.NanoUI;

/// <summary>
/// A debug machine for trying NanoUI templates in game: its data is a sample file
/// (Resources/_VG/NanoUI/samples/&lt;sample&gt;.yml), and an action with a <c>value</c> argument sets the
/// field named after the action, so number, toggle, checkbox and input tags change what's shown.
/// Every action is also shown as <c>lastAction</c> and <c>lastArgs</c>.
/// </summary>
public sealed partial class VgNanoDemoSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgNanoDemoComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgNanoDemoComponent, VgNanoActionEvent>(OnAction);
    }

    private void OnData(Entity<VgNanoDemoComponent> ent, ref VgNanoDataEvent args)
    {
        if (ent.Comp.Data == null)
        {
            ent.Comp.Data = new Dictionary<string, VgNanoValue>();
            var path = new Robust.Shared.Utility.ResPath($"/_VG/NanoUI/samples/{ent.Comp.Sample}.yml");
            if (_resources.TryContentFileRead(path, out var stream))
            {
                using var reader = new StreamReader(stream);
                var sample = VgNanoYaml.Parse(reader.ReadToEnd());
                if (sample.Kind == VgNanoKind.Map)
                    ent.Comp.Data = new Dictionary<string, VgNanoValue>(sample.Fields!);
            }
        }

        args.Data = VgNanoValue.Map(new Dictionary<string, VgNanoValue>(ent.Comp.Data));
    }

    private void OnAction(Entity<VgNanoDemoComponent> ent, ref VgNanoActionEvent args)
    {
        ent.Comp.Data ??= new Dictionary<string, VgNanoValue>();
        var data = ent.Comp.Data;
        data["lastAction"] = VgNanoValue.Of(args.Action);
        var argMap = new Dictionary<string, VgNanoValue>();
        foreach (var (k, v) in args.Args)
        {
            argMap[k] = VgNanoValue.Of(v);
        }
        data["lastArgs"] = VgNanoValue.Map(argMap);

        if (!args.Args.TryGetValue("value", out var text) || args.Action.Length > 64)
            return;

        // Keep the field's kind: numbers stay numbers, bools stay bools.
        var old = data.TryGetValue(args.Action, out var o) ? o : VgNanoValue.Null;
        if (old.Kind == VgNanoKind.Bool && args.TryGetBool("value", out var b))
            data[args.Action] = VgNanoValue.Of(b);
        else if (old.Kind == VgNanoKind.Number && args.TryGetFloat("value", out var n))
            data[args.Action] = VgNanoValue.Of(n);
        else
            data[args.Action] = VgNanoValue.Of(text.Length > 200 ? text[..200] : text);
    }
}
