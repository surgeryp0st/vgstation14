using Content.Server.Stack;
using Content.Shared._VG.Economy;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Storage;
using Content.Shared.Cargo.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._VG.Economy;

/// <summary>
/// vg13's credit chips: dispense_cash, and SS14's spesos turned into chips wherever they spawn
/// (loot tables, fills, cargo), since vg13 cash replaces them. Also flips coins.
/// </summary>
public sealed partial class VgCashSystem : SharedVgCashSystem
{
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private VgStorageSystem _vgStorage = default!;

    /// <summary>Above this, vg13 dispenses one chip worth the whole amount.</summary>
    public const int SingleChipAbove = 100000;

    private readonly List<EntityUid> _spesos = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CashComponent, MapInitEvent>(OnSpesosInit);
        SubscribeLocalEvent<VgCoinComponent, MapInitEvent>(OnCoinInit);
        SubscribeLocalEvent<VgCoinComponent, UseInHandEvent>(OnCoinUse);
        SubscribeLocalEvent<VgCoinComponent, LandEvent>(OnCoinLand);
    }

    /// <summary>
    /// vg13's dispense_cash: the amount as chips, largest first, at most ten to a stack.
    /// </summary>
    public List<EntityUid> DispenseCash(int amount, EntityCoordinates coords)
    {
        var spawned = new List<EntityUid>();
        if (amount <= 0)
            return spawned;

        if (amount > SingleChipAbove)
        {
            var chip = Spawn("VgSpaceCashN", coords);
            Comp<VgCashComponent>(chip).Worth = amount;
            Dirty(chip, Comp<VgCashComponent>(chip));
            _meta.SetEntityName(chip, Loc.GetString("vg-cash-chip-name", ("worth", amount)));
            spawned.Add(chip);
            return spawned;
        }

        foreach (var (worth, proto) in Denominations)
        {
            var count = amount / worth;
            amount %= worth;
            while (count > 0)
            {
                var n = Math.Min(count, MaxStack);
                var chip = Spawn(proto, coords);
                _stack.SetCount(chip, n);
                spawned.Add(chip);
                count -= n;
            }
        }

        return spawned;
    }

    /// <summary>Dispenses the amount where <paramref name="where"/> is: in its container if it's in one, otherwise on the floor.</summary>
    public List<EntityUid> DispenseCashAt(int amount, EntityUid where)
    {
        var chips = DispenseCash(amount, _transform.GetMoverCoordinates(where));
        if (_container.TryGetContainingContainer((where, null, null), out var container))
        {
            foreach (var chip in chips)
                _container.Insert(chip, container);
        }
        return chips;
    }

    private void OnSpesosInit(Entity<CashComponent> ent, ref MapInitEvent args)
    {
        // Next tick: a fill spawns its contents before putting them in the container.
        _spesos.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_spesos.Count == 0)
            return;

        // The chips stand in for spawned contents, so they skip vg13's bag limits as those do.
        using var spawning = _vgStorage.SpawningContents();
        foreach (var uid in _spesos)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<StackComponent>(uid, out var stack) || stack.StackTypeId != "Credit")
                continue;
            // Out of the way first, so the chips get the room it took up in a bag.
            var amount = stack.Count;
            var coords = _transform.GetMoverCoordinates(uid);
            _container.TryGetContainingContainer((uid, null, null), out var container);
            Del(uid);
            foreach (var chip in DispenseCash(amount, coords))
            {
                if (container != null)
                    _container.Insert(chip, container);
            }
        }
        _spesos.Clear();
    }

    private void OnCoinInit(Entity<VgCoinComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Side = _random.Prob(0.5f) ? VgCoinSide.Heads : VgCoinSide.Tails;
        Dirty(ent);
    }

    private VgCoinSide Flip(Entity<VgCoinComponent> ent)
    {
        // vg13: heads or tails, and one in a thousand lands on its side.
        ent.Comp.Side = _random.Prob(0.001f) ? VgCoinSide.Side
            : _random.Prob(0.5f) ? VgCoinSide.Heads : VgCoinSide.Tails;
        Dirty(ent);
        return ent.Comp.Side;
    }

    private void OnCoinUse(Entity<VgCoinComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var side = SideText(Flip(ent));
        _popup.Visible(args.User,
            Loc.GetString("vg-coin-flip-others", ("user", args.User), ("coin", ent.Owner), ("side", side)),
            Loc.GetString("vg-coin-flip-self", ("coin", ent.Owner), ("side", side)),
            null,
            Content.Shared.Popups.PopupType.Small);
    }

    private void OnCoinLand(Entity<VgCoinComponent> ent, ref LandEvent args)
    {
        var side = SideText(Flip(ent));
        _popup.Visible(ent,
            Loc.GetString("vg-coin-land", ("coin", ent.Owner), ("side", side)),
            null,
            null,
            Content.Shared.Popups.PopupType.Small);
    }
}
