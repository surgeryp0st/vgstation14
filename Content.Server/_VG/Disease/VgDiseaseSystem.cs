using System.Linq;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Life;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Species;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Random;
using Robust.Shared.Reflection;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 disease2 (code/modules/virus2): pathogens carried by mobs, which climb through their stages on the Life()
///     tick, set off their symptoms, raise a fever and get fought off by antibodies. See <see cref="VgDisease"/> and
///     <see cref="VgDiseaseEffect"/>.
/// </summary>
public sealed partial class VgDiseaseSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;

    public const string VirusFood = "virusfood";

    /// <summary>
    ///     vg13 BODYTEMP_HEAT_DAMAGE_LIMIT, the cap on fever for mobs without a species.
    /// </summary>
    private const float HeatDamageLimit = 360.15f;

    private readonly List<Type> _effectTypes = new();
    private readonly Dictionary<string, Type> _effectsById = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeHud();

        foreach (var type in _reflection.GetAllChildren<VgDiseaseEffect>())
        {
            if (type.IsAbstract)
                continue;
            _effectTypes.Add(type);
            var effect = (VgDiseaseEffect) Activator.CreateInstance(type)!;
            _effectsById[effect.Id] = type;
        }

        SubscribeLocalEvent<VgDiseaseCarrierComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgAntipathogenicEvent>(OnAntipathogenic);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgImmuneOverloadEvent>(OnImmuneOverload);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, Content.Shared.Speech.AccentGetEvent>(OnAccent);

        InitializeSpread();
        InitializeWear();
        InitializeBlood();
    }

    private void OnMapInit(Entity<VgDiseaseCarrierComponent> ent, ref MapInitEvent args)
    {
        EnsureAntibodies(ent);
    }

    /// <summary>
    ///     vg13 handle_virus_updates(): the Life() tick picks up nearby pathogens, then activates the ones carried.
    /// </summary>
    private void OnLifeTick(Entity<VgDiseaseCarrierComponent> ent, ref VgLifeTickEvent args)
    {
        if (args.InStasis)
            return;

        FindNearbyDisease(ent);

        // vg13 handle_breath(): a breath every fourth Life() tick.
        if (args.LifeTick % 4 == 2)
            BreatheAirborneDiseases(ent);

        ActivateDiseases(ent);
    }

    private void OnMobStateChanged(Entity<VgDiseaseCarrierComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        // vg13 handle_symptom_on_death().
        foreach (var disease in ent.Comp.Diseases.Values.ToList())
        {
            foreach (var effect in disease.Effects.ToList())
            {
                effect.OnDeath(new VgEffectArgs(ent, disease, effect, this));
            }
        }
    }

    /// <summary>
    ///     vg13 treat_speech(): voice-changing symptoms.
    /// </summary>
    private void OnAccent(Entity<VgDiseaseCarrierComponent> ent, ref Content.Shared.Speech.AccentGetEvent args)
    {
        foreach (var d in ent.Comp.Diseases.Values)
        {
            foreach (var e in d.Effects)
            {
                if (e.VoiceActive)
                    args.Message = e.AffectVoice(args.Message);
            }
        }
    }

    #region Making pathogens

    /// <summary>
    ///     vg13 get_random_weighted_disease(): a fresh strain of a form picked by its weight for that source.
    /// </summary>
    public VgDisease RandomWeightedDisease(VgDiseaseSource source)
    {
        var forms = new Dictionary<VgPathogenForm, float>();
        foreach (var form in Enum.GetValues<VgPathogenForm>())
        {
            if (form == VgPathogenForm.AnomalousMeme)
                continue;
            var weight = VgDisease.Weight(form, source);
            if (weight > 0)
                forms[form] = weight;
        }

        return VgDisease.OfForm(WeightedPick(forms));
    }

    /// <summary>
    ///     vg13 makerandom(): rolls the strain's IDs, strength, robustness, antigens and one effect per stage.
    /// </summary>
    /// <param name="strength">Lowest and highest strength.</param>
    /// <param name="robustness">Lowest and highest robustness.</param>
    /// <param name="antigens">Weights of each antigen family, or null for any two antigens.</param>
    /// <param name="badness">Weights of each danger level for the effects.</param>
    public void MakeRandom(VgDisease d, (int Min, int Max) strength, (int Min, int Max) robustness,
        IReadOnlyDictionary<VgAntigenFamily, float>? antigens, IReadOnlyDictionary<VgEffectDanger, float> badness)
    {
        d.UniqueId = _random.Next(0, 10000);
        d.SubId = _random.Next(0, 10000);
        d.Strength = _random.Next(strength.Min, strength.Max + 1);
        d.Robustness = _random.Next(robustness.Min, robustness.Max + 1);
        RollAntigens(d, antigens);

        d.Effects.Clear();
        for (var i = 1; i <= d.MaxStage; i++)
        {
            var effect = NewEffect(WeightedPick(badness), i);
            d.Effects.Add(effect);
            d.Log.Add($"Added effect {effect.Id} ({effect.Chance}% Occurence).");
        }

        // A slightly randomized infection chance.
        var baseChance = d.InfectionChanceBase;
        var variance = baseChance / 10;
        d.InfectionChance = _random.Next((int) (baseChance - variance), (int) (baseChance + variance) + 1);
        if (d.Origin == "New Player")
            d.InfectionChance = Math.Min(d.InfectionChance, 20);
        d.InfectionChanceBase = d.InfectionChance;

        if (d.Color == Color.White)
        {
            d.Color = RandomDishColor();
            d.Pattern = _random.Next(1, 7);
            d.PatternColor = RandomDishColor();
        }

        if (d.Spread == VgSpread.None)
            RandomizeSpread(d);

        d.Log.Add("Created and Randomized");
    }

    private Color RandomDishColor(string hexes = "89abcde")
    {
        Span<char> chars = stackalloc char[6];
        for (var i = 0; i < 6; i++)
        {
            chars[i] = hexes[_random.Next(hexes.Length)];
        }

        return Color.FromHex($"#{new string(chars)}");
    }

    /// <summary>
    ///     vg13 randomize_spread(). Always blood, so it can be drawn out and cured.
    /// </summary>
    public void RandomizeSpread(VgDisease d)
    {
        switch (d.Form)
        {
            case VgPathogenForm.Meme:
            case VgPathogenForm.AnomalousMeme:
                d.Spread = VgSpread.Blood | VgSpread.Memetic;
                return;
            case VgPathogenForm.Fungus:
                d.Spread = VgSpread.Blood;
                if (_random.Prob(0.5f))
                {
                    d.Spread |= VgSpread.Colony;
                    if (_random.Prob(0.2f))
                        d.Spread |= _random.Prob(0.5f) ? VgSpread.Airborne : VgSpread.Contact;
                }
                else if (_random.Prob(0.4f))
                {
                    d.Spread |= VgSpread.Airborne;
                    if (_random.Prob(0.3f))
                        d.Spread |= VgSpread.Contact;
                }
                else if (_random.Prob(0.6f))
                {
                    d.Spread |= VgSpread.Contact;
                }

                return;
        }

        d.Spread = VgSpread.Blood;
        if (_random.Prob(0.05f))
            d.Spread |= VgSpread.Contact | VgSpread.Airborne;
        else if (_random.Prob(0.4f))
            d.Spread |= VgSpread.Airborne;
        else if (_random.Prob(0.6f))
            d.Spread |= VgSpread.Contact;
    }

    /// <summary>
    ///     vg13 roll_antigen(): two antigen picks (possibly the same one), each from a family picked by weight.
    /// </summary>
    public void RollAntigens(VgDisease d, IReadOnlyDictionary<VgAntigenFamily, float>? factors)
    {
        d.Antigens.Clear();
        for (var i = 0; i < 2; i++)
        {
            string antigen;
            if (factors == null || factors.Count == 0)
                antigen = _random.Pick(VgAntigens.All.Except(VgAntigens.SpecialFamily).ToList());
            else
                antigen = _random.Pick(VgAntigens.Family(WeightedPick(factors)));

            if (!d.Antigens.Contains(antigen))
                d.Antigens.Add(antigen);
        }
    }

    /// <summary>
    ///     A new instance of the effect with vg13's type name <paramref name="id"/>, or null.
    /// </summary>
    public VgDiseaseEffect? CreateEffect(string id)
    {
        return _effectsById.TryGetValue(id, out var type) ? (VgDiseaseEffect) Activator.CreateInstance(type)! : null;
    }

    public IEnumerable<VgDiseaseEffect> AllEffects()
    {
        return _effectTypes.Select(t => (VgDiseaseEffect) Activator.CreateInstance(t)!);
    }

    /// <summary>
    ///     vg13 new_effect(): an unrestricted effect of that stage and danger, its chance rolled between 1 and its
    ///     highest; or one a level off if there's none.
    /// </summary>
    public VgDiseaseEffect NewEffect(VgEffectDanger badness, int stage)
    {
        var candidates = AllEffects().Where(e => !e.Restricted && e.Stage == stage && e.Badness == badness).ToList();
        if (candidates.Count == 0)
            return NewRandomEffect((int) badness + 1, (int) badness - 1, stage);

        var effect = _random.Pick(candidates);
        effect.Chance = _random.Next(1, (int) effect.MaxChance + 1);
        return effect;
    }

    /// <summary>
    ///     vg13 new_random_effect(): an unrestricted effect of that stage with a danger in range, widening the range
    ///     until there is one.
    /// </summary>
    public VgDiseaseEffect NewRandomEffect(int maxBadness, int minBadness, int stage, Type? exclude = null)
    {
        while (true)
        {
            var max = maxBadness;
            var min = minBadness;
            var candidates = AllEffects().Where(e =>
                    !e.Restricted && e.Stage == stage && (int) e.Badness <= max && (int) e.Badness >= min &&
                    e.GetType() != exclude)
                .ToList();

            if (candidates.Count > 0)
            {
                var effect = _random.Pick(candidates);
                effect.Chance = _random.Next(1, (int) effect.MaxChance + 1);
                return effect;
            }

            if (maxBadness >= 5 && minBadness <= 0)
            {
                // Nothing of that stage at all; vg13 would loop forever.
                exclude = null;
                if (stage > 1)
                {
                    stage--;
                    continue;
                }
            }

            maxBadness = Math.Min(maxBadness + 1, 5);
            minBadness = Math.Max(0, minBadness - 1);
        }
    }

    private T WeightedPick<T>(IReadOnlyDictionary<T, float> weights) where T : notnull
    {
        var total = weights.Values.Sum();
        if (total <= 0)
            return weights.Keys.First();

        var roll = _random.NextFloat() * total;
        foreach (var (key, weight) in weights)
        {
            if (weight <= 0)
                continue;
            roll -= weight;
            if (roll < 0)
                return key;
        }

        return weights.Keys.Last(k => weights[k] > 0);
    }

    #endregion

    #region Infection and cure

    /// <summary>
    ///     vg13 mob infect_disease2(): once a pathogen got past clothing and the like, the antibodies and its infection
    ///     chance decide. The new host gets a copy, weaker at spreading and set back by its stage variance.
    /// </summary>
    public bool Infect(EntityUid uid, VgDisease disease, bool forced = false, string notes = "")
    {
        if (disease.Spread == VgSpread.None)
            return false;
        if (!TryComp<VgDiseaseCarrierComponent>(uid, out var carrier))
            return false;
        if (carrier.Diseases.ContainsKey(disease.Key))
            return false;
        if (!CanInfect((uid, carrier), disease))
            return false;
        if (!forced && !_random.Prob(Math.Clamp(disease.InfectionChance / 100f, 0, 1)))
            return false;

        var copy = disease.Copy();
        if (copy.InfectionChance > 10)
            copy.InfectionChance = Math.Max(10, copy.InfectionChance - 10);
        copy.Stage = Math.Clamp(copy.Stage + copy.StageVariance, 1, copy.MaxStage);
        copy.Log.Add($"Infected {ToPrettyString(uid)} {notes}. Infection chance now {copy.InfectionChance}%");
        carrier.Diseases[copy.Key] = copy;
        OnInfected(uid, copy);
        return true;
    }

    /// <summary>
    ///     vg13 cure(): the pathogen leaves, undoing what its effects did.
    /// </summary>
    public void Cure(EntityUid uid, string key)
    {
        if (!TryComp<VgDiseaseCarrierComponent>(uid, out var carrier) || !carrier.Diseases.Remove(key, out var disease))
            return;

        foreach (var effect in disease.Effects)
        {
            if (effect.Count > 0)
                effect.Deactivate(new VgEffectArgs(uid, disease, effect, this));
        }
    }

    public void CureAll(EntityUid uid)
    {
        if (!TryComp<VgDiseaseCarrierComponent>(uid, out var carrier))
            return;

        foreach (var key in carrier.Diseases.Keys.ToList())
        {
            Cure(uid, key);
        }
    }

    public bool HasDisease(EntityUid uid, string key)
    {
        return TryComp<VgDiseaseCarrierComponent>(uid, out var carrier) && carrier.Diseases.ContainsKey(key);
    }

    public IReadOnlyDictionary<string, VgDisease> Diseases(EntityUid uid)
    {
        return TryComp<VgDiseaseCarrierComponent>(uid, out var carrier)
            ? carrier.Diseases
            : new Dictionary<string, VgDisease>();
    }

    #endregion

    #region Activation

    /// <summary>
    ///     vg13 activate_diseases(): every pathogen progresses, but only one (picked at random) sets off its effects,
    ///     so stacking pathogens doesn't stack symptoms. Radiation turns the body into a poor incubator.
    /// </summary>
    private void ActivateDiseases(Entity<VgDiseaseCarrierComponent> ent)
    {
        if (ent.Comp.Diseases.Count == 0)
            return;

        var active = _random.Pick(ent.Comp.Diseases.Keys.ToList());
        foreach (var key in ent.Comp.Diseases.Keys.ToList())
        {
            if (!ent.Comp.Diseases.TryGetValue(key, out var disease))
                continue;

            Activate(ent, disease, key != active);

            if (TryComp<VgRadiationComponent>(ent, out var radiation) &&
                _random.Prob(Math.Clamp(radiation.Radiation / 100f, 0, 1)) &&
                ent.Comp.Diseases.ContainsValue(disease))
            {
                Incubate(disease, new BodyIncubator(this, ent), radiation.RadTick / 10f, inBody: true);
            }
        }
    }

    /// <summary>
    ///     vg13 disease activate(): heat burns it out, cold halts it, antibodies may drive it off; then it progresses,
    ///     kills off weaker rivals, sets off its effects (those antibodies haven't shut down), and raises a fever.
    /// </summary>
    private void Activate(Entity<VgDiseaseCarrierComponent> ent, VgDisease disease, bool starved)
    {
        var uid = ent.Owner;
        if (_mobState.IsDead(uid))
            return;

        var temperature = TryComp<TemperatureComponent>(uid, out var temp) ? temp.Temperature : 310.15f;

        // Searing body temperatures cure diseases, on top of killing you.
        if (temperature > disease.MaxBodyTemperature)
        {
            Cure(uid, disease.Key);
            return;
        }

        if (!CanInfect(ent, disease))
        {
            Cure(uid, disease.Key);
            return;
        }

        // Freezing body temperatures halt diseases completely.
        if (temperature < disease.MinBodyTemperature)
            return;

        // Virus food speeds things up.
        if (RemoveChemical(uid, VirusFood, 0.1f))
            disease.Ticks += 10;

        if (disease.Ticks > disease.Stage * 100 && _random.Prob(disease.StageProb / 100f) && disease.Stage < disease.MaxStage)
        {
            disease.Stage++;
            disease.Log.Add($"NEXT STAGE ({disease.Stage})");
            disease.Ticks = 0;
        }

        // Pathogens killing each other.
        foreach (var (key, enemy) in ent.Comp.Diseases.ToList())
        {
            if (key == disease.Key)
                continue;
            if (disease.CanKill.Contains(enemy.Form) && disease.Strength > enemy.Strength)
            {
                disease.Log.Add($"destroyed enemy {enemy.Form} #{key} ({disease.Strength} > {enemy.Strength})");
                Cure(uid, key);
            }
        }

        foreach (var effect in disease.Effects.ToList())
        {
            if (effect.Count > 0)
                effect.SideEffect(new VgEffectArgs(uid, disease, effect, this));
        }

        // Only one pathogen sets off its symptoms at a time.
        if (starved)
            return;

        var (activeStage, concentration) = GetImmuneData(ent, disease);
        foreach (var effect in disease.Effects.ToList())
        {
            if (!ent.Comp.Diseases.ContainsValue(disease))
                return;
            if (!effect.CanRun(_random, activeStage))
                continue;
            effect.Activate(new VgEffectArgs(uid, disease, effect, this));
            effect.Count++;
        }

        Fever(ent, disease, concentration);
        disease.Ticks += disease.Speed;
    }

    /// <summary>
    ///     vg13 fever: the immune system's reaction, higher the more antibodies there are against an infection still
    ///     there; it won't push past the species' first heat limit by itself.
    /// </summary>
    private void Fever(Entity<VgDiseaseCarrierComponent> ent, VgDisease disease, float concentration)
    {
        if (!TryComp<TemperatureComponent>(ent, out var temp))
            return;

        var limit = _species.Get(ent)?.HeatLevel1 ?? HeatDamageLimit;
        if (temp.Temperature > limit)
            return;

        var fever = MathF.Round(disease.Robustness / 100 * (concentration / 10) * ((float) disease.Stage / disease.MaxStage));
        fever *= ent.Comp.FeverScale;
        _temperature.VgSetTemperature((ent, temp), Math.Min(limit, temp.Temperature + fever));

        if (fever <= 0 || !_random.Prob(0.03f))
            return;

        var temperature = temp.Temperature;
        switch (disease.FeverWarning)
        {
            case 0:
                Self(ent, "vg-disease-fever-1");
                disease.FeverWarning++;
                break;
            case 1 when temperature > 320:
                Self(ent, "vg-disease-fever-2");
                disease.FeverWarning++;
                break;
            case 2 when temperature > 335:
                Self(ent, "vg-disease-fever-3");
                disease.FeverWarning++;
                break;
            case 3 when temperature > 350:
                Self(ent, "vg-disease-fever-4");
                disease.FeverWarning++;
                break;
            case 4 when temperature > 365 && HasComp<VgDnaComponent>(ent):
                Self(ent, "vg-disease-fever-5");
                AddChemical(ent, "spaghetti", 20);
                disease.FeverWarning++;
                break;
        }
    }

    #endregion

    #region Helpers for effects

    /// <summary>
    ///     vg13 to_chat() with a locale key.
    /// </summary>
    public void Self(EntityUid uid, string key, params (string, object)[] args)
    {
        _vgPopup.Self(uid, Loc.GetString(key, args), null, PopupType.Small);
    }

    /// <summary>
    ///     vg13 visible_message() with locale keys.
    /// </summary>
    public void Visible(EntityUid uid, string others, string? self = null)
    {
        _vgPopup.Visible(uid, Loc.GetString(others, ("mob", uid)), self == null ? null : Loc.GetString(self, ("mob", uid)), null);
    }

    /// <summary>
    ///     vg13 emote(): an SS14 emote prototype (Sneeze, Cough) with its sound.
    /// </summary>
    public void Emote(EntityUid uid, string emote)
    {
        _chat.TryEmoteWithChat(uid, emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    /// <summary>
    ///     vg13 emote("me", 1, text): an emote line from a locale key.
    /// </summary>
    public void EmoteLine(EntityUid uid, string key)
    {
        _chat.VgEmoteLine(uid, Loc.GetString(key));
    }

    public void Say(EntityUid uid, string message)
    {
        _chat.TrySendInGameICMessage(uid, message, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    public IRobustRandom Random => _random;

    public IEntityManager Entities => EntityManager;

    private bool TryChemicals(EntityUid uid, out Entity<SolutionComponent> soln, out Solution solution)
    {
        soln = default;
        solution = default!;
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return false;
        if (!_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var sol))
            return false;
        soln = bloodstream.BloodSolution!.Value;
        solution = sol;
        return true;
    }

    /// <summary>
    ///     vg13 reagents.get_reagent_amount() on the mob.
    /// </summary>
    public float ChemicalAmount(EntityUid uid, string reagent)
    {
        return TryChemicals(uid, out _, out var solution) ? solution.GetTotalPrototypeQuantity(reagent).Float() : 0;
    }

    /// <summary>
    ///     vg13 reagents.add_reagent() on the mob.
    /// </summary>
    public void AddChemical(EntityUid uid, string reagent, float amount)
    {
        if (TryChemicals(uid, out var soln, out _))
            _solutions.TryAddReagent(soln, reagent, FixedPoint2.New(amount), out _);
    }

    /// <summary>
    ///     Removes up to <paramref name="amount"/>; whether there was any.
    /// </summary>
    public bool RemoveChemical(EntityUid uid, string reagent, float amount)
    {
        if (!TryChemicals(uid, out var soln, out var solution) || solution.GetTotalPrototypeQuantity(reagent) <= 0)
            return false;

        _solutions.RemoveReagent(soln, reagent, FixedPoint2.New(amount));
        return true;
    }

    #endregion
}
