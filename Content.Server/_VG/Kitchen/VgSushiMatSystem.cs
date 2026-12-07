using System.Linq;
using Content.Shared._VG.Kitchen;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 sushimat attackby(): rice into the bowl, and sushi rolled from every recipe that is boiled rice plus one thing.</summary>
public sealed class VgSushiMatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgMultispawnerSystem _multispawner = default!;

    private static readonly EntProtoId BoiledRice = "VgFoodBoiledrice";

    /// <summary>vg13 sushi_recipes: the other ingredient -> what it rolls into.</summary>
    private readonly Dictionary<string, EntProtoId> _recipes = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSushiMatComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgSushiMatComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSushiMatComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => LoadRecipes());
        LoadRecipes();
    }

    private void LoadRecipes()
    {
        _recipes.Clear();
        foreach (var recipe in _proto.EnumeratePrototypes<VgRecipePrototype>())
        {
            if (recipe.Items.Count == 2 && recipe.Items.Contains(BoiledRice))
                _recipes[recipe.Items.First(i => i != BoiledRice)] = recipe.Result;
        }
    }

    /// <summary>What <paramref name="item"/> rolls into, by its prototype or one it descends from.</summary>
    public EntProtoId? Rolls(EntityUid item)
    {
        if (MetaData(item).EntityPrototype?.ID is not { } id)
            return null;
        if (_recipes.TryGetValue(id, out var result))
            return result;
        foreach (var (parent, _) in _proto.EnumerateAllParents<EntityPrototype>(id))
        {
            if (_recipes.TryGetValue(parent, out result))
                return result;
        }
        return null;
    }

    private bool IsRice(EntityUid item) => MetaData(item).EntityPrototype?.ID is { } id
        && (id == BoiledRice || _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == BoiledRice));

    private void OnInteractUsing(Entity<VgSushiMatComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (IsRice(args.Used) && ent.Comp.Rice >= 0)
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("vg-sushimat-add-rice"), ent, args.User);
            ent.Comp.Rice += 3;
            QueueDel(args.Used);
            UpdateIcon(ent);
            return;
        }

        if (Rolls(args.Used) is not { } result)
            return;
        args.Handled = true;
        if (_timing.CurTime < ent.Comp.NextRoll)
            return;

        if (ent.Comp.Rice == 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-sushimat-no-rice"), ent, args.User);
            return;
        }

        QueueDel(args.Used);
        ent.Comp.NextRoll = _timing.CurTime + ent.Comp.RollTime;
        _audio.PlayPvs(ent.Comp.RollSound, ent);
        _popup.PopupEntity(Loc.GetString("vg-sushimat-roll", ("user", args.User)), ent);
        if (ent.Comp.Rice > 0)
            ent.Comp.Rice--;
        UpdateIcon(ent);

        var mat = ent.Owner;
        Timer.Spawn(ent.Comp.RollTime, () =>
        {
            if (TerminatingOrDeleted(mat))
                return;
            // vg13: the sushi lands where the mat is, and a multispawner becomes its pieces there.
            var sushi = Spawn(result, _transform.GetMapCoordinates(mat));
            _multispawner.TrySpawn(sushi);
        });
    }

    private void OnExamined(Entity<VgSushiMatComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(ent.Comp.Rice switch
        {
            0 => Loc.GetString("vg-sushimat-examine-empty"),
            > 0 => Loc.GetString("vg-sushimat-examine", ("rice", ent.Comp.Rice)),
            _ => Loc.GetString("vg-sushimat-examine-infinite"),
        });
    }

    private void UpdateIcon(Entity<VgSushiMatComponent> ent)
    {
        // vg13 update_icon(): empty, almost empty at one batch, full above (the bottomless mat's bowl is drawn empty... as -1 < 0 falls through all three; drawn full here).
        _appearance.SetData(ent, VgSushiMatVisuals.Rice, ent.Comp.Rice == 0 ? 0 : ent.Comp.Rice == 1 ? 1 : 2);
    }
}
