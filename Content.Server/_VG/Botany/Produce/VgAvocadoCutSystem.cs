using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Produce;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Produce;

/// <summary>
///     vg13 avocado attackby(): a blade halves a whole avocado (a half with the pit and one without, each with half its
///     reagents, one of them in your hand), and takes the pit out of a half (the pit, a seed of its line, and a pitted
///     half with its reagents).
/// </summary>
public sealed class VgAvocadoCutSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VgSliceableSystem _sliceable = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public static readonly EntProtoId Half = "VgProduceAvocadoCut";
    public static readonly EntProtoId Pitted = "VgProduceAvocadoCutPitted";
    public static readonly EntProtoId Pit = "VgSeedsAvocadoseedWhole";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAvocadoComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgAvocadoComponent, MapInitEvent>(OnMapInit);
    }

    /// <summary>vg13 cut: plantname = null, so a half isn't fed to the seed extractor for a second line of seeds.</summary>
    private void OnMapInit(Entity<VgAvocadoComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Cut)
            RemComp<VgGrownComponent>(ent);
    }

    private void OnInteractUsing(Entity<VgAvocadoComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || _sliceable.BladeSharpness(args.Used) == null)
            return;

        if (ent.Comp.Cut)
        {
            if (!ent.Comp.Pit)
                return;
            args.Handled = true;
            RemovePit(ent, args.User, args.Used);
            return;
        }

        args.Handled = true;
        Halve(ent, args.User, args.Used);
    }

    /// <summary>The avocado's line: the grown's, or the one a half kept for its pit.</summary>
    private (ProtoId<VgSeedPrototype>? Seed, VgSeedData? Data) Line(Entity<VgAvocadoComponent> ent) =>
        TryComp<VgGrownComponent>(ent, out var grown) ? (grown.Seed, grown.Data) : (ent.Comp.PitSeed, ent.Comp.PitData);

    public void Halve(Entity<VgAvocadoComponent> ent, EntityUid user, EntityUid blade)
    {
        var coords = Transform(ent).Coordinates;
        var (seed, data) = Line(ent);
        var withPit = Spawn(Half, coords);
        var pitted = Spawn(Pitted, coords);
        var half = Comp<VgAvocadoComponent>(withPit);
        half.PitSeed = seed;
        half.PitData = data;
        Share(ent, withPit, 0.5f);
        Share(ent, pitted, 1f);

        _vgPopup.Visible(user, Loc.GetString("vg-avocado-halve-others", ("user", user), ("food", ent.Owner), ("blade", blade)),
            Loc.GetString("vg-avocado-halve-self", ("food", ent.Owner), ("blade", blade)), null);
        var hand = _random.Prob(0.5f) ? withPit : pitted;
        QueueDel(ent);
        _hands.PickupOrDrop(user, hand);
    }

    public void RemovePit(Entity<VgAvocadoComponent> ent, EntityUid user, EntityUid blade)
    {
        var coords = Transform(ent).Coordinates;
        var pit = Spawn(Pit, coords);
        var (seed, data) = Line(ent);
        if (_grown.GetSeed(seed, data) != null && TryComp<VgSeedPacketComponent>(pit, out var packet))
        {
            // As VgGrownSystem.SpawnPacket: a harvest of a roundstart line holds the prototype's own data.
            var roundstart = data == null ||
                             seed is { } id && _proto.TryIndex(id, out var proto) && ReferenceEquals(proto.Seed, data);
            packet.Seed = roundstart ? seed : null;
            packet.Data = roundstart ? null : data;
            _grown.UpdatePacket((pit, packet));
        }

        var pitted = Spawn(Pitted, coords);
        Share(ent, pitted, 1f);
        _vgPopup.Visible(user, Loc.GetString("vg-avocado-pit-others", ("user", user), ("food", ent.Owner), ("blade", blade)),
            Loc.GetString("vg-avocado-pit-self", ("food", ent.Owner), ("blade", blade)), null);
        QueueDel(ent);
        _hands.PickupOrDrop(user, pitted);
    }

    /// <summary>vg13 reagents.trans_to(): the half starts empty and gets this share of what's left.</summary>
    private void Share(EntityUid from, EntityUid to, float fraction)
    {
        if (!_solutions.TryGetSolution(from, VgGrownSystem.Solution, out var fromSoln, out var fromSolution) ||
            !_solutions.TryGetSolution(to, VgGrownSystem.Solution, out var toSoln, out var toSolution))
        {
            return;
        }

        _solutions.RemoveAllSolution(toSoln.Value);
        var amount = fromSolution.Volume * fraction;
        if (toSolution.MaxVolume < amount)
            _solutions.SetCapacity(toSoln.Value, amount);
        _solutions.TryAddSolution(toSoln.Value, _solutions.SplitSolution(fromSoln.Value, amount));
    }
}
