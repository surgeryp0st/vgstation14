using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Species;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Damage;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Temperature.Components;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 <c>reagents.metabolize()</c> on the bloodstream's chemical solution, once per Life() tick. Server-side,
///     since the bloodstream is.
/// </summary>
public sealed partial class VgMetabolismSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private Content.Shared.Movement.Systems.MovementSpeedModifierSystem _speed = default!;

    private readonly List<string> _present = new();

    /// <summary>
    ///     vg13 liver process_accuracy: handle_toxins() runs every this many Life() ticks.
    /// </summary>
    private const int LiverAccuracy = 10;

    private const string Ammonia = "Ammonia";
    private const string Water = "Water";

    /// <summary>
    ///     vg13 BODYTEMP_DEFAULT.
    /// </summary>
    private const float BodyTempDefault = 310.055f;

    /// <summary>
    ///     vg13 TEMPERATURE_DAMAGE_COEFFICIENT.
    /// </summary>
    private const float TemperatureDamageCoefficient = 1.5f;

    /// <summary>
    ///     vg13 ANTI_TOXINS.
    /// </summary>
    private static readonly string[] AntiToxins = { "anti_toxin", "Allicin" };

    /// <summary>
    ///     The toxins a bruised liver can't cope with (vg13 handle_toxins(): plasma, cyanide, amatoxin, chloral hydrate,
    ///     carpotoxin, mindbreaker, zombie powder, SACIDS, PACIDS, TOXINS, LEXORINS).
    /// </summary>
    private static readonly string[] LiverToxinList =
    {
        "Plasma", "cyanide", "Amatoxin", "ChloralHydrate", "CarpoToxin", "MindbreakerToxin", "zombiepowder",
        "SulfuricAcid", "FluorosulfuricAcid", "formic_acid", "PolytrinicAcid", "Phenol", "phenol", "Toxin", "solanine",
        "lexorin", "coriamyrtin",
    };

    public override void Initialize()
    {
        base.Initialize();

        // vg13 Life(): handle_chemicals_in_body() (and the liver's toxins) before handle_organs() (the kidneys healing
        // toxin damage), whatever order the mob's components are in.
        SubscribeLocalEvent<VgMetabolismComponent, VgLifeTickEvent>(OnLifeTick,
            before: new[] { typeof(Content.Shared._VG.Body.SharedVgBodySystem) });
        SubscribeLocalEvent<TemperatureComponent, VgGetBodyTemperatureEvent>(OnGetTemperature);
        SubscribeLocalEvent<TemperatureComponent, VgMoveBodyTemperatureEvent>(OnMoveTemperature);
        SubscribeLocalEvent<VgMetabolismComponent, VgEmoteEvent>(OnEmote);
        SubscribeLocalEvent<VgMetabolismComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<VgMetabolismComponent, VgModifyRadiationEvent>(OnModifyRadiation);
        SubscribeLocalEvent<VgMetabolismComponent, Content.Shared._VG.Movement.VgGetSportinessEvent>(OnGetSportiness);
    }

    private void OnSolutionChanged(Entity<VgMetabolismComponent> ent, ref SolutionChangedEvent args)
    {
        UpdateMovementReagents(ent);
    }

    /// <summary>
    ///     vg13 has_any_reagents(HYPERZINES) and has_reagent(SUX) for the movement delay, which the client works out
    ///     too: kept on the mob's <see cref="Content.Shared._VG.Movement.VgMovementComponent"/> as the blood changes.
    /// </summary>
    public void UpdateMovementReagents(EntityUid uid)
    {
        if (!TryComp<Content.Shared._VG.Movement.VgMovementComponent>(uid, out var movement))
            return;

        var hyperzine = HasHyperzine(uid, out _);
        var sux = HasReagent(uid, "suxameth");
        if (movement.Hyperzine == hyperzine && movement.Suxameth == sux)
            return;

        movement.Hyperzine = hyperzine;
        movement.Suxameth = sux;
        Dirty(uid, movement);
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>
    ///     vg13 reagents.has_any_reagents(HYPERZINES); <paramref name="motorMouth"/> is whether one of them makes the
    ///     mob talk without a breath (say.dm).
    /// </summary>
    public bool HasHyperzine(EntityUid uid, out bool motorMouth)
    {
        motorMouth = false;
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return false;
        }

        var any = false;
        foreach (var quantity in chemicals.Contents)
        {
            if (quantity.Quantity <= FixedPoint2.Zero ||
                !_proto.TryIndex<VgReagentPrototype>(quantity.Reagent.Prototype, out var vg) || !vg.Hyperzine)
            {
                continue;
            }

            any = true;
            motorMouth |= vg.MotorMouth;
        }

        return any;
    }

    /// <summary>
    ///     vg13 reagents.has_reagent(): whether any of it is in the mob's blood.
    /// </summary>
    public bool HasReagent(EntityUid uid, ProtoId<Content.Shared.Chemistry.Reagent.ReagentPrototype> reagent)
    {
        return TryComp<BloodstreamComponent>(uid, out var bloodstream) &&
               _solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals) &&
               chemicals.GetTotalPrototypeQuantity(reagent) > FixedPoint2.Zero;
    }

    /// <summary>
    ///     vg13 /datum/reagents/proc/get_sportiness(): every reagent's sport, multiplied together.
    /// </summary>
    public float GetSportiness(EntityUid uid)
    {
        var sportiness = 1f;
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return sportiness;
        }

        foreach (var quantity in chemicals.Contents)
        {
            if (_proto.TryIndex<VgReagentPrototype>(quantity.Reagent.Prototype, out var vg))
                sportiness *= vg.Sport;
        }

        return sportiness;
    }

    private void OnGetSportiness(Entity<VgMetabolismComponent> ent, ref Content.Shared._VG.Movement.VgGetSportinessEvent args)
    {
        args.Sportiness *= GetSportiness(ent);
    }

    private void OnEmote(Entity<VgMetabolismComponent> ent, ref VgEmoteEvent args)
    {
        if (args.Line != null)
            _chat.VgEmoteLine(ent, args.Line);
        else if (args.Emote != null)
            _chat.TryEmoteWithChat(ent, args.Emote, ChatTransmitRange.HideChat, ignoreActionBlocker: true);
    }

    /// <summary>
    ///     vg13 human apply_radiation(): lithotorcrazine in the body halves the radiation taken.
    /// </summary>
    private void OnModifyRadiation(Entity<VgMetabolismComponent> ent, ref VgModifyRadiationEvent args)
    {
        if (TryComp<BloodstreamComponent>(ent, out var bloodstream) &&
            _solutions.ResolveSolution(ent.Owner, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals) &&
            chemicals.ContainsPrototype("lithotorcrazine"))
        {
            args.Rads /= 2;
        }
    }

    private bool SpeciesAllows(EntityUid mob, VgReagentEffect effect)
    {
        if (effect.OnlySpecies == null && effect.ExceptSpecies == null)
            return true;

        var species = _species.Get(mob)?.ID;
        if (effect.OnlySpecies != null && (species == null || !effect.OnlySpecies.Contains(species)))
            return false;

        return effect.ExceptSpecies == null || species == null || !effect.ExceptSpecies.Contains(species);
    }

    private void OnGetTemperature(Entity<TemperatureComponent> ent, ref VgGetBodyTemperatureEvent args)
    {
        args.Temperature = ent.Comp.Temperature;
    }

    private void OnMoveTemperature(Entity<TemperatureComponent> ent, ref VgMoveBodyTemperatureEvent args)
    {
        var current = ent.Comp.Temperature;
        var target = args.Target;
        if (args.WarmOnly && current >= target || args.CoolOnly && current <= target)
            return;

        var next = current > target ? Math.Max(target, current - args.Rate) : Math.Min(target, current + args.Rate);
        _temperature.VgSetTemperature(ent.AsNullable(), next);
    }

    private void OnLifeTick(Entity<VgMetabolismComponent> ent, ref VgLifeTickEvent args)
    {
        if (!TryComp<BloodstreamComponent>(ent, out var bloodstream) ||
            !_solutions.ResolveSolution(ent.Owner, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return;
        }

        UpdateMovementReagents(ent);

        // Dead mobs don't process anything, as the Life() tick stops for them in vg13; nor does stasis
        // (handle_chemicals_in_body() is skipped in_stasis).
        if (_mobState.IsDead(ent) || args.InStasis)
            return;

        var painResistance = 0f;

        _present.Clear();
        var contents = chemicals.Contents.Select(q => q.Reagent.Prototype.Id).ToArray();
        foreach (var quantity in chemicals.Contents.ToArray())
        {
            var id = quantity.Reagent.Prototype;
            _present.Add(id);

            ent.Comp.Ticks.TryGetValue(id, out var tick);
            tick++;
            ent.Comp.Ticks[id] = tick;

            var metabolism = VgReagentPrototype.DefaultMetabolism;
            _proto.TryIndex<VgReagentPrototype>(id, out var vg);
            AdjustTemperature(ent, id, vg);
            if (vg != null)
            {
                metabolism = vg.Metabolism;
                painResistance += vg.PainResistance;
                if (vg.NutrimentFactor != 0)
                    _nutrition.AddNutrition(ent, vg.NutrimentFactor);
                var volume = quantity.Quantity;
                // vg13 runs on_mob_life() before metabolize() counts the tick, so effects see 0 on the first one.
                var vgTick = tick - 1;
                var args2 = new VgReagentArgs(EntityManager, ent, id, volume, vgTick, (reagent, amount) =>
                    _solutions.RemoveReagent(bloodstream.BloodSolution!.Value, reagent, FixedPoint2.New(amount)), contents,
                    reagent => chemicals.GetTotalPrototypeQuantity(reagent).Float(),
                    (reagent, amount) => _solutions.TryAddReagent(bloodstream.BloodSolution!.Value, reagent, FixedPoint2.New(amount), out _));

                foreach (var effect in vg.Effects)
                {
                    if (effect.InTickRange(vgTick) && effect.InVolumeRange(volume.Float()) && SpeciesAllows(ent, effect) && (effect.Chance >= 100 || _random.Prob(effect.Chance / 100)))
                        effect.Apply(args2);
                }

                var overdosing = vg.OverdoseAmount > 0 && volume.Float() >= vg.OverdoseAmount ||
                                 vg.OverdoseTick > 0 && vgTick >= vg.OverdoseTick;
                if (overdosing)
                {
                    // vg13 on_overdose() defaults to adjustToxLoss(1).
                    if (vg.OverdoseEffects.Count == 0)
                        new VgAdjustDamage { Type = "Toxin", Amount = 1, Flat = true }.Apply(args2);

                    foreach (var effect in vg.OverdoseEffects)
                    {
                        if (effect.Chance >= 100 || _random.Prob(effect.Chance / 100))
                            effect.Apply(args2);
                    }
                }
            }

            // vg13 liver efficiency and reagent_efficiencies are 1 for every liver.
            LiverMetabolize(ent, bloodstream.BloodSolution!.Value, chemicals, id, metabolism);
        }

        if (args.LifeTick % LiverAccuracy == 0)
            LiverToxins(ent, chemicals);

        KidneyFilter(ent, bloodstream.BloodSolution!.Value);

        _status.SetPainResistance(ent, painResistance);

        // Reagents that left the body forget how long they were in it, and how hot they went in.
        if (ent.Comp.Ticks.Count > _present.Count)
        {
            foreach (var id in ent.Comp.Ticks.Keys.ToArray())
            {
                if (!_present.Contains(id))
                {
                    ent.Comp.Ticks.Remove(id);
                    var left = new VgReagentLeftBodyEvent(id);
                    RaiseLocalEvent(ent, ref left);
                }
            }
        }

        foreach (var id in ent.Comp.ConsumedTemperature.Keys.ToArray())
        {
            if (!_present.Contains(id))
                ent.Comp.ConsumedTemperature.Remove(id);
        }
    }

    /// <summary>
    ///     vg13 on_mob_life()'s adj_temp: warms or cools the body by adj_temp * TEMPERATURE_DAMAGE_COEFFICIENT, but no
    ///     further than max_temp_adj from BODYTEMP_DEFAULT.
    /// </summary>
    private void AdjustTemperature(Entity<VgMetabolismComponent> ent, string id, VgReagentPrototype? vg)
    {
        var adj = vg?.AdjTemp ?? 0;
        if (adj == 0)
            adj = ent.Comp.ConsumedTemperature.GetValueOrDefault(id);
        if (adj == 0 || !TryComp<TemperatureComponent>(ent, out var temperature))
            return;

        var max = vg?.MaxTempAdj ?? MathF.Abs(adj);
        var current = temperature.Temperature;
        float next;
        if (adj > 0)
        {
            var limit = BodyTempDefault + max;
            if (current >= limit)
                return;
            next = MathF.Min(limit, current + adj * TemperatureDamageCoefficient);
        }
        else
        {
            var limit = BodyTempDefault - max;
            if (current <= limit)
                return;
            next = MathF.Max(limit, current + adj * TemperatureDamageCoefficient);
        }

        _temperature.VgSetTemperature((ent.Owner, temperature), next);
    }

    /// <summary>
    ///     vg13 reagent metabolize() through liver.metabolize_reagent(). A diona liver makes ammonia of the rest and
    ///     keeps up to 30 units of it.
    /// </summary>
    private void LiverMetabolize(EntityUid uid, Entity<SolutionComponent> soln, Solution chemicals, string id, float amount)
    {
        if (!_body.TryGetOrgan(uid, VgOrgans.Liver, out _) || _species.Get(uid)?.DionaLiver != true)
        {
            _solutions.RemoveReagent(soln, id, FixedPoint2.New(amount));
            return;
        }

        var ammonia = chemicals.GetTotalPrototypeQuantity(Ammonia).Float();
        if (id != Ammonia)
        {
            _solutions.RemoveReagent(soln, id, FixedPoint2.New(amount));
            if (ammonia < 30 && id != Water)
                _solutions.TryAddReagent(soln, Ammonia, FixedPoint2.New(MathF.Max(amount * 0.1f, 0.1f)), out _);
            return;
        }

        if (ammonia > 30)
            _solutions.RemoveReagent(soln, id, FixedPoint2.New(amount));
    }

    /// <summary>
    ///     vg13 liver handle_toxins(), every process_accuracy Life() ticks: lots of toxin damage wears a liver down
    ///     unless anti-toxins are in, which also heal a lightly damaged one, and a bruised liver can't take alcohol or
    ///     the worst toxins.
    /// </summary>
    private void LiverToxins(Entity<VgMetabolismComponent> ent, Solution chemicals)
    {
        if (!TryComp<VgBodyComponent>(ent, out var bodyComp) || !_body.TryGetOrgan((ent, bodyComp), VgOrgans.Liver, out var liver))
            return;

        var body = (ent.Owner, bodyComp);
        var antiToxins = AntiToxins.Any(r => chemicals.ContainsPrototype(r));
        var toxin = _damageable.GetAllDamage(ent.Owner).DamageDict.GetValueOrDefault(VgDamageTranslation.Toxin).Float();

        if (toxin >= 60 && !antiToxins)
        {
            if (liver.Damage < liver.MinBrokenDamage)
                _body.AdjustOrganDamage(body, liver, 0.2f * LiverAccuracy);
            else
                _body.AdjustOrganDamage(body, _random.Pick(bodyComp.Organs.Values.ToList()), 0.2f * LiverAccuracy);
        }

        if (liver.Damage > 0 && liver.Damage < liver.MinBruisedDamage && antiToxins)
            _body.AdjustOrganDamage(body, liver, -0.2f * LiverAccuracy);

        if (liver.Damage < liver.MinBruisedDamage)
            return;

        var tox = 0f;
        foreach (var quantity in chemicals.Contents)
        {
            var id = quantity.Reagent.Prototype;
            if (VgChemistry.IsEthanol(_proto, id))
                tox += 0.1f * LiverAccuracy;
        }

        foreach (var id in LiverToxinList)
        {
            if (chemicals.ContainsPrototype(id))
                tox += 0.3f * LiverAccuracy;
        }

        if (tox > 0)
            _damageable.TryChangeDamage(ent.Owner, new DamageSpecifier(_proto.Index<DamageTypePrototype>(VgDamageTranslation.Toxin), tox), true);
    }

    /// <summary>
    ///     vg13 /datum/organ/internal/kidney/filter process(): toxin filters take toxins out of the blood every Life()
    ///     tick, at these multiples of REM (cheesy gloop isn't ported).
    /// </summary>
    private static readonly (string[] Reagents, float Amount)[] FilteredToxins =
    {
        (new[] { "Toxin", "PlantBGone", "insecticide", "solanine" }, 1),
        (new[] { "stoxin", "stoxin2", "valerenic_acid" }, 2),
        (new[] { "SulfuricAcid", "formic_acid" }, 0.5f),
        (new[] { "Plasma", "suxameth", "CarpoToxin" }, 0.5f),
        (new[] { "potassium_hydroxide", "cyanide", "Amatoxin", "MindbreakerToxin" }, 1),
        (new[] { "ChloralHydrate" }, 2),
    };

    private void KidneyFilter(Entity<VgMetabolismComponent> ent, Entity<SolutionComponent> soln)
    {
        if (!_body.TryGetOrgan(ent.Owner, VgOrgans.Kidneys, out var kidneys) || !kidneys.Filter || kidneys.CutAway)
            return;

        foreach (var (reagents, amount) in FilteredToxins)
        {
            foreach (var reagent in reagents)
            {
                _solutions.RemoveReagent(soln, reagent, FixedPoint2.New(amount * VgChemistry.Rem));
            }
        }
    }
}
