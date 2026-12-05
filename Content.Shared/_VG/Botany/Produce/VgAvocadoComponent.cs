using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Popups;
using Content.Shared.Nutrition;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Botany.Produce;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/snacks/grown/avocado: a whole avocado or a half with its pit in
///     can't be eaten (<see cref="CantEat"/>); a blade halves a whole one, and takes the pit out of a half.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgAvocadoComponent : Component
{
    /// <summary>vg13 cut: a half.</summary>
    [DataField]
    public bool Cut;

    /// <summary>A half with the pit still in (vg13 cut with a cant_eat_msg); a whole avocado has it too.</summary>
    [DataField]
    public bool Pit = true;

    /// <summary>vg13 cant_eat_msg: the whole one's skin, or a half's pit.</summary>
    public LocId? CantEat => !Cut ? "vg-avocado-skin" : Pit ? "vg-avocado-pit" : null;

    /// <summary>The line the pit grows (vg13 mypit.seed = seed): a roundstart line's prototype, or a new line's data.</summary>
    [ViewVariables]
    public ProtoId<VgSeedPrototype>? PitSeed;

    [ViewVariables]
    public VgSeedData? PitData;
}

/// <summary>vg13 avocado can_consume().</summary>
public sealed class VgAvocadoSystem : EntitySystem
{
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAvocadoComponent, EdibleEvent>(OnEdible);
    }

    private void OnEdible(Entity<VgAvocadoComponent> ent, ref EdibleEvent args)
    {
        if (args.Cancelled || ent.Comp.CantEat is not { } message)
            return;
        args.Cancelled = true;
        _vgPopup.Self(args.User, Loc.GetString(message, ("food", ent.Owner)), args.User);
    }
}
