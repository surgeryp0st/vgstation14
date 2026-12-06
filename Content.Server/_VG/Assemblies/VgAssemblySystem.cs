using Content.Server.Wires;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.Popups;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._VG.Assemblies;

/// <summary>Raised on an assembly to activate it (vg13 activate()). Set <see cref="Activated"/> if it did.</summary>
[ByRefEvent]
public record struct VgAssemblyActivateEvent(EntityUid? User)
{
    public bool Handled;
    public bool Activated;
}

/// <summary>Raised on an assembly when a screwdriver secures or unsecures it (vg13 toggle_secure()).</summary>
[ByRefEvent]
public readonly record struct VgAssemblySecuredEvent(bool Secured);

/// <summary>
///     vg13's assembly base (code/modules/assembly/assembly.dm): secured or attachable with a screwdriver, a
///     cooldown between activations, and pulse(), which here pulses the machine wire it's attached to.
/// </summary>
public sealed class VgAssemblySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private WiresSystem _wires = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAssemblyComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgAssemblyComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgAssemblyComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgAssemblyComponent, UseInHandEvent>(OnUseInHand);
    }

    private void OnStartup(Entity<VgAssemblyComponent> ent, ref ComponentStartup args)
    {
        _appearance.SetData(ent, VgAssemblyVisuals.Secured, ent.Comp.Secured);
    }

    private void OnInteractUsing(Entity<VgAssemblyComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, "Screwing"))
            return;
        args.Handled = true;

        var secured = ToggleSecure(ent);
        _vgPopup.Self(args.User, Loc.GetString(secured ? "vg-assembly-ready" : "vg-assembly-attachable",
            ("item", ent.Owner)), null);
    }

    private void OnExamined(Entity<VgAssemblyComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Secured ? "vg-assembly-examine-ready" : "vg-assembly-examine-attachable",
            ("item", ent.Owner)));
    }

    /// <summary>vg13 attack_self(): interact(), which the assembly's own system does; the igniter and voice activate.</summary>
    private void OnUseInHand(Entity<VgAssemblyComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        if (HasComp<VgIgniterAssemblyComponent>(ent) || HasComp<VgVoiceAnalyzerComponent>(ent))
        {
            args.Handled = true;
            Activate(ent, args.User);
        }
    }

    public bool ToggleSecure(Entity<VgAssemblyComponent> ent)
    {
        ent.Comp.Secured = !ent.Comp.Secured;
        Dirty(ent);
        _appearance.SetData(ent, VgAssemblyVisuals.Secured, ent.Comp.Secured);
        var ev = new VgAssemblySecuredEvent(ent.Comp.Secured);
        RaiseLocalEvent(ent, ref ev);
        return ent.Comp.Secured;
    }

    /// <summary>vg13 activate(): what the device does when it's turned on.</summary>
    public bool Activate(EntityUid uid, EntityUid? user = null)
    {
        if (!HasComp<VgAssemblyComponent>(uid))
            return false;
        var ev = new VgAssemblyActivateEvent(user);
        RaiseLocalEvent(uid, ref ev);
        return ev.Activated;
    }

    /// <summary>vg13's base activate(): secured and off cooldown, then starts the cooldown.</summary>
    public bool TryBaseActivate(Entity<VgAssemblyComponent> ent)
    {
        var now = _timing.CurTime;
        if (!ent.Comp.Secured || now < ent.Comp.CooldownEnd)
            return false;
        ent.Comp.CooldownEnd = now + ent.Comp.Cooldown;
        return true;
    }

    public bool OnCooldown(Entity<VgAssemblyComponent> ent) => _timing.CurTime < ent.Comp.CooldownEnd;

    public void StartCooldown(Entity<VgAssemblyComponent> ent, TimeSpan? length = null)
    {
        ent.Comp.CooldownEnd = _timing.CurTime + (length ?? ent.Comp.Cooldown);
    }

    /// <summary>
    ///     vg13 pulse(): the assembly acts on what it's connected to. On a machine's wire, the wire is pulsed as a
    ///     multitool would.
    /// </summary>
    public void Pulse(Entity<VgAssemblyComponent> ent, bool radio = false)
    {
        if (ent.Comp.WiredTo is { } machine && ent.Comp.Wires != VgAssemblyWires.None)
            _wires.VgPulseFromAssembly(machine, ent.Comp.WireId, ent);
    }
}
