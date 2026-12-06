using Content.Server._VG.Assemblies;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Wires;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wires;
using Robust.Shared.Containers;

namespace Content.Server.Wires;

/// <summary>
///     vg13's assemblies on wires (code/datums/wires/wires.dm Attach/Detach/Pulse/SignalIndex): each wire in the
///     window has an attach button; an assembly attached to a wire pulses it when it goes off, and a machine can set
///     off the assembly on one of its wires (the airlock's On Open wire).
/// </summary>
public sealed partial class WiresSystem
{
    [Dependency] private SharedContainerSystem _vgContainer = default!;
    [Dependency] private SharedHandsSystem _vgHands = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private void VgInitialize()
    {
        SubscribeLocalEvent<WiresComponent, VgWireAssemblyMessage>(OnVgAssemblyMessage);
        SubscribeLocalEvent<VgWireAssembliesComponent, EntRemovedFromContainerMessage>(OnVgAssemblyRemoved);
    }

    /// <summary>The prototype of the assembly on a wire, for the window.</summary>
    private string? VgAssemblyProto(EntityUid uid, int wireId)
    {
        if (!TryComp(uid, out VgWireAssembliesComponent? comp) || !comp.Attached.TryGetValue(wireId, out var asm))
            return null;
        return MetaData(asm).EntityPrototype?.ID;
    }

    /// <summary>vg13 Topic() href "attach": detach what's there into the user's hands, or attach the held assembly.</summary>
    private void OnVgAssemblyMessage(EntityUid uid, WiresComponent wires, VgWireAssemblyMessage args)
    {
        var user = args.Actor;
        if (!_interactionSystem.InRangeUnobstructed(user, uid))
        {
            _popupSystem.PopupEntity(Loc.GetString("wires-component-ui-on-receive-message-cannot-reach"), uid, user);
            return;
        }

        if (TryGetWire(uid, args.Id, wires) is not { } wire)
            return;

        var comp = EnsureComp<VgWireAssembliesComponent>(uid);
        if (comp.Attached.TryGetValue(wire.Id, out var attached))
        {
            var detached = VgDetach((uid, comp), wire.Id);
            if (detached != null)
                _vgHands.PickupOrDrop(user, attached);
            return;
        }

        _vgHands.TryGetActiveItem(user, out var held);
        if (held is not { } item || !TryComp(item, out VgAssemblyComponent? asm))
        {
            _vgPopup.Self(user, Loc.GetString("vg-wire-assembly-need"), null);
            return;
        }

        if (!_vgHands.TryDrop(user, item))
            return;
        VgAttach((uid, comp), wire.Id, (item, asm));
    }

    public bool VgAttach(Entity<VgWireAssembliesComponent> ent, int wireId, Entity<VgAssemblyComponent> asm)
    {
        if (ent.Comp.Attached.ContainsKey(wireId))
            return false;
        var container = _vgContainer.EnsureContainer<Container>(ent, VgWireAssembliesComponent.ContainerId);
        if (!_vgContainer.Insert(asm.Owner, container))
            return false;
        ent.Comp.Attached[wireId] = asm;
        asm.Comp.WiredTo = ent;
        asm.Comp.WireId = wireId;
        UpdateUserInterface(ent);
        return true;
    }

    public EntityUid? VgDetach(Entity<VgWireAssembliesComponent> ent, int wireId)
    {
        if (!ent.Comp.Attached.TryGetValue(wireId, out var asm))
            return null;
        if (!_vgContainer.TryGetContainer(ent, VgWireAssembliesComponent.ContainerId, out var container)
            || !_vgContainer.Remove(asm, container))
            return null;
        return asm;
    }

    /// <summary>Taken out any way (detached, or the machine destroyed): it's no longer on the wire.</summary>
    private void OnVgAssemblyRemoved(Entity<VgWireAssembliesComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != VgWireAssembliesComponent.ContainerId)
            return;
        foreach (var (id, asm) in ent.Comp.Attached)
        {
            if (asm != args.Entity)
                continue;
            ent.Comp.Attached.Remove(id);
            break;
        }
        if (TryComp(args.Entity, out VgAssemblyComponent? comp))
            comp.WiredTo = null;
        if (!TerminatingOrDeleted(ent))
            UpdateUserInterface(ent);
    }

    /// <summary>vg13 Pulse(S): the assembly on a wire pulses it, unless it's cut.</summary>
    public void VgPulseFromAssembly(EntityUid uid, int wireId, EntityUid assembly)
    {
        if (!TryComp(uid, out WiresComponent? wires) || TryGetWire(uid, wireId, wires) is not { } wire || wire.IsCut)
            return;
        wire.Action?.Pulse(assembly, wire);
        wire.Action?.Update(wire);
        UpdateUserInterface(uid, wires);
    }

    /// <summary>vg13 SignalIndex(): sets off the assembly on the first whole wire that matches.</summary>
    public void VgSignalWire(EntityUid uid, Func<Wire, bool> which)
    {
        if (!TryComp(uid, out WiresComponent? wires) || !TryComp(uid, out VgWireAssembliesComponent? comp))
            return;
        foreach (var wire in wires.WiresList)
        {
            if (wire.IsCut || !which(wire) || !comp.Attached.TryGetValue(wire.Id, out var asm))
                continue;
            EntityManager.System<VgAssemblySystem>().Activate(asm);
            return;
        }
    }
}
