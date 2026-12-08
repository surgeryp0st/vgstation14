using Content.Server.Body.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clumsy.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles.Jobs;
using System.Numerics;
using Content.Server.Camera;
using Content.Shared._VG.Status;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Chat;

/// <summary>
///     vg13 /datum/emote/living/carbon/human/fart: a 20 s cooldown (half for the lactose intolerant), farting in the
///     face of whoever shares your tile, a bike horn for clowns, and toxic farts: with a suit over your lower half and no
///     internals you gas yourself (10-50 space drugs); with internals, everyone within two tiles without theirs gets 1-50.
///     Without a suit the gas goes nowhere, as in vg13.
/// </summary>
public sealed class VgFartSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private CameraRecoilSystem _camera = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    public const string Emote = "VgFart";
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(20);
    private const float AoeRange = 2;

    /// <summary>vg13: M_SUPER_FART adds 3 to the gas's reach and blasts everyone in it away.</summary>
    private const float SuperRange = 3;

    private static readonly SoundSpecifier FartSound = new SoundPathSpecifier("/Audio/_VG/Misc/fart.ogg");
    private static readonly SoundSpecifier ToxicSound = new SoundPathSpecifier("/Audio/_VG/Effects/superfart.ogg");
    private static readonly SoundSpecifier StrainSound = new SoundPathSpecifier("/Audio/Effects/smoke.ogg");
    private static readonly SoundSpecifier ClownSound = new SoundCollectionSpecifier("VgClownFart");
    private static readonly SoundSpecifier SadTrombone = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/sadtrombone.ogg");
    public static readonly TimeSpan SadTromboneCooldown = TimeSpan.FromSeconds(60);

    public override void Initialize()
    {
        SubscribeLocalEvent<VgBodyComponent, BeforeEmoteEvent>(OnBeforeEmote);
        SubscribeLocalEvent<VgBodyComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<VgBodyComponent, VgSuperFartDoAfterEvent>(OnSuperFart);
    }

    private TimeSpan CooldownOf(EntityUid uid)
    {
        var dna = CompOrNull<VgDnaComponent>(uid);
        return dna != null && dna.Mutations.Contains(VgMutations.Lactose) ? Cooldown / 2 : Cooldown;
    }

    private void OnBeforeEmote(Entity<VgBodyComponent> ent, ref BeforeEmoteEvent args)
    {
        if (args.Emote.ID != Emote)
            return;

        var farter = EnsureComp<VgFarterComponent>(ent);
        if (_timing.CurTime - farter.LastFart > CooldownOf(ent))
            return;

        args.Cancel();
        _chat.TrySendInGameICMessage(ent, Loc.GetString("vg-emote-fart-strain"), InGameICChatType.Emote, false,
            ignoreActionBlocker: true);
    }

    /// <summary>
    ///     vg13 /datum/emote/living/deathgasp: the last breath of the clumsy, and of anyone with honk serum in them,
    ///     comes with a sad trombone, once a minute at most.
    /// </summary>
    private void OnDeathgasp(EntityUid uid)
    {
        var clumsy = _statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(uid);
        if (!clumsy && !(TryComp<BloodstreamComponent>(uid, out var blood) &&
                         _solutions.ResolveSolution(uid, blood.BloodSolutionName, ref blood.BloodSolution, out var chemicals) &&
                         chemicals.ContainsPrototype("honkserum")))
        {
            return;
        }

        var farter = EnsureComp<VgFarterComponent>(uid);
        if (_timing.CurTime - farter.LastDeathgasp < SadTromboneCooldown)
            return;

        farter.LastDeathgasp = _timing.CurTime;
        _audio.PlayPvs(SadTrombone, uid, AudioParams.Default.WithVolume(-2).WithVariation(0.125f));
    }

    private void OnEmote(Entity<VgBodyComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID.EndsWith("Deathgasp"))
            OnDeathgasp(ent);

        if (args.Emote.ID != Emote)
            return;

        EnsureComp<VgFarterComponent>(ent).LastFart = _timing.CurTime;
        var coords = Transform(ent).Coordinates;

        // In the face of whoever's on your tile.
        foreach (var other in _lookup.GetEntitiesInRange<VgBodyComponent>(coords, 0.3f))
        {
            if (other.Owner == ent.Owner)
                continue;
            _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-in-face",
                ("user", VgHtml.Escape(Name(ent))), ("target", VgHtml.Escape(Name(other))))), null, null);
        }

        var dna = CompOrNull<VgDnaComponent>(ent);
        var super = dna != null && dna.Mutations.Contains(VgMutations.SuperFart);
        var range = AoeRange + (super ? SuperRange : 0);
        var farted = false;
        if (dna != null && dna.Mutations.Contains(VgMutations.ToxicFarts))
        {
            _audio.PlayPvs(ToxicSound, ent, AudioParams.Default.WithVolume(-3));
            ToxicFart(ent, coords, range);
            farted = true;
        }

        if (super)
        {
            // vg13: hunch down for three seconds, then let go.
            _audio.PlayPvs(StrainSound, ent);
            _vgPopup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-hunch", ("user", VgHtml.Escape(Name(ent))))), null, null);
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, TimeSpan.FromSeconds(3), new VgSuperFartDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
            });
            return;
        }

        if (farted)
            return;

        var clown = _minds.TryGetMind(ent, out var mind, out _) && _jobs.MindTryGetJobId(mind, out var job) && job == "Clown";
        _audio.PlayPvs(clown ? ClownSound : FartSound, ent, AudioParams.Default.WithVolume(-3).WithVariation(0.125f));
    }

    /// <summary>vg13 M_SUPER_FART after the do_after: everyone within five tiles knocked down, stunned and pushed away.</summary>
    private void OnSuperFart(Entity<VgBodyComponent> ent, ref VgSuperFartDoAfterEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (args.Cancelled)
        {
            _vgPopup.Self(ent, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-interrupted")), null);
            return;
        }

        SuperFart(ent);
    }

    public void SuperFart(EntityUid uid)
    {
        var size = _random.Pick(new[] { "tremendous", "gigantic", "colossal" });
        _vgPopup.Visible(uid, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-super", ("user", VgHtml.Escape(Name(uid))), ("size", size))), null, null);
        _audio.PlayPvs(ToxicSound, uid);

        var origin = _transform.GetMapCoordinates(uid);
        var range = AoeRange + SuperRange;
        foreach (var other in _lookup.GetEntitiesInRange<VgStatusComponent>(origin, range + 0.5f))
        {
            if (!_interaction.InRangeUnobstructed(uid, other.Owner, range + 0.5f))
                continue;

            _camera.KickCamera(other, _random.NextVector2(0.5f));
            if (other.Owner == uid)
                continue;

            _vgPopup.Self(other, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-flying")), null);
            _status.Knockdown(other, 5);
            _status.Stun(other, 5);

            // vg13 step_away() three times.
            var away = _transform.GetMapCoordinates(other).Position - origin.Position;
            away = away.LengthSquared() < 0.01f ? _random.NextVector2(1f) : Vector2.Normalize(away);
            _throwing.TryThrow(other, away * 3, 10f, uid, recoil: false);
        }

        if (_gravity.IsWeightless(uid))
        {
            _vgPopup.Self(uid, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-space")), null);
            var facing = Transform(uid).LocalRotation.ToWorldVec();
            _throwing.TryThrow(uid, facing * 5, 5f, recoil: false);
        }
    }

    private void ToxicFart(EntityUid uid, Robust.Shared.Map.EntityCoordinates coords, float range)
    {
        if (!_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) || !CoversLowerTorso(suit.Value))
            return;

        if (!_internals.AreInternalsWorking(uid))
        {
            _vgPopup.Self(uid, VgHtml.ToMarkup(Loc.GetString("vg-emote-fart-gas-self")), null);
            Drug(uid, _random.Next(10, 51));
            return;
        }

        foreach (var other in _lookup.GetEntitiesInRange<BloodstreamComponent>(coords, range + 0.5f))
        {
            if (_internals.AreInternalsWorking(other) || !_interaction.InRangeUnobstructed(uid, other.Owner, range + 0.5f))
                continue;
            Drug(other, _random.Next(1, 51));
        }
    }

    private bool CoversLowerTorso(EntityUid item)
    {
        if (_clothing.Get(item) is not { Coverage.Count: > 0 } clothing)
            return false;

        foreach (var part in clothing.Coverage)
        {
            if ((part & VgBodyParts.LowerTorso) != 0)
                return true;
        }

        return false;
    }

    private void Drug(EntityUid uid, int amount)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood))
            return;

        var solution = new Solution();
        solution.AddReagent("SpaceDrugs", amount);
        _bloodstream.TryAddToBloodstream((uid, blood), solution);
    }
}

/// <summary>vg13 lastFart.</summary>
[RegisterComponent]
public sealed partial class VgFarterComponent : Component
{
    [ViewVariables]
    public TimeSpan LastFart = TimeSpan.MinValue / 2;

    [ViewVariables]
    public TimeSpan LastDeathgasp = TimeSpan.MinValue / 2;
}
