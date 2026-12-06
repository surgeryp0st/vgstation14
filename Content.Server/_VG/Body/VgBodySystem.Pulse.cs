using Content.Shared.Body.Components;
using Content.Shared.GameTicking;
using Content.Shared._VG.Body;
using Content.Shared._VG.Life;
using Content.Shared._VG.Temperature;
using Content.Shared.Chemistry.Components;
using Content.Shared.Mobs;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>
    ///     vg13 tachycardics: reagents that raise the pulse a step.
    /// </summary>
    private static readonly HashSet<string> Tachycardics = new()
    {
        "Coffee", "inaprovaline", "hyperzine", "nitroglycerin", "Nicotine", "cocaine", "caffeine",
    };

    /// <summary>
    ///     vg13 bradycardics: reagents that lower it a step.
    /// </summary>
    private static readonly HashSet<string> Bradycardics = new()
    {
        "Neurotoxin", "cryoxadone", "clonexadone", "SpaceDrugs", "stoxin", "curare", "mescaline", "valerenic_acid",
    };

    /// <summary>
    ///     vg13 heartstopper: reagents that stop the heart (zombie powder).
    /// </summary>
    private static readonly HashSet<string> Heartstoppers = new() { "zombiepowder" };

    /// <summary>
    ///     vg13 BLOOD_VOLUME_BAD, in vg13 units.
    /// </summary>
    private const float PulseBloodVolumeBad = 224;

    protected override void HandlePulse(Entity<VgBodyComponent> ent, int lifeTick)
    {
        ent.Comp.PulseTick = lifeTick;
        if (lifeTick % 5 != 0)
            return;

        ent.Comp.Pulse = Pulse(ent);
    }

    private VgPulse Pulse(Entity<VgBodyComponent> ent)
    {
        if (TryComp<VgBodyTemperatureComponent>(ent, out var temperature))
        {
            if (temperature.Hypothermia == VgHypothermia.Severe)
                return VgPulse.TooSlow;
            if (temperature.Hypothermia == VgHypothermia.Profound)
                return VgPulse.None;
        }

        if (!ent.Comp.HasBlood || _mobState.IsDead(ent))
            return VgPulse.None;

        var pulse = VgPulse.Normal;
        if (!TryComp<BloodstreamComponent>(ent, out var bloodstream))
            return pulse;

        if (MathF.Round(_bloodstream.GetBloodLevel((ent, bloodstream)) * VgBloodVolumeMax) <= PulseBloodVolumeBad)
            pulse = VgPulse.Thready;

        if (!_vgSolutions.ResolveSolution(ent.Owner, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out Solution? chemicals))
            return pulse;

        foreach (var quantity in chemicals.Contents)
        {
            var id = quantity.Reagent.Prototype;
            if (Bradycardics.Contains(id) && pulse is <= VgPulse.Thready and >= VgPulse.Normal)
                pulse--;
            if (Tachycardics.Contains(id) && pulse is <= VgPulse.Fast and >= VgPulse.None)
                pulse++;
            if (Heartstoppers.Contains(id))
                pulse = VgPulse.None;
        }

        return pulse;
    }

    /// <summary>
    ///     vg13 death(): <c>tod = worldtime2text()</c>, cleared again by a revival.
    /// </summary>
    private void OnMobStateChanged(Entity<VgBodyComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            ent.Comp.TimeOfDeath = VgTime.WorldTimeText(_ticker.RoundDuration());
        else if (args.OldMobState == MobState.Dead)
            ent.Comp.TimeOfDeath = null;
        else
            return;

        Dirty(ent);
    }
}
