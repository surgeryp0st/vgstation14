using Content.Server._VG.Construction;
using System.Linq;
using Content.Server._VG.Construction;
using Content.Server.Construction.Components;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Construction.Components;
using Content.Shared.Interaction;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Containers;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 machine parts: a machine's component_parts are the stock parts in its part container. Whenever they change
///     the machine gets a <see cref="VgRefreshPartsEvent"/> (vg13 RefreshParts()) and reads the ratings from here. Also
///     the RPED (vg13 exchange_parts()).
/// </summary>
public sealed class VgMachinePartsSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgFrameSystem _frames = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MachineComponent, EntInsertedIntoContainerMessage>(OnPartsChanged);
        SubscribeLocalEvent<MachineComponent, EntRemovedFromContainerMessage>(OnPartsChanged);
        SubscribeLocalEvent<VgPartReplacerComponent, BeforeRangedInteractEvent>(OnReplacerInteract); // before the machine's own storage or UI takes the click
    }

    private void OnPartsChanged(EntityUid uid, MachineComponent comp, ContainerModifiedMessage args)
    {
        if (args.Container.ID != MachineFrameComponent.PartContainerName || TerminatingOrDeleted(uid))
            return;
        Refresh(uid);
    }

    /// <summary>vg13 RefreshParts().</summary>
    public void Refresh(EntityUid uid)
    {
        var ev = new VgRefreshPartsEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>The machine's stock parts (vg13 component_parts, less the board).</summary>
    public IEnumerable<Entity<VgStockPartComponent>> Parts(EntityUid uid)
    {
        if (!_container.TryGetContainer(uid, MachineFrameComponent.PartContainerName, out var parts))
            yield break;
        foreach (var part in parts.ContainedEntities)
        {
            if (TryComp<VgStockPartComponent>(part, out var stock))
                yield return (part, stock);
        }
    }

    /// <summary>vg13 <c>for(var/obj/item/weapon/stock_parts/X/P in component_parts) T += P.rating</c>.</summary>
    public int Sum(EntityUid uid, VgPartKind kind)
    {
        return Parts(uid).Where(p => p.Comp.Kind == kind).Sum(p => p.Comp.Rating);
    }

    /// <summary>vg13 <c>T += P.rating - 1</c>: 0 with basic parts.</summary>
    public int SumAboveBasic(EntityUid uid, VgPartKind kind)
    {
        return Parts(uid).Where(p => p.Comp.Kind == kind).Sum(p => p.Comp.Rating - 1);
    }

    public int Count(EntityUid uid, VgPartKind kind)
    {
        return Parts(uid).Count(p => p.Comp.Kind == kind);
    }

    private void OnReplacerInteract(Entity<VgPartReplacerComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryComp<MachineComponent>(target, out var machine))
            return;
        args.Handled = true;
        Exchange(ent, target, machine, args.User);
    }

    /// <summary>
    ///     vg13 exchange_parts(): with the panel open (or a bluespace RPED), each part is swapped for the best-rated
    ///     better part of its kind in the RPED. Nothing swapped, it lists the machine's parts.
    /// </summary>
    public bool Exchange(Entity<VgPartReplacerComponent> rped, EntityUid target, MachineComponent machine, EntityUid user)
    {
        var replaced = false;
        var open = _frames.PanelOpen(target);
        if ((open || rped.Comp.Bluespace) && TryComp<StorageComponent>(rped, out var storage))
        {
            foreach (var old in Parts(target).ToList())
            {
                var best = storage.Container.ContainedEntities
                    .Select(e => (Uid: e, Part: CompOrNull<VgStockPartComponent>(e)))
                    .Where(p => p.Part != null && p.Part.Kind == old.Comp.Kind && p.Part.Rating > old.Comp.Rating)
                    .OrderByDescending(p => p.Part!.Rating)
                    .Select(p => (EntityUid?) p.Uid)
                    .FirstOrDefault();
                if (best is not { } better)
                    continue;

                if (!_container.Remove(better, storage.Container) ||
                    !_container.Remove(old.Owner, machine.PartContainer))
                    continue;
                _container.Insert(better, machine.PartContainer);
                if (!_storage.Insert(rped, old.Owner, out _, user: user, storageComp: storage, playSound: false))
                    Transform(old.Owner).Coordinates = Transform(target).Coordinates;
                _vgPopup.Self(user, Loc.GetString("vg-rped-replaced", ("old", old.Owner), ("new", better)), null, Shared.Popups.PopupType.Small);
                replaced = true;
            }
        }

        if (replaced)
        {
            _audio.PlayPvs(rped.Comp.Sound, rped);
            return true;
        }

        var names = string.Join(", ", Parts(target).Select(p => Name(p.Owner)));
        _vgPopup.Self(user, Loc.GetString("vg-rped-detected", ("parts", names)), null, Shared.Popups.PopupType.Small);
        return true;
    }
}
