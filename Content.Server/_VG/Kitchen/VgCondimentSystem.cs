using System.Linq;
using System.Numerics;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 condiments. See <see cref="VgCondimentComponent"/>.</summary>
public sealed class VgCondimentSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string PacketState = "packet_";
    private const string FoodSolution = "food";
    private const float Pixel = 1f / 32f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCondimentRandomFillComponent, MapInitEvent>(OnRandomFill);
        SubscribeLocalEvent<VgCondimentComponent, MapInitEvent>((Entity<VgCondimentComponent> ent, ref MapInitEvent _) => Update(ent));
        SubscribeLocalEvent<VgCondimentComponent, SolutionChangedEvent>((Entity<VgCondimentComponent> ent, ref SolutionChangedEvent _) => Update(ent));
        SubscribeLocalEvent<VgCondimentComponent, AfterInteractEvent>(OnAfterInteract, before: new[] { typeof(SolutionTransferSystem) });
    }

    /// <summary>vg13 exotic/New(): pickweight() of the list.</summary>
    private void OnRandomFill(Entity<VgCondimentRandomFillComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<VgCondimentComponent>(ent, out var condiment)
            || !_solutions.TryGetSolution(ent.Owner, condiment.Solution, out var soln)
            || ent.Comp.Reagents.Count == 0)
            return;

        var roll = _random.NextFloat() * ent.Comp.Reagents.Values.Sum();
        foreach (var (reagent, weight) in ent.Comp.Reagents)
        {
            roll -= weight;
            if (roll > 0)
                continue;
            _solutions.TryAddReagent(soln.Value, reagent, ent.Comp.Amount);
            break;
        }
    }

    private Entity<SolutionComponent>? Solution(Entity<VgCondimentComponent> ent) =>
        _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln) ? soln : null;

    /// <summary>vg13 afterattack(): onto a snack, leaving the condiment where you clicked; onto the floor with the lid open more than 1 unit.</summary>
    private void OnAfterInteract(Entity<VgCondimentComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || Solution(ent) is not { } soln)
            return;

        if (args.Target is { } target)
        {
            if (!HasComp<VgFoodComponent>(target) || !_solutions.TryGetSolution(target, FoodSolution, out var food))
                return;

            // A bottle pours into refillable food through SS14's SolutionTransferSystem, after this; it only adds the overlay.
            if (HasComp<DrainableSolutionComponent>(ent) && HasComp<RefillableSolutionComponent>(target))
            {
                if (soln.Comp.Solution.Volume > 0 && food.Value.Comp.Solution.AvailableVolume > 0)
                    PourOverlay(ent, soln, target, args.ClickLocation);
                return;
            }

            args.Handled = true;
            Pour(ent, soln, (target, null), food.Value, args.User, args.ClickLocation);
            return;
        }

        if (!args.ClickLocation.IsValid(EntityManager) || TerminatingOrDeleted(args.ClickLocation.EntityId))
            return;

        var amount = Amount(ent);
        args.Handled = true;
        if (amount <= 1)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-condiment-lid", ("floor", Loc.GetString("vg-condiment-floor"))), null);
            return;
        }
        if (soln.Comp.Solution.Volume <= 0)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-condiment-empty", ("item", ent.Owner)), null);
            return;
        }

        var spilled = _solutions.SplitSolution(soln, amount);
        _puddle.TrySpillAt(args.ClickLocation, spilled, out _);
        _vgPopup.Self(args.User, Loc.GetString("vg-condiment-spill", ("amount", spilled.Volume)), null);
    }

    private FixedPoint2 Amount(EntityUid uid) =>
        TryComp<SolutionTransferComponent>(uid, out var transfer) ? transfer.TransferAmount : FixedPoint2.New(1);

    public bool Pour(Entity<VgCondimentComponent> ent, Entity<SolutionComponent> soln, Entity<VgCondimentOverlaysComponent?> target,
        Entity<SolutionComponent> food, EntityUid? user, EntityCoordinates? click = null)
    {
        if (soln.Comp.Solution.Volume <= 0)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-condiment-empty", ("item", ent.Owner)), null);
            return false;
        }
        if (food.Comp.Solution.AvailableVolume <= 0)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-condiment-full", ("target", target.Owner)), null);
            return false;
        }

        // The overlay goes on before the pour, which may empty (and delete) a packet.
        PourOverlay(ent, soln, target.Owner, click);

        var amount = FixedPoint2.Min(Amount(ent), food.Comp.Solution.AvailableVolume);
        var moved = _solutions.SplitSolution(soln, amount);
        _solutions.TryAddSolution(food, moved);
        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-condiment-transfer", ("amount", moved.Volume), ("target", target.Owner)), null);

        return true;
    }

    private void PourOverlay(Entity<VgCondimentComponent> ent, Entity<SolutionComponent> soln, EntityUid target, EntityCoordinates? click)
    {
        if (ent.Comp.Overlay is not { } overlay)
            return;
        var color = ent.Comp.OverlayColored ? soln.Comp.Solution.GetColor(_proto) : Color.White;
        var offset = Vector2.Zero;
        if (click is { } coords)
        {
            var local = Vector2.Transform(_transform.ToMapCoordinates(coords).Position, _transform.GetInvWorldMatrix(target));
            offset = Vector2.Clamp(local / Pixel, new Vector2(-16), new Vector2(16));
        }
        AddOverlay(target, overlay, color, offset);
    }

    public void AddOverlay(Entity<VgCondimentOverlaysComponent?> target, string state, Color color, Vector2 offset)
    {
        var comp = EnsureComp<VgCondimentOverlaysComponent>(target);
        comp.Overlays.Add(new VgCondimentOverlay { State = state, Color = color, Offset = offset });
        Dirty(target.Owner, comp);
    }

    /// <summary>vg13 on_reagent_change(): the name, description and sprite of the main reagent; an emptied packet becomes trash.</summary>
    private void Update(Entity<VgCondimentComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || Solution(ent) is not { } soln)
            return;
        var solution = soln.Comp.Solution;

        if (solution.Volume <= 0)
        {
            if (ent.Comp.Packet)
            {
                if (ent.Comp.Filled)
                    Trash(ent);
                return;
            }

            Set(ent, "emptycondiment", null, null, Loc.GetString("vg-condiment-name-empty"), Loc.GetString("vg-condiment-desc-empty"));
            ent.Comp.Overlay = null;
            ent.Comp.OverlayColored = false;
            Dirty(ent);
            return;
        }

        ent.Comp.Filled = true;
        var main = solution.GetPrimaryReagentId()?.Prototype;
        _proto.TryIndex<VgCondimentPrototype>(main ?? string.Empty, out var type);
        ent.Comp.Color = solution.GetColor(_proto);
        ent.Comp.Overlay = type?.Overlay;
        ent.Comp.ColorState = type?.ColorState;
        ent.Comp.LightState = type?.LightState;
        ent.Comp.OverlayColored = type?.ColorState != null;

        if (ent.Comp.Packet)
        {
            if (type?.PacketName is { } packetName)
            {
                Set(ent, PacketState + type.Overlay, type.ColorState, type.LightState, Loc.GetString(packetName),
                    type.PacketDescription is { } packetDesc ? Loc.GetString(packetDesc) : null);
            }
            else
            {
                // vg13: a misc packet keeps its name, and shows its colour.
                ent.Comp.Overlay = null;
                ent.Comp.OverlayColored = true;
                Set(ent, PacketState, "packet_overlay", null, null, null);
            }
            Dirty(ent);
            return;
        }

        if (type?.State is { } state)
        {
            if (type.States > 1)
                state = $"{state}_{_random.Next(1, type.States + 1)}";
            var desc = type.Description is { } d ? Loc.GetString(d, ("n", _random.Next(type.Descriptions))) : null;
            Set(ent, state, type.ColorState, type.LightState, type.Name is { } n ? Loc.GetString(n) : null, desc, type.Held);
        }
        else
        {
            var name = main != null && _proto.TryIndex<ReagentPrototype>(main, out var reagent) ? reagent.LocalizedName : string.Empty;
            Set(ent, "emptycondiment", null, null, Loc.GetString("vg-condiment-name-misc"),
                Loc.GetString(solution.Contents.Count == 1 ? "vg-condiment-desc-unsure" : "vg-condiment-desc-mixed", ("reagent", name)));
        }
        Dirty(ent);
    }

    private void Set(Entity<VgCondimentComponent> ent, string state, string? colorState, string? lightState, string? name, string? desc, string? held = null)
    {
        ent.Comp.State = state;
        ent.Comp.ColorState = colorState;
        ent.Comp.LightState = lightState;
        if (name != null)
            _meta.SetEntityName(ent, name);
        if (desc != null)
            _meta.SetEntityDescription(ent, desc);
        if (!ent.Comp.Packet)
            _item.SetHeldPrefix(ent, held ?? "emptycondiment");
    }

    /// <summary>vg13 small/on_reagent_change(): the used packet takes its place, in the same hand.</summary>
    private void Trash(Entity<VgCondimentComponent> ent)
    {
        if (ent.Comp.Trash is not { } trashId)
        {
            QueueDel(ent);
            return;
        }

        var trash = Spawn(trashId, _transform.GetMapCoordinates(ent));
        if (_container.TryGetContainingContainer(ent.Owner, out var container) && _hands.IsHolding(container.Owner, ent))
        {
            _container.Remove(ent.Owner, container, force: true);
            _hands.PickupOrDrop(container.Owner, trash);
        }
        QueueDel(ent);
    }
}
