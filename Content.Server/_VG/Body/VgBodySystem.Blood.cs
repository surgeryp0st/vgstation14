using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared._VG.Body;
using Content.Shared._VG.Preferences;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Temperature.Components;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private static readonly ProtoId<DamageTypePrototype> OxygenDamage = "Asphyxiation";
    private static readonly ProtoId<DamageTypePrototype> ToxinDamage = "Poison";

    // vg13 blood levels, in vg13 units (a full human has 560).
    private const float BloodVolumeSafe = 501;
    private const float BloodVolumeWarn = 392;
    private const float BloodVolumeOkay = 336;
    private const float BloodVolumeBad = 224;
    private const float BloodVolumeSurvive = 122;

    /// <summary>
    ///     vg13: dead or cryo-cooled people don't pump blood.
    /// </summary>
    private const float MinPumpTemperature = 170;

    private static readonly string[] FaintWords = { "dizzy", "woosey", "faint" };

    /// <summary>
    ///     vg13 handle_blood()'s regeneration, in vg13 units: 0.1 a tick, 0.6 more with nutriment in the body and 1.2
    ///     more with iron (hematogen candy) or, for greys, zeta dust. Zeta dust drains 0.2 from anyone else instead.
    /// </summary>
    private float RegenerateBlood(EntityUid uid, BloodstreamComponent bloodstream)
    {
        if (!_vgSolutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
            return 0.1f;

        var grey = _species.Get(uid)?.ID == "Grey";
        var zeta = chemicals.ContainsPrototype("zetadust");
        if (zeta && !grey)
            return -0.2f;

        // vg13 M_REGEN: a big chunky boost, and twice what nutriment, iron and zeta dust give, using them up.
        var regen = Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, uid, Content.Shared._VG.Genetics.VgMutations.Regenerate);
        var mult = regen ? 2f : 1f;
        var amount = regen ? 0.5f : 0.1f;
        foreach (var (reagent, boost, present) in new[]
                 {
                     ("Nutriment", 0.6f, chemicals.ContainsPrototype("Nutriment")),
                     ("Iron", 1.2f, chemicals.ContainsPrototype("Iron")),
                     ("zetadust", 1.2f, zeta),
                 })
        {
            if (!present)
                continue;

            amount += boost * mult;
            if (regen && bloodstream.BloodSolution is { } solution)
                _vgSolutions.RemoveReagent(solution, reagent, FixedPoint2.New(0.5f));
        }

        return amount;
    }

    /// <summary>
    ///     vg13 handle_blood(). The SS14 bloodstream's blood solution is the vessel; vg13 amounts are scaled onto it.
    /// </summary>
    protected override void HandleBlood(Entity<VgBodyComponent> ent)
    {
        if (!ent.Comp.HasBlood || !TryComp<BloodstreamComponent>(ent, out var bloodstream) || _mobState.IsDead(ent))
            return;

        if (TryComp<TemperatureComponent>(ent, out var temperature) && temperature.Temperature < MinPumpTemperature)
            return;

        FixedPoint2 maxVolume = (bloodstream.BloodReferenceSolution.Volume * bloodstream.MaxVolumeModifier);
        var scale = maxVolume.Float() / VgBloodVolumeMax;
        var blood = _bloodstream.GetBloodLevel((ent, bloodstream)) * VgBloodVolumeMax;

        // Very slow regeneration.
        // vg13 anaemics only make blood up to just above the safe level, and lose what's over it now and then.
        var anemic = TryComp<VgHandicapsComponent>(ent, out var handicaps) && handicaps.Has(VgDisability.Anemia);
        if (anemic && blood > BloodVolumeSafe + 10 && Random.Prob(0.04f))
            _bloodstream.TryModifyBloodLevel((ent, bloodstream), FixedPoint2.New(-10 * scale));

        if (blood > 0 && blood < (anemic ? BloodVolumeSafe + 10 : VgBloodVolumeMax))
            _bloodstream.TryModifyBloodLevel((ent, bloodstream), FixedPoint2.New(RegenerateBlood(ent, bloodstream) * scale));

        // A damaged heart doesn't pump the blood properly, so it may as well not be there. Only for species with a
        // heart (vg13 has_organ["heart"]): mushroom people have blood but no heart.
        if (SpeciesHasOrgan(ent, VgOrgans.Heart))
        {
            if (!ent.Comp.Organs.TryGetValue(VgOrgans.Heart, out var heart))
                blood = 0;
            else if (heart.IsBroken)
                blood *= 0.2f;
            else if (heart.IsBruised)
                blood *= 0.6f;
            else if (heart.Damage > 1)
                blood *= 0.8f;
        }

        var oxygen = GetDamageOf(ent, "Oxygen");
        var word = Random.Pick(FaintWords);

        if (blood >= BloodVolumeSafe)
        {
            ent.Comp.Pale = false;
        }
        else if (blood >= BloodVolumeOkay)
        {
            if (!ent.Comp.Pale)
            {
                ent.Comp.Pale = true;
                Feel(ent, Loc.GetString("vg-blood-faint", ("word", word)));
            }
            else if (Random.Prob(blood > BloodVolumeWarn ? 0.01f : 0.03f))
            {
                Feel(ent, Loc.GetString(blood > BloodVolumeWarn ? "vg-blood-faint" : "vg-blood-very-faint", ("word", word)));
            }

            if (oxygen < 20)
                Damage(ent, OxygenDamage, 2);
        }
        else if (blood >= BloodVolumeBad)
        {
            ent.Comp.Pale = true;
            _status.Blur(ent, 2);
            Damage(ent, OxygenDamage, oxygen < 40 ? 6 : 3);
            if (Random.Prob(0.15f))
            {
                _status.Paralyse(ent, 1);
                Feel(ent, Loc.GetString("vg-blood-extremely-faint", ("word", word)));
            }
        }
        else if (blood >= BloodVolumeSurvive)
        {
            ent.Comp.Pale = true;
            _status.Blur(ent, 4);
            Damage(ent, OxygenDamage, oxygen < 60 ? 10 : 5);
            Damage(ent, ToxinDamage, 1);
            if (Random.Prob(0.15f))
            {
                _status.Paralyse(ent, Random.Next(1, 4));
                Feel(ent, Loc.GetString("vg-blood-deathly-faint", ("word", word)));
            }
        }
        else
        {
            // Kills you fast, but not too fast.
            ent.Comp.Pale = true;
            Damage(ent, OxygenDamage, 8);
            Damage(ent, ToxinDamage, 2);
            _status.Paralyse(ent, 5);
        }

        Dirty(ent);
    }

    private void Damage(EntityUid uid, ProtoId<DamageTypePrototype> type, float amount)
    {
        _damageable.TryChangeDamage(uid, new DamageSpecifier(Prototypes.Index(type), amount), true, interruptsDoAfters: false);
    }

    private float GetDamageOf(EntityUid uid, string type)
    {
        return TryComp<DamageableComponent>(uid, out var damageable) &&
               _damageable.GetAllDamage((uid, damageable)).DamageDict.TryGetValue(type, out var value)
            ? value.Float()
            : 0;
    }

    /// <summary>
    ///     A blood loss message for the mob. The client doesn't predict blood, so the server always sends it.
    /// </summary>
    private void Feel(EntityUid uid, string message)
    {
        _vgPopup.Self(uid, message, null, PopupType.MediumCaution);
    }
}
