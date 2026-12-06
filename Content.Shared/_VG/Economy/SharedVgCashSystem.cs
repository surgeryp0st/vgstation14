using Content.Shared.Examine;
using Content.Shared.Stacks;

namespace Content.Shared._VG.Economy;

/// <summary>vg13 credit chips and coins: their worth and examine text.</summary>
public abstract partial class SharedVgCashSystem : EntitySystem
{
    [Dependency] private SharedStackSystem _stack = default!;

    /// <summary>vg13's moneytypes, largest first: the chip each denomination spawns as.</summary>
    public static readonly (int Worth, string Proto)[] Denominations =
    {
        (1000, "VgSpaceCash1000"),
        (100, "VgSpaceCash100"),
        (10, "VgSpaceCash10"),
        (1, "VgSpaceCash"),
    };

    /// <summary>Most chips one stack holds.</summary>
    public const int MaxStack = 10;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCashComponent, ExaminedEvent>(OnCashExamined);
        SubscribeLocalEvent<VgCoinComponent, ExaminedEvent>(OnCoinExamined);
    }

    /// <summary>vg13's get_total: the stack's worth in credits.</summary>
    public int GetWorth(Entity<VgCashComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return 0;
        return ent.Comp.Worth * _stack.GetCount(ent.Owner);
    }

    private void OnCashExamined(Entity<VgCashComponent> ent, ref ExaminedEvent args)
    {
        var count = _stack.GetCount(ent.Owner);
        if (count > 1)
            args.PushMarkup(Loc.GetString("vg-cash-examine-stack", ("count", count)));
        args.PushMarkup(Loc.GetString("vg-cash-examine-worth", ("worth", GetWorth(ent.AsNullable()))));
    }

    private void OnCoinExamined(Entity<VgCoinComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-coin-examine", ("coin", ent.Owner), ("side", SideText(ent.Comp.Side))));
    }

    public string SideText(VgCoinSide side) => Loc.GetString(side switch
    {
        VgCoinSide.Heads => "vg-coin-heads",
        VgCoinSide.Tails => "vg-coin-tails",
        _ => "vg-coin-side",
    });
}
