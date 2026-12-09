using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Glue;
using Content.Shared._VG.Painting;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._VG.Painting;

/// <summary>
///     vg13 paint and acetone reaction_mob() and reaction_obj().
/// </summary>
public sealed partial class VgPaintSystem
{
    private void InitializeReactions()
    {
        SubscribeLocalEvent<VgBodyComponent, ReactionEntityEvent>(OnMobReaction);
        SubscribeLocalEvent<VgPaintToolComponent, VgItemReactionEvent>(OnToolReaction);
        SubscribeLocalEvent<Content.Shared.Item.ItemComponent, VgItemReactionEvent>(OnItemReaction);
    }

    /// <summary>
    ///     vg13 paint/flax oil reaction_mob(): wet paint on the clothes, hands, feet and what's held. Acetone
    ///     reaction_mob(): paint off what's held and worn, and the mob's colour off.
    /// </summary>
    private void OnMobReaction(Entity<VgBodyComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch)
            return;

        var reagent = args.ReagentQuantity.Reagent;
        if (VgPaint.IsPaint(reagent.Prototype))
        {
            var color = VgPaint.ColorOf(reagent)!.Value;
            PaintPerson(ent, color, null);
            foreach (var held in _hands.EnumerateHeld(ent.Owner))
            {
                PaintItem(held, color);
            }

            return;
        }

        if (reagent.Prototype != VgPaint.Acetone)
            return;

        foreach (var held in _hands.EnumerateHeld(ent.Owner))
        {
            CleanPaint(held);
        }

        var slots = _inventory.GetSlotEnumerator(ent.Owner);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is { } worn)
                CleanPaint(worn);
        }

        CleanPaint(ent);
        RemComp<VgReagentColorComponent>(ent);
    }

    /// <summary>
    ///     vg13 paint reaction_obj(): wet paint on it. Acetone reaction_obj(): the paint and the colour come off.
    /// </summary>
    private void OnItemReaction(Entity<Content.Shared.Item.ItemComponent> ent, ref VgItemReactionEvent args)
    {
        if (args.Method != ReactionMethod.Touch)
            return;

        var reagent = args.ReagentQuantity.Reagent;
        if (VgPaint.IsPaint(reagent.Prototype))
        {
            PaintItem(ent, VgPaint.ColorOf(reagent)!.Value);
        }
        else if (reagent.Prototype == VgPaint.Acetone)
        {
            CleanPaint(ent);
            RemComp<VgReagentColorComponent>(ent);
        }
    }

    /// <summary>
    ///     vg13 painting_brush/paint_roller clean_act(): water and cleaners wash the paint off.
    /// </summary>
    private void OnToolReaction(Entity<VgPaintToolComponent> ent, ref VgItemReactionEvent args)
    {
        if (args.Method == ReactionMethod.Touch && VgGlueSystem.Cleans(args.Reagent.ID))
            Clean(ent);
    }

    /// <summary>
    ///     vg13 clean_blood() of a "wet paint" stain.
    /// </summary>
    public void CleanPaint(EntityUid uid)
    {
        if (TryComp<VgBloodStainedComponent>(uid, out var stain) && stain.Paint)
            RemComp<VgBloodStainedComponent>(uid);
        if (TryComp<Content.Shared._VG.Cleaning.VgTrackBloodComponent>(uid, out var track) && track.Dna.Contains(WetPaint))
            RemComp<Content.Shared._VG.Cleaning.VgTrackBloodComponent>(uid);
    }
}

/// <summary>
///     vg13 paint reaction_turf() on a floor: a whole coat in the paint's colour (nano paint glows). With
///     <see cref="RandomColor"/>, vg13 colorful reagent's: a colour from its random_color_list.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgPaintTileReaction : ITileReaction
{
    [DataField]
    public bool RandomColor;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        Color color;
        if (RandomColor)
        {
            color = IoCManager.Resolve<Robust.Shared.Random.IRobustRandom>().Pick(VgReagentColorSystem.Colors);
        }
        else
        {
            color = VgPaint.ColorOf(new ReagentId(reagent.ID, data)) ?? reagent.SubstanceColor;
        }

        entityManager.System<VgPaintSystem>().CoatFloor(tile, color, reagent.ID == VgPaint.NanoPaint);
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 acetone reaction_turf() and turf clean_act(CLEANLINESS_BLEACH): the paint comes off the floor.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgRemovePaintTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        entityManager.System<VgPaintSystem>().RemoveFloorPaint(tile);
        return FixedPoint2.Zero;
    }
}
