using System.Linq;
using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Botany.Hydroponics;

public sealed class VgBiogeneratorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgBiogeneratorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgBiogeneratorWindow>();
        _window.Action += action => SendMessage(new VgBiogeneratorActionMessage(action));
        _window.Create += (recipe, amount) => SendMessage(new VgBiogeneratorCreateMessage(recipe, amount));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgBiogeneratorState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 biogenerator interact().</summary>
public sealed class VgBiogeneratorWindow : VgBrowserWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<VgBiogeneratorAction>? Action;
    public event Action<string, int>? Create;

    public VgBiogeneratorWindow() : base(new Vector2(450, 550))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("vg-biogenerator-title");
    }

    public void Update(VgBiogeneratorState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-header")));
        if (state.Processing)
        {
            Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-processing")));
            return;
        }

        Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-points", ("points", MathF.Round(state.Points, 2)))));
        Page.AddChild(Rule());
        switch (state.Menu)
        {
            case VgBiogeneratorMenu.NoPoints:
                Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-no-points")));
                Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-return"), () => Action?.Invoke(VgBiogeneratorAction.Menu)));
                return;
            case VgBiogeneratorMenu.Complete:
                Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-complete")));
                Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-return"), () => Action?.Invoke(VgBiogeneratorAction.Menu)));
                return;
            case VgBiogeneratorMenu.Void:
                Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-void")));
                Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-return"), () => Action?.Invoke(VgBiogeneratorAction.Menu)));
                return;
        }

        if (!state.HasBeaker)
        {
            Page.AddChild(Html(Loc.GetString("vg-biogenerator-ui-no-beaker")));
            return;
        }

        Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-activate"), () => Action?.Invoke(VgBiogeneratorAction.Activate)));
        Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-detach"), () => Action?.Invoke(VgBiogeneratorAction.Detach)));
        if (state.HasProduce)
            Page.AddChild(Link(Loc.GetString("vg-biogenerator-ui-eject"), () => Action?.Invoke(VgBiogeneratorAction.Eject)));

        var recipes = _proto.EnumeratePrototypes<VgBiogenRecipePrototype>().OrderBy(r => r.Order).ThenBy(r => r.ID);
        foreach (var category in recipes.GroupBy(r => r.Category))
        {
            Page.AddChild(Html($"<h2>{Loc.GetString(category.Key)}</h2>"));
            foreach (var recipe in category)
                Page.AddChild(RecipeRow(recipe));
        }
    }

    /// <summary>vg13 /datum/biogen_recipe/Render().</summary>
    private Robust.Client.UserInterface.Controls.BoxContainer RecipeRow(VgBiogenRecipePrototype recipe)
    {
        var name = Loc.GetString(recipe.Name);
        if (recipe.AmountPerUnit > 1)
            name = Loc.GetString("vg-biogenerator-ui-units", ("name", name), ("units", recipe.AmountPerUnit));
        var row = Row(Link(name, () => Create?.Invoke(recipe.ID, 1)), Html($"<font color='#6080ff'>({recipe.Cost})</font>"));
        foreach (var amount in recipe.OtherAmounts)
        {
            var label = recipe.AmountPerUnit > 1
                ? Loc.GetString("vg-biogenerator-ui-amount-units", ("units", amount * recipe.AmountPerUnit))
                : $"x{amount * recipe.AmountPerUnit}";
            row.AddChild(Link(label, () => Create?.Invoke(recipe.ID, amount)));
        }

        return row;
    }
}
