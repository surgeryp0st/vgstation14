using System.Linq;
using System.Text;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Paper;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._VG.Kitchen;

/// <summary>Writes the recipe book's pages from the vg13 recipes.</summary>
public sealed class VgCookbookSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PaperSystem _paper = default!;

    private string? _text;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCookbookComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _text = null);
    }

    private void OnMapInit(Entity<VgCookbookComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<PaperComponent>(ent, out var paper))
            return;
        var text = _text ??= Build();
        paper.ContentSize = Math.Max(paper.ContentSize, text.Length);
        _paper.SetContent((ent.Owner, paper), text);
    }

    public string Build()
    {
        var lines = new List<string>();
        foreach (var recipe in _proto.EnumeratePrototypes<VgRecipePrototype>())
        {
            var parts = new List<string>();
            foreach (var group in recipe.Items.GroupBy(i => i.Id))
            {
                var name = EntityName(group.Key);
                parts.Add(group.Count() > 1 ? $"{group.Count()}x {name}" : name);
            }

            foreach (var reagent in recipe.Reagents)
            {
                var names = reagent.Reagents.Select(r =>
                    _proto.TryIndex(r, out var proto) ? proto.LocalizedName : r.Id);
                parts.Add($"{reagent.Amount}u {string.Join(" or ", names)}");
            }

            var how = new List<string>();
            if (recipe.CookableWith.HasFlag(VgCookingMethod.Microwave))
                how.Add(Loc.GetString("vg-cookbook-microwave"));
            if (recipe.CookableWith.HasFlag(VgCookingMethod.Pan))
                how.Add(Loc.GetString("vg-cookbook-pan"));
            if (recipe.CookableWith.HasFlag(VgCookingMethod.Mixing))
                how.Add(Loc.GetString("vg-cookbook-mixing"));

            var result = FormattedMessage.EscapeText(EntityName(recipe.Result));
            var ingredients = FormattedMessage.EscapeText(string.Join(", ", parts));
            lines.Add(Loc.GetString("vg-cookbook-line", ("result", result), ("ingredients", ingredients),
                ("time", recipe.Time), ("how", string.Join("/", how))));
        }

        lines.Sort(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        sb.AppendLine(Loc.GetString("vg-cookbook-header", ("count", lines.Count)));
        foreach (var line in lines)
            sb.AppendLine(line);
        return sb.ToString();
    }

    private string EntityName(string id)
    {
        return _proto.TryIndex<EntityPrototype>(id, out var proto) ? proto.Name : id;
    }
}
