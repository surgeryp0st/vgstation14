using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13: dough + rolling pin = flat dough.</summary>
public sealed class VgRollableSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgRollableComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<VgRollableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, "Rolling"))
            return;

        args.Handled = true;
        if (_container.IsEntityInContainer(ent))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-dough-need-surface", ("item", ent.Owner)), null, PopupType.Small);
            return;
        }

        Spawn(ent.Comp.Result, Transform(ent).Coordinates);
        _vgPopup.Self(args.User, Loc.GetString("vg-dough-flatten", ("item", ent.Owner)), null, PopupType.Small);
        QueueDel(ent);
    }
}
