using Content.Shared.Kitchen.Components;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Kitchen;

/// <summary>
/// /vg/: plant bags (and other dumpable storage) empty grindable items into the reagent grinder on left click,
/// up to the grinder's capacity.
/// </summary>
public sealed partial class VgGrinderDumpSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedReagentGrinderSystem _grinder = default!;

    [SubscribeLocalEvent]
    private void OnGetDumpableVerb(Entity<ReagentGrinderComponent> ent, ref GetDumpableVerbEvent args)
    {
        args.Verb = Loc.GetString("vg-grinder-dump-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnDump(Entity<ReagentGrinderComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_grinder.IsActive(ent.AsNullable()))
            return;

        var inserted = 0;
        if (TryComp<VgGrinderComponent>(ent, out var vg))
        {
            // vg13: a bag fills the grinder to the brim, with whatever vg13 can refine.
            foreach (var item in args.DumpQueue)
            {
                if (EntityManager.System<VgGrinderSystem>().TryInsert(ent, item, args.User, fromBag: true))
                    inserted++;
            }

            if (inserted > 0)
                args.PlaySound = true;
            if (inserted < args.DumpQueue.Count)
                _popup.PopupEntity(Loc.GetString("vg-grinder-dump-full", ("machine", ent.Owner)), ent, args.User);

            return;
        }

        foreach (var item in args.DumpQueue)
        {
            if (ent.Comp.InputContainer.ContainedEntities.Count >= ent.Comp.StorageMaxEntities)
                break;

            // Same rule as inserting by hand: only things that can be ground or juiced.
            if (!HasComp<ExtractableComponent>(item))
                continue;

            if (_container.Insert(item, ent.Comp.InputContainer))
                inserted++;
        }

        if (inserted > 0)
            args.PlaySound = true;

        if (ent.Comp.InputContainer.ContainedEntities.Count >= ent.Comp.StorageMaxEntities)
            _popup.PopupEntity(Loc.GetString("vg-grinder-dump-full", ("machine", ent.Owner)), ent, args.User);
    }
}
