using Content.Shared._VG.Popups;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     vg13 /obj/item/tool/FixOVein/clot, the capillary laying operation tool: a fixOVein that also holds up to 5 units
///     of biofoam, made from bruise packs (1 each) or an advanced trauma kit (fills it), injected by the injectfoam
///     surgery step.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgClotComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Foam;

    [DataField]
    public int MaxFoam = 5;

    /// <summary>
    ///     vg13's sharpened tip: set to inject biofoam (only shows on the sprite; the step takes the foam either way).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Injecting;

    [DataField]
    public ProtoId<StackPrototype> BruisePack = "VgBruisePack";

    [DataField]
    public ProtoId<StackPrototype> AdvancedTraumaKit = "VgAdvancedTraumaKit";
}

[Serializable, NetSerializable]
public enum VgClotVisuals : byte
{
    Injecting,
}

public sealed class VgClotSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgClotComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgClotComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgClotComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnExamined(Entity<VgClotComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-clot-examine", ("tool", ent.Owner), ("foam", ent.Comp.Foam)));
    }

    /// <summary>
    ///     vg13 attack_self(): with biofoam in it, switches the tip between repairing veins and injecting.
    /// </summary>
    private void OnUseInHand(Entity<VgClotComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.Foam <= 0)
        {
            _popup.Self(args.User, Loc.GetString("vg-clot-needs-foam", ("tool", ent.Owner)), args.User);
            return;
        }

        SetInjecting(ent, !ent.Comp.Injecting);
        _popup.Self(args.User,
            Loc.GetString(ent.Comp.Injecting ? "vg-clot-tip-inject" : "vg-clot-tip-repair", ("tool", ent.Owner)),
            args.User);
    }

    /// <summary>
    ///     vg13 attackby(): a bruise pack adds a unit of biofoam, an advanced trauma kit fills it.
    /// </summary>
    private void OnInteractUsing(Entity<VgClotComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack))
            return;

        var bruise = stack.StackTypeId == ent.Comp.BruisePack;
        var kit = stack.StackTypeId == ent.Comp.AdvancedTraumaKit;
        if (!bruise && !kit)
            return;

        args.Handled = true;
        if (ent.Comp.Foam >= ent.Comp.MaxFoam)
        {
            _popup.Self(args.User, Loc.GetString("vg-clot-full", ("tool", ent.Owner)), args.User);
            return;
        }

        ent.Comp.Foam = bruise ? ent.Comp.Foam + 1 : ent.Comp.MaxFoam;
        Dirty(ent);
        _stack.TryUse((args.Used, stack), 1);
        _popup.Self(args.User, Loc.GetString("vg-clot-insert", ("item", args.Used), ("tool", ent.Owner)), args.User);
    }

    /// <summary>
    ///     After injectfoam: no biofoam left, and the tip back to vein repair.
    /// </summary>
    public void Empty(Entity<VgClotComponent> ent)
    {
        ent.Comp.Foam = 0;
        SetInjecting(ent, false);
    }

    private void SetInjecting(Entity<VgClotComponent> ent, bool injecting)
    {
        ent.Comp.Injecting = injecting;
        Dirty(ent);
        _appearance.SetData(ent, VgClotVisuals.Injecting, injecting);
    }
}
