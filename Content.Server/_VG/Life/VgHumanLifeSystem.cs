using Content.Server._VG.Genetics;
using Content.Server._VG.Lighting;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Life;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Life;

/// <summary>
///     vg13 /mob/living/carbon/human Life() (code/modules/mob/living/carbon/human/life.dm and life/): the parts of a
///     human's tick that aren't a system of their own. Server-side, as speech, emotes and what lies on the floor are.
/// </summary>
public sealed partial class VgHumanLifeSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private VgLightLevelSystem _light = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly EntProtoId BoiledSpaghetti = "VgFoodBoiledspaghetti";
    private static readonly EntProtoId SpaghettiSpill = "VgSpaghettiSpill";
    private static readonly SoundSpecifier Splat = new SoundPathSpecifier("/Audio/_VG/Effects/splat.ogg", AudioParams.Default.WithVariation(0.1f));
    private static readonly string[] Pockets = { "pocket1", "pocket2" };

    /// <summary>vg13 scarySounds, played at half volume to whoever stands in complete darkness.</summary>
    private static readonly SoundSpecifier ScarySounds = new SoundCollectionSpecifier("VgScarySounds",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.5f)).WithVariation(0.1f));

    private static readonly ProtoId<ReagentPrototype>[] NoPhotosynthesis = { "hyperzine", "PlantBGone" };

    /// <summary>vg13 say_gibberish(). Two more are put together from pieces (<see cref="Gibberish"/>).</summary>
    private static readonly string[] GibberishLines =
    {
        "IM A PONY NEEEEEEIIIIIIIIIGH", "without oxigen blob don't evoluate?", "CAPTAINS A COMDOM", "THe saiyans screwed",
        "Bi is THE BEST OF BOTH WORLDS>", "I WANNA PET TEH monkeyS", "stop grifing me!!!!", "SOTP IT#",
        "based and redpilled", "ho now talking like a milenian piece of shit is too unralistic in the fucking",
        "FUS RO DAH", "fucking 4rries!", "stat me", ">my face", "roll it easy!", "waaaaaagh!!!", "red wonz go fasta",
        "FOR TEH EMPRAH", "lol2cat", "dem dwarfs man, dem dwarfs", "SPESS MAHREENS", "hwee did eet fhor khayosss",
        "lifelike texture ;_;", "luv can bloooom", "PACKETS!!!", "SARAH HALE DID IT!!!", "Don't tell Chase",
        "WOAH MAMA", "not so tough now huh", "WERE NOT BAY!!",
        "IF YOU DONT LIKE THE CYBORGS OR SLIMES WHY DONT YU O JUST MAKE YORE OWN!", "DONT TALK TO ME ABOUT BALANCE!!!!",
        "YOU AR JUS LAZY AND DUMB JAMITORS AND SERVICE ROLLS", "BLAME HOSHI!!!", "ARRPEE IZ DED!!!",
        "THERE ALL JUS MEATAFRIENDS!", "SOTP MESING WITH THE ROUNS SHITMAN!!!", "SKELINGTON IS 4 SHITERS!",
        "MOMMSI R THE WURST SCUM!!", "How do we engiener=", "try to live freely and automatically good bye",
        "why woud i take a pin pointner??",
        "FUCK IT; KISSYOUR ASSES GOOD BYE DEAD MEN! I AM SELFDESTRUCKTING THE STATION!!!!",
        "How do I set up the. SHow do I set u p the Singu. how I the scrungularity????",
        "OMG I SED LAW 2 U FAG MOMIM LAW 2!!!", "I AM BASTE", "TEH TRAITOR THEY KILL PEEPLE BUT I RESPAWN!!!",
        "whats a keeper",
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgHumanLifeComponent, VgLifeTickEvent>(OnLifeTick);
    }

    private void OnLifeTick(Entity<VgHumanLifeComponent> ent, ref VgLifeTickEvent args)
    {
        var dead = _mobState.IsDead(ent);

        // vg13 Life(): none of these for the dead or those in stasis.
        if (!dead && !args.InStasis)
        {
            Chemicals(ent);
            Disabilities(ent);
            RandomEvents(ent);
        }

        // vg13 handle_spaghetti(): 10% a tick running, 5% walking, whatever state the mob is in.
        var running = TryComp<InputMoverComponent>(ent, out var mover) && mover.Sprinting;
        Spaghetti(ent, running ? 0.1f : 0.05f);

        if (dead)
        {
            ent.Comp.Druggy = _status.IsDruggy(ent);
            return;
        }

        StatusUpdates(ent);
    }

    /// <summary>vg13 <c>!stat</c>: awake.</summary>
    private bool Conscious(EntityUid uid)
    {
        return !_mobState.IsIncapacitated(uid) && !_status.IsParalysed(uid);
    }

    #region handle_chemicals_in_body()

    private void Chemicals(Entity<VgHumanLifeComponent> ent)
    {
        var species = _species.Get(ent);

        // A species with a liver that has lost it is poisoned by its own blood.
        if (species != null && species.Organs.Contains(VgOrgans.Liver) && HasComp<VgBodyComponent>(ent) &&
            !_body.TryGetOrgan(ent.Owner, VgOrgans.Liver, out _))
        {
            Hurt(ent, VgDamageTranslation.Toxin, 1);
        }

        if (species?.RequireLight == true)
            Photosynthesis(ent, species);

        if (species?.ID == VgSpeciesPrototype.Slime)
            SlimeSkin(ent);

        // vg13 REQUIRE_LIGHT: a starved one withers.
        if (species?.RequireLight == true && _nutrition.GetNutrition(ent) < 200)
        {
            if (TryComp<VgBodyComponent>(ent, out var body))
                _body.TakeOverallDamage((ent.Owner, body), 2, 0);
            _status.AdjustShockStage(ent, 1);
        }
    }

    /// <summary>
    ///     vg13 REQUIRE_LIGHT (dionae): light is food, and for a plant enough of it heals; the dark starves.
    /// </summary>
    private void Photosynthesis(EntityUid uid, VgSpeciesPrototype species)
    {
        // Anywhere but on a turf counts as no light at all.
        var light = _containers.IsEntityInContainer(uid) ? 0f : _light.GetLumcount(uid) * 10 - 5;

        _nutrition.AddNutrition(uid, light);
        _status.AdjustShockStage(uid, -(int) MathF.Round(light));

        if (!species.IsPlant)
            return;

        var nutrition = _nutrition.GetNutrition(uid);
        if (nutrition > 500)
            _nutrition.AddNutrition(uid, 500 - nutrition);

        if (light < 3 || HasAnyReagent(uid, NoPhotosynthesis))
            return;

        if (TryComp<VgBodyComponent>(uid, out var body))
            _body.HealOverallDamage((uid, body), light, 0);
        Hurt(uid, VgDamageTranslation.Toxin, -light);
        Hurt(uid, VgDamageTranslation.Oxygen, -light);
    }

    private bool HasAnyReagent(EntityUid uid, ProtoId<ReagentPrototype>[] reagents)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return false;
        }

        foreach (var reagent in reagents)
        {
            if (chemicals.ContainsPrototype(reagent))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 blend_multicolor_skin(): with more than 10 units of reagents in them, a slime person's skin takes on
    ///     their colour, and the hair follows at 80% of the skin's.
    /// </summary>
    private void SlimeSkin(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return;
        }

        // vg13 get_weighted_reagent_color(): each reagent's colour by its share of the volume.
        var blood = bloodstream.BloodReferenceSolution;
        var total = 0f;
        foreach (var (reagent, quantity) in chemicals.Contents)
        {
            if (!blood.ContainsPrototype(reagent.Prototype))
                total += quantity.Float();
        }

        if (total <= 10 || _genetics.GetSkinColor(uid) is not { } skin)
            return;

        float r = 0, g = 0, b = 0;
        foreach (var (reagent, quantity) in chemicals.Contents)
        {
            if (blood.ContainsPrototype(reagent.Prototype) ||
                !_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto))
            {
                continue;
            }

            var share = quantity.Float() / total;
            r += proto.SubstanceColor.RByte * share;
            g += proto.SubstanceColor.GByte * share;
            b += proto.SubstanceColor.BByte * share;
        }

        var weight = MathF.Min(0.5f, total / 1000);
        var blended = new Color(
            Blend(skin.RByte, r, weight),
            Blend(skin.GByte, g, weight),
            Blend(skin.BByte, b, weight));

        if (blended.RByte == skin.RByte && blended.GByte == skin.GByte && blended.BByte == skin.BByte)
            return;

        _genetics.SetSkinColor(uid, blended);
        var hair = new Color(
            (byte) MathF.Round(blended.RByte * 0.8f),
            (byte) MathF.Round(blended.GByte * 0.8f),
            (byte) MathF.Round(blended.BByte * 0.8f));
        _genetics.SetHairColor(uid, HumanoidVisualLayers.Hair, hair);
    }

    private static byte Blend(byte old, float added, float weight)
    {
        return (byte) Math.Clamp(MathF.Round((1 - weight) * old + weight * added), 0, 255);
    }

    #endregion

    #region handle_disabilities()

    private void Disabilities(Entity<VgHumanLifeComponent> ent)
    {
        // vg13 avoids stunlocks: none of it while paralysed.
        if (_status.ParalysisTicks(ent) > 1)
            return;

        // A hairball.
        if (_species.Get(ent)?.ID == "Tajaran" && _random.Prob(0.01f))
        {
            var vomit = new VgVomitEvent(Hairball: true);
            RaiseLocalEvent(ent, ref vomit);
        }

        var brain = CompOrNull<VgBodyComponent>(ent)?.BrainLoss ?? 0;
        if (brain >= 60 && _random.Prob(0.03f))
        {
            // vg13 say(): the unconscious and the mute say nothing.
            _chat.TrySendInGameICMessage(ent, Gibberish(), InGameICChatType.Speak, false);
        }
        else if (brain >= 60 && _random.Prob(0.03f))
        {
            Emote(ent, "vg-emote-drool");
        }
    }

    /// <summary>vg13 say_gibberish().</summary>
    private string Gibberish()
    {
        var pick = _random.Next(GibberishLines.Length + 2);
        if (pick == GibberishLines.Length)
        {
            return $"{_random.Pick(new[] { "", "that traitor" })} {_random.Pick(new[] { "joerge", "george", "gorge", "gdoruge" })} " +
                   $"{_random.Pick(new[] { "mellens", "melons", "mwrlins" })} is grifing me HAL;P!!!";
        }

        if (pick == GibberishLines.Length + 1)
            return $"can u give me {_random.Pick(new[] { "telikesis", "halk", "eppilapse" })}?";

        return GibberishLines[pick];
    }

    /// <summary>vg13 emote() with the default stat_allowed: only the conscious do it.</summary>
    private void Emote(EntityUid uid, string line)
    {
        if (Conscious(uid))
            _chat.VgEmoteLine(uid, Loc.GetString(line));
    }

    #endregion

    #region handle_random_events()

    private void RandomEvents(Entity<VgHumanLifeComponent> ent)
    {
        // One tick in a thousand, whoever stands in complete darkness hears something.
        if (_random.Next(1, 1001) == 1 && !_containers.IsEntityInContainer(ent) && _light.GetLumcount(ent) <= 0)
            _audio.PlayGlobal(ScarySounds, ent);

        if (!Conscious(ent))
            return;

        // Too much toxin comes back up.
        if (GetDamage(ent, VgDamageTranslation.Toxin) >= 45 &&
            TryComp<VgNutritionComponent>(ent, out var nutrition) && nutrition.Nutrition > 20)
        {
            var vomit = new VgVomitEvent();
            RaiseLocalEvent(ent, ref vomit);
        }

        // No hair for radroaches.
        if (TryComp<VgRadiationComponent>(ent, out var radiation) && radiation.Radiation >= 50 &&
            _species.Get(ent)?.NoBald != true)
        {
            if (_genetics.GetHairStyle(ent, HumanoidVisualLayers.Hair) != null)
                _genetics.SetHairStyle(ent, HumanoidVisualLayers.Hair, null);
            if (_genetics.GetHairStyle(ent, HumanoidVisualLayers.FacialHair) != null)
                _genetics.SetHairStyle(ent, HumanoidVisualLayers.FacialHair, null);
        }
    }

    #endregion

    #region handle_spaghetti()

    private void Spaghetti(EntityUid uid, float chance)
    {
        foreach (var pocket in Pockets)
        {
            if (!_inventory.TryGetSlotEntity(uid, pocket, out var item) || !IsPrototype(item.Value, BoiledSpaghetti))
                continue;

            if (!_random.Prob(chance))
                continue;

            _popup.Visible(uid,
                Loc.GetString("vg-spaghetti-spill-others", ("target", uid)),
                Loc.GetString("vg-spaghetti-spill"),
                null,
                PopupType.Small);

            // 90% of the time you stutter for a while; otherwise you can't get a word out at all.
            if (_random.Prob(0.9f))
                _status.Stutter(uid, 10);
            else
                _status.Mute(uid, 10);

            Spawn(SpaghettiSpill, Transform(uid).Coordinates);
            _audio.PlayPvs(Splat, uid);
            QueueDel(item.Value);
        }
    }

    private bool IsPrototype(EntityUid uid, EntProtoId id)
    {
        var proto = MetaData(uid).EntityPrototype;
        if (proto == null)
            return false;

        if (proto.ID == id.Id)
            return true;

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(proto.ID))
        {
            if (parent.ID == id.Id)
                return true;
        }

        return false;
    }

    #endregion

    #region handle_regular_status_updates()

    private void StatusUpdates(Entity<VgHumanLifeComponent> ent)
    {
        // vg13: the sleeping branch is only reached with no paralysis left.
        if (_status.ParalysisTicks(ent) <= 0 && _status.SleepingTicks(ent) > 0)
        {
            // vg13 handle_dreams().
            if (_random.Prob(0.05f) && !ent.Comp.Dreaming)
                StartDream(ent);

            // vg13: prob(2) && health. The mob's own "snores." needs no consciousness (stat_allowed = UNCONSCIOUS).
            if (_random.Prob(0.02f) && Health(ent) != 0)
            {
                // vg13 message_mime.
                var mime = TryComp<Content.Shared.Abilities.Mime.MimePowersComponent>(ent, out var powers) && powers.Enabled && !powers.VowBroken;
                _chat.VgEmoteLine(ent, Loc.GetString(mime ? "vg-emote-snore-mime" : "vg-emote-snore"));
            }
        }

        var druggy = _status.IsDruggy(ent);
        if (ent.Comp.Druggy && !druggy)
            _popup.Self(ent, Loc.GetString("vg-druggy-over"), null, PopupType.Small);
        ent.Comp.Druggy = druggy;
    }

    /// <summary>vg13 dream(): one to four images, 4 to 7 seconds apart, as long as the dreamer stays out cold.</summary>
    private void StartDream(Entity<VgHumanLifeComponent> ent)
    {
        ent.Comp.Dreaming = true;
        ent.Comp.DreamsLeft = _random.Next(1, 5);
        ent.Comp.DreamsSeen.Clear();
        DreamImage(ent);
    }

    private void DreamImage(Entity<VgHumanLifeComponent> ent)
    {
        int image;
        do
        {
            image = _random.Next(VgDreams.Images.Length);
        } while (!ent.Comp.DreamsSeen.Add(image));

        _popup.Self(ent, Loc.GetString("vg-dream", ("dream", VgDreams.Images[image])), null, PopupType.Small);
        ent.Comp.DreamsLeft--;
        ent.Comp.NextDream = _timing.CurTime + TimeSpan.FromSeconds(_random.Next(40, 71) / 10f);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgHumanLifeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Dreaming || now < comp.NextDream)
                continue;

            // vg13: after each image's wait, the dream breaks off unless the dreamer is paralysed, and ends with its
            // last image.
            if (_status.ParalysisTicks(uid) <= 0 || comp.DreamsLeft <= 0)
            {
                comp.Dreaming = false;
                continue;
            }

            DreamImage((uid, comp));
        }
    }

    #endregion

    private void Hurt(EntityUid uid, string type, float amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[type] = amount;
        _damageable.TryChangeDamage(uid, damage, true, false);
    }

    private float GetDamage(EntityUid uid, string type)
    {
        return TryComp<DamageableComponent>(uid, out var damageable) &&
               _damageable.GetAllDamage((uid, damageable)).DamageDict.TryGetValue(type, out var value)
            ? value.Float()
            : 0;
    }

    /// <summary>vg13 health: maxHealth less all damage.</summary>
    private float Health(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable))
            return 100;

        return 100 - _damageable.GetAllDamage((uid, damageable)).GetTotal().Float();
    }
}
