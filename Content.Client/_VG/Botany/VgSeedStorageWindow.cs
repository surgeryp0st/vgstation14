using System.Linq;
using System.Numerics;
using Content.Shared._VG.Botany.SeedStorage;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Botany;

/// <summary>
/// /vg/station13 seed storage table: one row per pile, sortable by every column, dispense 1 / 5 / all.
/// </summary>
public sealed class VgSeedStorageWindow : DefaultWindow
{
    public event Action<string, int>? OnDispense;

    private enum Column : byte
    {
        Name,
        Lifespan,
        Endurance,
        Maturation,
        Production,
        Yield,
        Potency,
        Stock,
    }

    private static readonly (Column Column, string Loc, float Width)[] Columns =
    {
        (Column.Name, "vg-seed-storage-column-name", 180),
        (Column.Lifespan, "vg-seed-storage-column-lifespan", 72),
        (Column.Endurance, "vg-seed-storage-column-endurance", 72),
        (Column.Maturation, "vg-seed-storage-column-maturation", 72),
        (Column.Production, "vg-seed-storage-column-production", 72),
        (Column.Yield, "vg-seed-storage-column-yield", 72),
        (Column.Potency, "vg-seed-storage-column-potency", 72),
        (Column.Stock, "vg-seed-storage-column-stock", 72),
    };

    private const float NotesWidth = 170;

    private readonly BoxContainer _header;
    private readonly BoxContainer _rows;
    private readonly Label _empty;
    private List<VgSeedPile> _piles = new();
    private Column _sortColumn = Column.Name;
    private bool _ascending = true;

    public VgSeedStorageWindow()
    {
        MinSize = new Vector2(1060, 420);
        SetSize = new Vector2(1060, 520);

        _header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _empty = new Label
        {
            Text = Loc.GetString("vg-seed-storage-empty"),
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 12),
        };

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_rows);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, VerticalExpand = true };
        root.AddChild(_header);
        root.AddChild(_empty);
        root.AddChild(scroll);
        Contents.AddChild(root);

        BuildHeader();
    }

    private void BuildHeader()
    {
        _header.RemoveAllChildren();
        foreach (var (column, loc, width) in Columns)
        {
            var arrow = column == _sortColumn ? (_ascending ? " ▲" : " ▼") : string.Empty;
            // Short header text (the full name is in the tooltip) so it fits at the normal font size.
            var button = new Button
            {
                Text = Loc.GetString(loc + "-short") + arrow,
                MinWidth = width,
                MaxWidth = width,
                ClipText = true,
                ToolTip = Loc.GetString(loc) + ". " + Loc.GetString("vg-seed-storage-sort-tooltip"),
            };
            button.OnPressed += _ =>
            {
                _ascending = _sortColumn != column || !_ascending;
                _sortColumn = column;
                BuildHeader();
                BuildRows();
            };
            _header.AddChild(button);
        }

        _header.AddChild(new Label { Text = Loc.GetString("vg-seed-storage-column-notes"), MinWidth = NotesWidth, Margin = new Thickness(6, 0) });
        _header.AddChild(new Label { Text = Loc.GetString("vg-seed-storage-column-dispense") });
    }

    public void Populate(List<VgSeedPile> piles)
    {
        _piles = piles.ToList();
        BuildRows();
    }

    private IEnumerable<VgSeedPile> Sorted()
    {
        IOrderedEnumerable<VgSeedPile> ordered = _sortColumn switch
        {
            Column.Lifespan => _piles.OrderBy(p => p.Lifespan),
            Column.Endurance => _piles.OrderBy(p => p.Endurance),
            Column.Maturation => _piles.OrderBy(p => p.Maturation),
            Column.Production => _piles.OrderBy(p => p.Production),
            Column.Yield => _piles.OrderBy(p => p.Yield),
            Column.Potency => _piles.OrderBy(p => p.Potency),
            Column.Stock => _piles.OrderBy(p => p.Count),
            _ => _piles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
        };
        var result = ordered.ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!_ascending)
            result.Reverse();
        return result;
    }

    private void BuildRows()
    {
        _rows.RemoveAllChildren();
        _empty.Visible = _piles.Count == 0;

        foreach (var pile in Sorted())
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 1) };
            string[] values =
            {
                pile.Name,
                $"{pile.Lifespan:0.#}",
                $"{pile.Endurance:0.#}",
                $"{pile.Maturation:0.#}",
                $"{pile.Production:0.#}",
                $"{pile.Yield}",
                $"{pile.Potency:0.#}",
                $"{pile.Count}",
            };

            for (var i = 0; i < Columns.Length; i++)
            {
                row.AddChild(new Label
                {
                    Text = values[i],
                    MinWidth = Columns[i].Width,
                    MaxWidth = Columns[i].Width,
                    ClipText = true,
                    Margin = new Thickness(4, 0),
                });
            }

            var notes = pile.Traits.Count > 0 ? string.Join(", ", pile.Traits) : "-";
            row.AddChild(new Label
            {
                Text = notes,
                ToolTip = pile.Tooltip.Length > 0 ? pile.Tooltip : notes,
                MinWidth = NotesWidth,
                MaxWidth = NotesWidth,
                ClipText = true,
                Margin = new Thickness(6, 0),
            });

            AddDispenseButton(row, pile, 1, "1");
            AddDispenseButton(row, pile, 5, "5");
            AddDispenseButton(row, pile, 0, Loc.GetString("vg-seed-storage-dispense-all"));
            _rows.AddChild(row);
        }
    }

    private void AddDispenseButton(BoxContainer row, VgSeedPile pile, int amount, string text)
    {
        var button = new Button { Text = text, MinWidth = 34, Disabled = amount > pile.Count };
        button.OnPressed += _ => OnDispense?.Invoke(pile.Key, amount);
        row.AddChild(button);
    }
}
