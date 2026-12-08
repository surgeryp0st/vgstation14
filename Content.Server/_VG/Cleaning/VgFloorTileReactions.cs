using System.Linq;
using Content.Server._VG.Disease;
using Content.Shared._VG.Slip;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cleaning;

// vg13 reaction_turf()s that leave something on the floor. Like vg13's, they don't use up the reagent: every reaction
// of a splash sees all of it, and what's left of a spill is gone anyway (VgFloorSystem.Spill).

/// <summary>
///     vg13 water and lube reaction_turf(): <see cref="MinVolume"/> or more wets the floor for 80 seconds (lube in its
///     own colour).
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgWetTileReaction : ITileReaction
{
    [DataField]
    public VgSlipKind Kind = VgSlipKind.Water;

    [DataField]
    public float MinVolume = 3;

    /// <summary>
    ///     vg13 lube_color: what the wet floor is tinted.
    /// </summary>
    [DataField]
    public Color? Color;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume < MinVolume)
            return FixedPoint2.Zero;

        entityManager.System<VgFloorSystem>().Wet(tile, Kind, color: Color);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 blood reaction_turf(): 3 units or more splatter on the floor (blood_splatter(), large), in the blood's
///     colour and with its DNA.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgBloodTileReaction : ITileReaction
{
    [DataField]
    public float MinVolume = 3;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume < MinVolume)
            return FixedPoint2.Zero;

        var dna = data?.OfType<DnaData>().Select(d => d.DNA);
        var floor = entityManager.System<VgFloorSystem>();
        var splatter = floor.BloodSplatter(tile, reagent.SubstanceColor, dna, large: true);
        entityManager.System<VgDiseaseSystem>().BloodMess(splatter, data);
        floor.MarkBlood(tile);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 reaction_turf()s that leave a mess (vomit, flour): <see cref="MinVolume"/> or more makes one, unless the
///     tile already has one.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgMessTileReaction : ITileReaction
{
    [DataField(required: true)]
    public EntProtoId Mess;

    [DataField]
    public float MinVolume;

    /// <summary>
    ///     vg13 F.color: what the mess is tinted (pancake mix flour).
    /// </summary>
    [DataField]
    public Color? Color;

    /// <summary>
    ///     vg13 !T.has_dense_content(): not under anything solid (salt, pepper).
    /// </summary>
    [DataField]
    public bool NotUnderDense;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume < MinVolume || reactVolume <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var floor = entityManager.System<VgFloorSystem>();
        if (floor.FindMess(tile, Mess) is { } existing)
            floor.Made(existing);
        else if (!NotUnderDense || !floor.HasDenseContent(tile))
            floor.MakeMess(Mess, tile, Color);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 fuel reaction_turf(): liquid fuel on the floor, as much as was spilled, which runs into the next tiles and
///     burns.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgFuelTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        entityManager.System<VgFloorSystem>().AddLiquidFuel(tile, reagent.ID, reactVolume);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 sodium polyacrylate reaction_turf(): soaks up water or lube on the floor, leaving a bit of gel.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgSoakUpTileReaction : ITileReaction
{
    /// <summary>
    ///     Leaves a bit of gel (sodium polyacrylate; vapor salt doesn't).
    /// </summary>
    [DataField]
    public bool Gel = true;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        entityManager.System<VgFloorSystem>().SoakUp(tile, Gel);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 bleach reaction_turf(): washes the blood off everything on the floor (clean_blood()).
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgCleanBloodTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        entityManager.System<VgFloorSystem>().CleanBloodOnTile(tile);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 luminol reaction_turf(): a floor that ever had blood on it glows blue.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgLuminolTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        entityManager.System<VgFloorSystem>().ApplyLuminol(tile);
        return FixedPoint2.Zero;
    }
}
