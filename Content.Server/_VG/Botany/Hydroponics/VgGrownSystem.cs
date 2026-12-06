using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Traits;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 grown produce and seed packets: produce takes its line's chemicals by potency (grown.dm initialize()),
///     packets take their line's name and picture (seeds.dm update_appearance()).
/// </summary>
public sealed class VgGrownSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgFoodSystem _food = default!;
    [Dependency] private VgPlantTraitSystem _traits = default!;

    public const string Solution = "food";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGrownComponent, MapInitEvent>(OnGrownMapInit);
        SubscribeLocalEvent<VgSeedPacketComponent, MapInitEvent>(OnPacketMapInit);
        SubscribeLocalEvent<VgSeedPacketComponent, ExaminedEvent>(OnPacketExamined);
    }

    public VgSeedData? GetSeed(ProtoId<VgSeedPrototype>? id, VgSeedData? data)
    {
        if (data != null)
            return data;
        return id is { } p && _proto.TryIndex(p, out var proto) ? proto.Seed : null;
    }

    public VgSeedData? GetSeed(VgGrownComponent comp) => GetSeed(comp.Seed, comp.Data);

    public VgSeedData? GetSeed(VgSeedPacketComponent comp) => GetSeed(comp.Seed, comp.Data);

    private void OnGrownMapInit(Entity<VgGrownComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.Filled)
            Fill(ent, GetSeed(ent.Comp));
    }

    /// <summary>
    ///     vg13 grown initialize(): each chemical is amount + round(potency / divisor), all scaled down to fit, and a bite
    ///     is 1 + round(volume / 2).
    /// </summary>
    public void Fill(Entity<VgGrownComponent> ent, VgSeedData? seed, bool fromLine = false)
    {
        if (seed == null)
            return;

        if (fromLine)
            ent.Comp.Data = seed;
        ent.Comp.Filled = true;
        var potency = MathF.Round(seed.Potency);
        ent.Comp.Potency = potency;

        var baseName = Prototype(ent)?.Name ?? Name(ent);
        var name = baseName;
        if (seed.Teleporting)
            name = Loc.GetString("vg-produce-name-bluespace", ("name", name));
        if (seed.Stinging)
            name = Loc.GetString("vg-produce-name-stinging", ("name", name));
        if (seed.Juicy == 2)
            name = Loc.GetString("vg-produce-name-slippery", ("name", name));
        if (seed.Mysterious)
            name += "?";
        if (name != Name(ent))
            _meta.SetEntityName(ent, name);

        if (_solutions.TryGetSolution(ent.Owner, Solution, out var soln, out var solution))
        {
            _solutions.RemoveAllSolution(soln.Value);
            var totals = new List<(VgSeedChem Chem, float Amount)>();
            var total = 0f;
            foreach (var chem in seed.Chems)
            {
                var amount = chem.Amount;
                if (chem.Divisor > 0 && potency > 0)
                    amount += MathF.Round(potency / chem.Divisor);
                totals.Add((chem, amount));
                total += amount;
            }

            if (total > 0)
            {
                var coeff = MathF.Min(solution.MaxVolume.Float() / total, 1f);
                foreach (var (chem, amount) in totals)
                {
                    var units = MathF.Max(ent.Comp.MinReagent, MathF.Round(amount * coeff * 10f) / 10f);
                    _solutions.TryAddReagent(soln.Value, chem.Reagent, FixedPoint2.New(units), out _);
                }
            }

            var volume = solution.Volume.Float();
            if (volume > 0)
                _food.SetBiteSize(ent.Owner, 1f + MathF.Round(volume / 2f));
        }

        _traits.ApplyVgSeedTraits(ent, seed.Thorny, seed.Voracious, seed.Stinging, seed.Juicy, seed.Teleporting, seed.NoReact, potency);
    }

    /// <summary>
    ///     vg13 seed.generate_product() for one product: spawned with the line's chemicals and its glow.
    /// </summary>
    public EntityUid SpawnProduct(EntProtoId product, EntityCoordinates coords, VgSeedData seed)
    {
        var uid = Spawn(product, coords);
        if (TryComp<VgGrownComponent>(uid, out var grown))
            Fill((uid, grown), seed, fromLine: true);
        else if (seed.Mysterious)
            _meta.SetEntityName(uid, Name(uid) + "?");

        var spawned = new VgProductSpawnedEvent(seed);
        RaiseLocalEvent(uid, ref spawned);

        if (seed.Biolum)
        {
            var light = _lights.EnsureLight(uid);
            _lights.SetRadius(uid, 2f, light);
            if (seed.BiolumColour is { } colour)
                _lights.SetColor(uid, colour, light);
        }

        return uid;
    }

    /// <summary>vg13 seed.spawn_seed_packet().</summary>
    public EntityUid SpawnPacket(VgSeedData seed, EntityCoordinates coords, ProtoId<VgSeedPrototype>? id = null)
    {
        var uid = Spawn("VgSeedPacket", coords);
        var comp = EnsureComp<VgSeedPacketComponent>(uid);
        if (id is { } p && _proto.TryIndex(p, out var proto) && ReferenceEquals(proto.Seed, seed))
        {
            comp.Seed = p;
        }
        else
        {
            comp.Data = seed;
        }

        UpdatePacket((uid, comp));
        return uid;
    }

    private void OnPacketMapInit(Entity<VgSeedPacketComponent> ent, ref MapInitEvent args)
    {
        UpdatePacket(ent);
    }

    public void UpdatePacket(Entity<VgSeedPacketComponent> ent)
    {
        if (GetSeed(ent.Comp) is not { } seed)
            return;

        if (!ent.Comp.KeepName)
        {
            _meta.SetEntityName(ent, Loc.GetString("vg-seed-packet-name", ("seed", seed.SeedName), ("noun", seed.SeedNoun)));
            _meta.SetEntityDescription(ent, Loc.GetString("vg-seed-packet-desc", ("plant", seed.DisplayName)));
        }

        var rsi = seed.PlantRsi.ToString();
        if (ent.Comp.Rsi != rsi)
        {
            ent.Comp.Rsi = rsi;
            Dirty(ent);
        }
    }

    private void OnPacketExamined(Entity<VgSeedPacketComponent> ent, ref ExaminedEvent args)
    {
        if (GetSeed(ent.Comp) is not { } seed)
            return;

        if (!seed.Roundstart)
        {
            args.PushMarkup(Loc.GetString("vg-seed-packet-variety", ("uid", seed.Uid)));
            return;
        }

        args.PushMarkup(Loc.GetString("vg-seed-packet-yield", ("yield", seed.Yield)));
        args.PushMarkup(Loc.GetString("vg-seed-packet-potency", ("potency", seed.Potency)));
    }
}
