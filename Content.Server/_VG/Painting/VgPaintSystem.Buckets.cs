using Content.Shared._VG.Objects;
using Content.Shared._VG.Painting;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Throwing;
using Robust.Shared.Random;

namespace Content.Server._VG.Painting;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/glass/metal_bucket (paint_bucket.dm).
/// </summary>
public sealed partial class VgPaintSystem
{
    public const string BucketSolution = "drink";

    /// <summary>How many splotches a bucket keeps; vg13 blends them into its icon without end.</summary>
    private const int MaxSpots = 24;

    private void InitializeBuckets()
    {
        SubscribeLocalEvent<VgPaintBucketComponent, MapInitEvent>(OnBucketMapInit);
        SubscribeLocalEvent<VgPaintBucketComponent, SolutionChangedEvent>(OnBucketSolutionChanged);
        SubscribeLocalEvent<VgPaintBucketComponent, GotEquippedHandEvent>((uid, comp, _) => MaybeSpot((uid, comp), 10));
        SubscribeLocalEvent<VgPaintBucketComponent, GotUnequippedHandEvent>((uid, comp, _) => MaybeSpot((uid, comp), 10));
        SubscribeLocalEvent<VgPaintBucketComponent, InteractUsingEvent>((uid, comp, _) => MaybeSpot((uid, comp), 10));
        SubscribeLocalEvent<VgPaintBucketComponent, ThrownEvent>(OnBucketThrown);
        SubscribeLocalEvent<VgPaintBucketComponent, VgThrownImpactedEvent>(OnBucketImpacted);
        SubscribeLocalEvent<VgPaintBucketComponent, LandEvent>(OnBucketLand);
    }

    /// <summary>
    ///     vg13 metal_bucket/paint/filled New(): a bucket full of paint of its colour (or, for /random, any of
    ///     colors_all).
    /// </summary>
    private void OnBucketMapInit(Entity<VgPaintBucketComponent> ent, ref MapInitEvent args)
    {
        var color = ent.Comp.Fill;
        if (ent.Comp.RandomFill && _proto.TryIndex<VgPaintColorsPrototype>("Default", out var names) && names.Colors.Count > 0)
            color = Color.FromHex(_random.Pick(names.Colors.Keys));

        if (color is not { } fill || !_solutions.TryGetSolution(ent.Owner, BucketSolution, out var soln))
            return;

        var space = soln.Value.Comp.Solution.AvailableVolume;
        _solutions.TryAddReagent(soln.Value, new Content.Shared.Chemistry.Reagent.ReagentQuantity(VgPaint.With(ent.Comp.FillReagent, fill), space), out _);
    }

    /// <summary>
    ///     vg13 on_reagent_change(): named after the colour of its pigments.
    /// </summary>
    private void OnBucketSolutionChanged(Entity<VgPaintBucketComponent> ent, ref SolutionChangedEvent args)
    {
        if (args.Solution.Comp.Solution is not { } solution || TerminatingOrDeleted(ent))
            return;

        Color? inside = solution.Volume > 0 && VgPaint.MixColor(solution.Contents, _proto, pigmentsOnly: false) is { } mix
            ? mix.WithAlpha(VgPaint.MixAlpha(solution.Contents) / 255f)
            : null;
        if (ent.Comp.Inside != inside)
        {
            ent.Comp.Inside = inside;
            Dirty(ent);
        }

        var baseName = Loc.GetString(ent.Comp.NameBase);
        if (VgPaint.PigmentColor(solution, _proto) is { } pigments)
        {
            if (ent.Comp.Pigments != pigments || MetaData(ent).EntityName == baseName)
            {
                ent.Comp.Pigments = pigments;
                Dirty(ent);
                _metaData.SetEntityName(ent, Loc.GetString("vg-paint-bucket-named", ("base", baseName), ("color", ColorName(pigments))));
            }
        }
        else if (MetaData(ent).EntityName != baseName)
        {
            _metaData.SetEntityName(ent, baseName);
        }
    }

    /// <summary>
    ///     vg13 get_paint_name(): the colour's name in colors_all, else its hex code.
    /// </summary>
    public string ColorName(Color color)
    {
        var hex = color.ToHexNoAlpha().ToUpperInvariant();
        return _proto.TryIndex<VgPaintColorsPrototype>("Default", out var names) && names.Colors.TryGetValue(hex, out var name)
            ? name
            : hex;
    }

    private void MaybeSpot(Entity<VgPaintBucketComponent> ent, int chance)
    {
        if (_random.Prob(chance / 100f))
            AddSpots(ent, 1);
    }

    /// <summary>
    ///     vg13 add_spots(): handling an open bucket of paint gets splotches of it on the outside.
    /// </summary>
    public void AddSpots(Entity<VgPaintBucketComponent> ent, int count, Color? color = null)
    {
        if (_openable.IsClosed(ent) || !_solutions.TryGetSolution(ent.Owner, BucketSolution, out _, out var solution))
            return;

        if ((color ?? VgPaint.PigmentColor(solution, _proto)) is not { } spot)
            return;

        for (var i = 0; i < count; i++)
        {
            ent.Comp.Spots.Add(new VgPaintSpot(_random.Next(1, 5), spot));
        }

        if (ent.Comp.Spots.Count > MaxSpots)
            ent.Comp.Spots.RemoveRange(0, ent.Comp.Spots.Count - MaxSpots);
        Dirty(ent);
    }

    private void OnBucketThrown(Entity<VgPaintBucketComponent> ent, ref ThrownEvent args)
    {
        AddSpots(ent, 2);
        _splattered.Remove(ent);
    }

    private readonly HashSet<EntityUid> _splattered = new();

    private void OnBucketImpacted(Entity<VgPaintBucketComponent> ent, ref VgThrownImpactedEvent args)
    {
        Splatter(ent);
    }

    private void OnBucketLand(Entity<VgPaintBucketComponent> ent, ref LandEvent args)
    {
        Splatter(ent);
    }

    /// <summary>
    ///     vg13 metal_bucket/throw_impact(): an open bucket of paint splatters where it lands, and the splatter is
    ///     wet for a while.
    /// </summary>
    private void Splatter(Entity<VgPaintBucketComponent> ent)
    {
        if (!_splattered.Add(ent) || _openable.IsClosed(ent) ||
            !_solutions.TryGetSolution(ent.Owner, BucketSolution, out var soln, out var solution) ||
            VgPaint.PigmentColor(solution, _proto) is not { } pigments ||
            !_floor.TryFloor(Transform(ent).Coordinates, out var tile))
        {
            return;
        }

        var alpha = VgPaint.MixAlpha(solution.Contents) / 255f;
        var nano = VgPaint.MaxLight(solution) == VgPaintLight.Full;
        var dna = new HashSet<string>();
        foreach (var (reagent, _) in solution.Contents)
        {
            if (reagent.Prototype != VgPaint.Blood)
                continue;
            foreach (var data in reagent.Data ?? [])
            {
                if (data is Content.Shared.Chemistry.Reagent.DnaData blood)
                    dna.Add(blood.DNA);
            }
        }

        var color = pigments.WithAlpha(alpha);
        StrokeFloor(tile.Value, color, Direction.South, "splatter", nano, dna);
        if (FloorPaint(tile.Value, false) is { } painted)
            Wet(painted.Comp, color, TimeSpan.FromSeconds(20), 2);
        _solutions.SplitSolution(soln.Value, 5);
        _audio.PlayPvs(SloshSound, _floor.Center(tile.Value));
    }
}
