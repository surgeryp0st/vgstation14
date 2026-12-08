using Content.Server.Chat.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Random;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     Reagents that make a mob speak: vg13 <c>M.say()</c> from a reagent (<see cref="VgReagentSayEvent"/>), and
///     vg13 piccolyn on_mob_life(): a conscious mob with health of 90 or more and under 10 brain damage thanks the
///     nearest conscious human in sight wearing a medical uniform, by first name, and the piccolyn is gone. Not ported:
///     thanking medical borgs (no vg13 borg modules).
/// </summary>
public sealed class VgReagentSpeechSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private Content.Shared.Interaction.SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>vg13 view() range.</summary>
    private const float ViewRange = 7;

    /// <summary>vg13's medical_uniforms_list, as parts of SS14's jumpsuit and jumpskirt ids.</summary>
    private static readonly string[] MedicalUniforms =
        { "CMO", "MedicalDoctor", "SeniorPhysician", "Paramedic", "Chemistry", "Genetics", "Virology", "ERTMedic" };

    private const int Thanks = 23;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformComponent, VgThankDoctorEvent>(OnThank);
        SubscribeLocalEvent<TransformComponent, VgReagentSayEvent>(OnSay);
        SubscribeLocalEvent<VgMetabolismComponent, Content.Shared.Speech.AccentGetEvent>(OnAccent);
    }

    /// <summary>
    ///     vg13 say(): on hyperzine (or cocaine, or liquid PCP) the words run together, "motor mouth".
    /// </summary>
    private void OnAccent(Entity<VgMetabolismComponent> ent, ref Content.Shared.Speech.AccentGetEvent args)
    {
        if (!EntityManager.System<VgMetabolismSystem>().HasHyperzine(ent, out var motorMouth) || !motorMouth)
            return;

        args.Message = args.Message.Replace(" ", "").Replace(",", "").Replace(";", "").Replace("-", "");
    }

    private void OnSay(EntityUid uid, TransformComponent xform, ref VgReagentSayEvent args)
    {
        _chat.TrySendInGameICMessage(uid, args.Line, InGameICChatType.Speak, false);
    }

    private void OnThank(EntityUid uid, TransformComponent xform, ref VgThankDoctorEvent args)
    {
        Thank(uid, args.Reagent);
    }

    /// <summary>
    ///     Called for the mob with piccolyn in it.
    /// </summary>
    public void Thank(EntityUid uid, string reagent)
    {
        if (!_mobState.IsAlive(uid) || 100 - _damageable.GetTotalDamage(uid).Float() < 90)
            return;
        if (TryComp<VgBodyComponent>(uid, out var body) && body.BrainLoss >= 10)
            return;

        EntityUid? doctor = null;
        var best = float.MaxValue;
        var coords = _transform.GetMapCoordinates(uid);
        foreach (var other in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(coords, ViewRange))
        {
            if (other.Owner == uid || !_mobState.IsAlive(other) || !IsDoctor(other))
                continue;

            var distance = (_transform.GetMapCoordinates(other).Position - coords.Position).Length();
            if (distance >= best || !_interaction.InRangeUnobstructed(uid, other.Owner, ViewRange))
                continue;

            best = distance;
            doctor = other;
        }

        if (doctor == null)
            return;

        var name = Name(doctor.Value).Split(' ')[0];
        var line = Loc.GetString($"vg-piccolyn-thanks-{_random.Next(Thanks)}", ("doctor", name));
        _chat.TrySendInGameICMessage(uid, line, InGameICChatType.Speak, false);

        if (TryComp<BloodstreamComponent>(uid, out var bloodstream) &&
            _solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            _solutions.RemoveReagent(bloodstream.BloodSolution.Value, reagent, chemicals.GetTotalPrototypeQuantity(reagent));
        }
    }

    private bool IsDoctor(EntityUid uid)
    {
        if (!_inventory.TryGetSlotEntity(uid, "jumpsuit", out var suit) ||
            MetaData(suit.Value).EntityPrototype?.ID is not { } id)
        {
            return false;
        }

        foreach (var part in MedicalUniforms)
        {
            if (id.Contains(part))
                return true;
        }
        return false;
    }
}
