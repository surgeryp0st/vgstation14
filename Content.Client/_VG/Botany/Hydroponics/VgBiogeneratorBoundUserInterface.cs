using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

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

/// <summary>
///     The biogenerator as SS14's lathe menu: the machine's buttons and biomass on top, then a searchable product list
///     with vg13's recipes, costs and batch sizes.
/// </summary>
public sealed class VgBiogeneratorWindow : FancyWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<VgBiogeneratorAction>? Action;
    public event Action<string, int>? Create;

    private readonly Button _activate;
    private readonly Button _detach;
    private readonly Button _eject;
    private readonly Label _points;
    private readonly RichTextLabel _status;
    private readonly Button _return;
    private readonly LineEdit _search;
    private readonly OptionButton _category;
    private readonly BoxContainer _list;
    private readonly List<string> _categories = new();

    private VgBiogeneratorState? _state;

    public VgBiogeneratorWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("vg-biogenerator-title");
        SetSize = new Vector2(480, 600);
        MinSize = new Vector2(380, 360);

        _activate = new Button { Text = Plain("vg-biogenerator-ui-activate") };
        _detach = new Button { Text = Plain("vg-biogenerator-ui-detach") };
        _eject = new Button { Text = Plain("vg-biogenerator-ui-eject") };
        _activate.OnPressed += _ => Action?.Invoke(VgBiogeneratorAction.Activate);
        _detach.OnPressed += _ => Action?.Invoke(VgBiogeneratorAction.Detach);
        _eject.OnPressed += _ => Action?.Invoke(VgBiogeneratorAction.Eject);

        _points = new Label { HorizontalExpand = true, HorizontalAlignment = HAlignment.Right, StyleClasses = { "LabelKeyText" } };
        _status = new RichTextLabel { HorizontalExpand = true };
        _return = new Button { Text = Plain("vg-biogenerator-ui-return") };
        _return.OnPressed += _ => Action?.Invoke(VgBiogeneratorAction.Menu);

        _search = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("vg-biogenerator-ui-search") };
        _search.OnTextChanged += _ => Populate();
        _category = new OptionButton { MinWidth = 140 };
        _category.OnItemSelected += args =>
        {
            _category.SelectId(args.Id);
            Populate();
        };

        _categories.Add("");
        _category.AddItem(Loc.GetString("vg-biogenerator-ui-all"), 0);
        foreach (var category in Recipes().Select(r => r.Category.Id).Distinct())
        {
            _category.AddItem(Loc.GetString(category), _categories.Count);
            _categories.Add(category);
        }

        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };

        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 6,
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { _activate, _detach, _eject, _points },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 6,
                    Children = { _status, _return },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { _search, _category },
                },
                new PanelContainer
                {
                    StyleClasses = { "PanelInsetDark" },
                    VerticalExpand = true,
                    Children =
                    {
                        new ScrollContainer
                        {
                            HScrollEnabled = false,
                            VerticalExpand = true,
                            Children = { _list },
                        },
                    },
                },
            },
        });
    }

    public void Update(VgBiogeneratorState state)
    {
        _state = state;
        _points.Text = Plain("vg-biogenerator-ui-points", ("points", MathF.Round(state.Points, 2)));

        var idle = !state.Processing;
        _activate.Disabled = !idle || !state.HasBeaker;
        _detach.Disabled = !idle || !state.HasBeaker;
        _eject.Disabled = !idle || !state.HasProduce;

        string? status = null;
        if (state.Processing)
            status = "vg-biogenerator-ui-processing";
        else if (state.Menu == VgBiogeneratorMenu.NoPoints)
            status = "vg-biogenerator-ui-no-points";
        else if (state.Menu == VgBiogeneratorMenu.Complete)
            status = "vg-biogenerator-ui-complete";
        else if (state.Menu == VgBiogeneratorMenu.Void)
            status = "vg-biogenerator-ui-void";
        else if (!state.HasBeaker)
            status = "vg-biogenerator-ui-no-beaker";

        _status.Visible = status != null;
        if (status != null)
            _status.SetMessage(FormattedMessage.FromMarkupPermissive(VgHtml.ToMarkup(Loc.GetString(status))));
        _return.Visible = idle && state.Menu is VgBiogeneratorMenu.NoPoints or VgBiogeneratorMenu.Complete or VgBiogeneratorMenu.Void;

        Populate();
    }

    private IEnumerable<VgBiogenRecipePrototype> Recipes()
    {
        return _proto.EnumeratePrototypes<VgBiogenRecipePrototype>().OrderBy(r => r.Order).ThenBy(r => r.ID);
    }

    private void Populate()
    {
        _list.RemoveAllChildren();
        var search = _search.Text.Trim();
        var category = _category.SelectedId > 0 && _category.SelectedId < _categories.Count ? _categories[_category.SelectedId] : "";
        var canMake = _state is { Processing: false, HasBeaker: true };

        foreach (var recipe in Recipes())
        {
            if (category != "" && recipe.Category.Id != category)
                continue;

            var name = Loc.GetString(recipe.Name);
            if (recipe.AmountPerUnit > 1)
                name = Loc.GetString("vg-biogenerator-ui-units", ("name", name), ("units", recipe.AmountPerUnit));
            if (search != "" && !name.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            _list.AddChild(Row(recipe, name, canMake));
        }
    }

    private Control Row(VgBiogenRecipePrototype recipe, string name, bool canMake)
    {
        var points = _state?.Points ?? 0;
        var icon = new Control { MinSize = new Vector2(32, 32), Margin = new Thickness(0, 0, 4, 0) };
        if (recipe.Result is { } result)
        {
            var view = new EntityPrototypeView { SetSize = new Vector2(32, 32) };
            view.SetPrototype(result);
            icon.AddChild(view);
        }
        else if (recipe.Reagent is { } reagent && _proto.TryIndex(reagent, out ReagentPrototype? proto))
        {
            icon.AddChild(new PanelContainer
            {
                SetSize = new Vector2(20, 20),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                PanelOverride = new Robust.Client.Graphics.StyleBoxFlat { BackgroundColor = proto.SubstanceColor },
            });
        }

        var main = new Button
        {
            HorizontalExpand = true,
            StyleClasses = { "ButtonSquare" },
            Disabled = !canMake || points < recipe.Cost,
            ToolTip = Loc.GetString("vg-biogenerator-ui-cost", ("cost", recipe.Cost)),
        };
        main.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children =
            {
                icon,
                new Label { Text = name, HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center },
                new Label
                {
                    Text = Loc.GetString("vg-biogenerator-ui-cost", ("cost", recipe.Cost)),
                    FontColorOverride = Color.FromHex("#6080ff"),
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(4, 0),
                },
            },
        });
        main.OnPressed += _ => Create?.Invoke(recipe.ID, 1);

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 2 };
        row.AddChild(main);
        foreach (var amount in recipe.OtherAmounts)
        {
            var label = recipe.AmountPerUnit > 1
                ? Loc.GetString("vg-biogenerator-ui-amount-units", ("units", amount * recipe.AmountPerUnit))
                : $"x{amount}";
            var button = new Button
            {
                Text = label,
                MinWidth = 48,
                StyleClasses = { "ButtonSquare" },
                Disabled = !canMake || points < recipe.Cost * amount,
                ToolTip = Loc.GetString("vg-biogenerator-ui-cost", ("cost", recipe.Cost * amount)),
            };
            button.OnPressed += _ => Create?.Invoke(recipe.ID, amount);
            row.AddChild(button);
        }

        return row;
    }

    private static string Plain(string key, params (string, object)[] args)
    {
        return VgHtml.Plain(Loc.GetString(key, args));
    }
}
