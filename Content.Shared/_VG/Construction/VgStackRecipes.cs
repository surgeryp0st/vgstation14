using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Construction;

/// <summary>
///     vg13's recipes for one kind of stack (its `recipes` list: metal_recipes, glass_recipes, ...), generated from the
///     DM by Tools/_VG/construction/gen_stack_recipes.py. The id is the stack type's.
/// </summary>
[Prototype("vgStackRecipes")]
public sealed partial class VgStackRecipesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public List<VgStackRecipe> Recipes = new();
}

/// <summary>
///     One line of the list: a recipe (vg13 /datum/stack_recipe), a submenu (/datum/stack_recipe_list, with its own
///     <see cref="Recipes"/>) or, with neither a result nor recipes, a rule between groups.
/// </summary>
[DataDefinition]
public sealed partial class VgStackRecipe
{
    [DataField]
    public string Title = "";

    [DataField]
    public EntProtoId? Result;

    /// <summary>A submenu's recipes.</summary>
    [DataField]
    public List<VgStackRecipe>? Recipes;

    /// <summary>vg13 req_amount: sheets per make.</summary>
    [DataField]
    public int Cost = 1;

    /// <summary>vg13 res_amount: how many one make gives.</summary>
    [DataField]
    public int Amount = 1;

    /// <summary>vg13 max_res_amount: above one, several can be made at once (5x, 10x, 25x links).</summary>
    [DataField]
    public int Max = 1;

    /// <summary>Seconds (vg13 time, in deciseconds there).</summary>
    [DataField]
    public float Time;

    /// <summary>vg13 one_per_turf: not where one already is.</summary>
    [DataField]
    public bool OnePerTurf;

    /// <summary>vg13 on_floor: not in space.</summary>
    [DataField]
    public bool OnFloor;

    /// <summary>vg13 start_unanchored.</summary>
    [DataField]
    public bool Unanchored;
}

/// <summary>The recipe window's lines, as vg13 list_recipes() writes them.</summary>
[Serializable, NetSerializable]
public sealed class VgStackRecipesPageEvent : EntityEventArgs
{
    public NetEntity Stack;
    public string Title = "";
    public string Header = "";
    /// <summary>Which submenu is shown, or -1 for the top list.</summary>
    public int Sublist = -1;
    public List<VgStackRecipeLine> Lines = new();
}

[Serializable, NetSerializable]
public sealed class VgStackRecipeLine
{
    /// <summary>Null for a rule.</summary>
    public string? Text;
    /// <summary>Index in the list shown, when the line is a link.</summary>
    public int? Index;
    public bool IsSublist;
    /// <summary>Multiplier links after the recipe ("[m × amount]x").</summary>
    public List<int> Multipliers = new();
    /// <summary>vg13 res_amount, for the multiplier links' labels.</summary>
    public int Amount = 1;
}

/// <summary>A click in the recipe window: open a submenu, or make a recipe (<see cref="Multiplier"/> times).</summary>
[Serializable, NetSerializable]
public sealed class VgStackRecipeClickEvent : EntityEventArgs
{
    public NetEntity Stack;
    public int Sublist = -1;
    public int Index;
    public bool Make;
    public int Multiplier = 1;
}
