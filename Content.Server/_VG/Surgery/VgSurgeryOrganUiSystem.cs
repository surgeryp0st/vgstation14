using Content.Server._VG.VGUI;
using Content.Shared._VG.Body;
using Content.Shared._VG.Surgery;
using Content.Shared._VG.Surgery.Steps;
using Content.Shared._VG.VGUI;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Surgery;

/// <summary>
///     vg13 surgery's input() list of organs (surgery_organ.vgui), opened on the patient for the surgeon whose step
///     needs one picked.
/// </summary>
public sealed class VgSurgeryOrganUiSystem : EntitySystem
{
    public const string Template = "surgery_organ";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VgSurgerySystem _surgery = default!;
    [Dependency] private VgUiSystem _vgui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBodyComponent, VgSurgeryAskOrganEvent>(OnAsk);
        SubscribeLocalEvent<VgBodyComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgBodyComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private void OnAsk(Entity<VgBodyComponent> ent, ref VgSurgeryAskOrganEvent args)
    {
        _vgui.Open(ent, args.Surgeon, new VgUiWindowSpec(Template, Name(ent), 300, 240));
    }

    private void OnVgUiData(Entity<VgBodyComponent> ent, ref VgUiDataEvent args)
    {
        if (args.Template != Template)
            return;

        var step = "";
        if (TryComp<VgSurgeryChoiceComponent>(args.Actor, out var choice) && _proto.TryIndex<VgSurgeryStepPrototype>(choice.Step, out var proto))
        {
            step = proto.Step switch
            {
                VgDetachOrganStep => "detach",
                VgRemoveOrganStep => "remove",
                _ => "attach",
            };
        }

        var organs = new List<object>();
        foreach (var organ in _surgery.PendingOrganChoices(args.Actor))
        {
            organs.Add(new { organ.Id, Name = Loc.GetString(organ.Name) });
        }

        args.Data = new { Step = step, Organs = organs };
    }

    private void OnVgUiAction(Entity<VgBodyComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Template != Template || args.Action != "organ" || !args.TryGetString("id", out var organ))
            return;
        args.NoUpdate = true;
        _surgery.ChooseOrgan(ent, args.Actor, organ);
    }
}
