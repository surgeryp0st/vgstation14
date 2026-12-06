using Robust.Shared.Random;
using System.Linq;
using Content.Shared.Medical.Cryogenics;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Status;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Standing;
using Robust.Shared.Containers;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 /datum/immune_system: antibodies against each antigen, which keep pathogens out, shut down their later
///     stages' effects, and finally drive them off.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgStatusSystem _vgStatus = default!;
    [Dependency] private Content.Shared.Damage.Systems.DamageableSystem _damageable = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;

    /// <summary>
    ///     vg13 immune_system/New(): rare antibodies 1-15 (5% of the time 10 more), common 10-30, blood 10-20 with
    ///     12-15 more for the mob's own blood type (and O for everyone).
    /// </summary>
    private void EnsureAntibodies(Entity<VgDiseaseCarrierComponent> ent)
    {
        if (ent.Comp.Antibodies.Count > 0)
            return;

        var bloodType = CompOrNull<VgDnaComponent>(ent)?.BloodType;
        foreach (var antigen in VgAntigens.All)
        {
            float value = 0;
            if (VgAntigens.RareFamily.Contains(antigen))
            {
                value = _random.Next(1, 16);
                if (_random.Prob(0.05f))
                    value += 10;
            }
            else if (VgAntigens.CommonFamily.Contains(antigen))
            {
                value = _random.Next(10, 31);
            }
            else if (VgAntigens.BloodFamily.Contains(antigen))
            {
                value = _random.Next(10, 21);
                if (bloodType != null)
                {
                    var own = antigen switch
                    {
                        VgAntigens.O => true,
                        VgAntigens.A => bloodType.Contains('A'),
                        VgAntigens.B => bloodType.Contains('B'),
                        VgAntigens.Rh => bloodType.Contains('+'),
                        _ => false,
                    };
                    if (own)
                        value += _random.Next(12, 16);
                }
            }

            ent.Comp.Antibodies[antigen] = value;
        }
    }

    public float Antibody(EntityUid uid, string antigen)
    {
        return TryComp<VgDiseaseCarrierComponent>(uid, out var carrier) ? carrier.Antibodies.GetValueOrDefault(antigen) : 0;
    }

    public void SetAntibody(EntityUid uid, string antigen, float value)
    {
        if (TryComp<VgDiseaseCarrierComponent>(uid, out var carrier))
            carrier.Antibodies[antigen] = Math.Clamp(value, 0, 100);
    }

    public bool IsOverloaded(EntityUid uid)
    {
        return TryComp<VgDiseaseCarrierComponent>(uid, out var carrier) && carrier.Overloaded;
    }

    /// <summary>
    ///     vg13 GetImmunity(): the strength antibodies are multiplied by (halved for martians, doubled by hulk).
    /// </summary>
    public float EffectiveImmuneStrength(Entity<VgDiseaseCarrierComponent> ent)
    {
        var strength = ent.Comp.ImmuneStrength;
        if (TryComp<VgDnaComponent>(ent, out var dna) && dna.Mutations.Contains(VgMutations.Hulk))
            strength *= 2;
        return strength;
    }

    /// <summary>
    ///     vg13 immune_system CanInfect(): a single antibody strong enough keeps the pathogen out (and drives it off).
    ///     After an overload nothing is kept out.
    /// </summary>
    public bool CanInfect(Entity<VgDiseaseCarrierComponent> ent, VgDisease disease)
    {
        if (ent.Comp.Overloaded)
            return true;

        EnsureAntibodies(ent);
        foreach (var antigen in disease.Antigens)
        {
            if (ent.Comp.ImmuneStrength * ent.Comp.Antibodies.GetValueOrDefault(antigen) >= disease.Strength)
                return false;
        }

        return true;
    }

    /// <summary>
    ///     vg13 GetImmuneData(): the highest stage whose effects the antibodies haven't shut down yet, and the highest
    ///     antibody concentration against this pathogen. The less robust, the sooner later stages go quiet.
    /// </summary>
    public (int ActiveStage, float Concentration) GetImmuneData(Entity<VgDiseaseCarrierComponent> ent, VgDisease disease)
    {
        var lowestStage = disease.Stage;
        var highest = 0f;
        var strength = EffectiveImmuneStrength(ent);
        var subdivision = (disease.Strength - disease.Robustness * disease.Strength / 100) / disease.MaxStage;

        foreach (var antigen in disease.Antigens)
        {
            var concentration = strength * ent.Comp.Antibodies.GetValueOrDefault(antigen);
            highest = Math.Max(highest, concentration);
            for (var i = lowestStage; i > 0; i--)
            {
                if (concentration > disease.Strength - i * subdivision)
                    lowestStage = i - 1;
            }
        }

        return (lowestStage, highest);
    }

    private void OnAntipathogenic(Entity<VgDiseaseCarrierComponent> ent, ref VgAntipathogenicEvent args)
    {
        ApplyAntipathogenics(ent, args.Threshold, args.Antigens, args.Multiplier);
    }

    /// <summary>
    ///     vg13 ApplyAntipathogenics(): raises the antibodies against what the mob carries towards the threshold,
    ///     faster lying down, in bed, asleep, in cryo; past it, rarely and ever more rarely, up to 100.
    /// </summary>
    public void ApplyAntipathogenics(Entity<VgDiseaseCarrierComponent> ent, float threshold, IReadOnlyCollection<string>? only = null,
        float multiplier = 1)
    {
        if (ent.Comp.Overloaded)
            return;

        EnsureAntibodies(ent);
        var tally = RestTally(ent);
        foreach (var disease in ent.Comp.Diseases.Values.ToList())
        {
            foreach (var antigen in disease.Antigens)
            {
                if (only is { Count: > 0 } && !only.Contains(antigen))
                    continue;

                var value = ent.Comp.Antibodies.GetValueOrDefault(antigen);
                if (value < threshold)
                {
                    ent.Comp.Antibodies[antigen] = Math.Min(value + tally * multiplier, threshold);
                }
                else if (_random.Prob(Math.Clamp(threshold / 100f, 0, 1)) && _random.Prob(Math.Clamp(tally / 10f, 0, 1)) &&
                         _random.Prob(Math.Clamp((100 - value) / (100 - threshold), 0, 1)))
                {
                    // Smaller and smaller chance for further increase.
                    ent.Comp.Antibodies[antigen] = Math.Min(value + 1, 100);
                }
            }
        }
    }

    /// <summary>
    ///     vg13's tally in ApplyAntipathogenics(): 0.5, 1 lying down, 2 in a bed, up to 4 asleep in a bed; 2 in cryo.
    /// </summary>
    private float RestTally(EntityUid uid)
    {
        var tally = 0.5f;
        if (_container.TryGetContainingContainer((uid, null, null), out var container) &&
            HasComp<CryoPodComponent>(container.Owner))
        {
            return tally + 1.5f;
        }

        if (!_standing.IsDown(uid))
            return tally;

        tally += 0.5f;
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } strap &&
            HasComp<Content.Shared.Bed.Components.HealOnBuckleComponent>(strap))
        {
            tally += 1;
        }

        if (_vgStatus.IsAsleep(uid) || HasComp<SleepingComponent>(uid))
            tally += tally < 2 ? 1 : 2;

        return tally;
    }

    /// <summary>
    ///     vg13 ApplyVaccine(): 20 more antibodies against each antigen in the vaccine.
    /// </summary>
    public void ApplyVaccine(EntityUid uid, IEnumerable<string> antigens)
    {
        if (!TryComp<VgDiseaseCarrierComponent>(uid, out var carrier) || carrier.Overloaded)
            return;

        EnsureAntibodies((uid, carrier));
        foreach (var antigen in antigens)
        {
            carrier.Antibodies[antigen] = Math.Min(carrier.Antibodies.GetValueOrDefault(antigen) + 20, 100);
        }
    }

    private void OnImmuneOverload(Entity<VgDiseaseCarrierComponent> ent, ref VgImmuneOverloadEvent args)
    {
        if (ent.Comp.Overloaded || ent.Comp.Diseases.Count == 0)
            return;

        // vg13 radium: the stronger a virus, the likelier it sets the immune system off.
        foreach (var disease in ent.Comp.Diseases.Values)
        {
            if (_random.Prob(Math.Clamp(disease.Strength / 200f, 0, 1)))
            {
                Overload(ent);
                return;
            }
        }
    }

    /// <summary>
    ///     vg13 Overload(): a terrible fever wipes out every infection, at the cost of toxins, radiation, vomiting and
    ///     the immune system itself.
    /// </summary>
    public void Overload(Entity<VgDiseaseCarrierComponent> ent)
    {
        var toxin = new DamageSpecifier();
        toxin.DamageDict["Toxin"] = 100;
        _damageable.TryChangeDamage(ent.Owner, toxin, true);
        _radiation.Add(ent.Owner, 50);

        if (TryComp<Content.Shared.Temperature.Components.TemperatureComponent>(ent, out var temp))
            _temperature.VgSetTemperature((ent, temp), Math.Max(temp.Temperature, HeatDamageLimit));

        Self(ent, "vg-disease-overload");
        var vomit = new VgVomitEvent(true);
        RaiseLocalEvent(ent, ref vomit);

        foreach (var key in ent.Comp.Diseases.Keys.ToList())
        {
            Cure(ent, key);
        }

        ent.Comp.ImmuneStrength = 0;
        ent.Comp.Overloaded = true;
    }

    /// <summary>
    ///     vg13 immune_system transfer_to(): a monkeyed or humanized mob keeps its antibodies.
    /// </summary>
    public void TransferImmunity(EntityUid from, EntityUid to)
    {
        if (!TryComp<VgDiseaseCarrierComponent>(from, out var source) || !TryComp<VgDiseaseCarrierComponent>(to, out var target))
            return;

        target.ImmuneStrength = source.ImmuneStrength;
        target.Overloaded = source.Overloaded;
        target.Antibodies = new Dictionary<string, float>(source.Antibodies);
    }
}
