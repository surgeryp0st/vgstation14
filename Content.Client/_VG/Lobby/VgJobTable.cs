using System.Linq;
using Content.Shared.Roles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Lobby;

/// <summary>
///     vg13's "manifest" HTML table (new_player.dm LateChoices(), misc_effects.dm display_prediction()): a blue header,
///     then each department's jobs in alternating rows.
/// </summary>
public sealed class VgJobTable : BoxContainer
{
    // The table's CSS colours.
    private static readonly Color Header = Color.FromHex("#448888");
    private static readonly Color Department = Color.FromHex("#4488CC");
    private static readonly Color Row = Color.White;
    private static readonly Color AlternateRow = Color.FromHex("#DDEEFF");

    // vg13's department order, with the SS14 departments that make each one up.
    private static readonly (string Name, string[] Departments)[] Order =
    {
        ("heads", new[] { "Command" }),
        ("security", new[] { "Security" }),
        ("engineering", new[] { "Engineering" }),
        ("medical", new[] { "Medical" }),
        ("science", new[] { "Science" }),
        ("cargo", new[] { "Cargo" }),
        ("civilian", new[] { "Civilian", "Service" }),
    };

    private bool _alternate;

    public VgJobTable()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 1;
    }

    /// <summary>
    ///     A job's row: its title, a button when it can be picked, then the numbers.
    /// </summary>
    public readonly record struct Entry(JobPrototype Job, string[] Numbers, Action? Pick, bool Disabled);

    public void Fill(IPrototypeManager prototypes, string[] columns, IReadOnlyCollection<Entry> entries)
    {
        RemoveAllChildren();
        _alternate = false;
        AddHeading(Header, columns);

        var left = entries.OrderBy(e => e.Job.LocalizedName).ToList();
        foreach (var (name, departments) in Order)
        {
            var jobs = left
                .Where(e => departments.Any(d => prototypes.TryIndex<DepartmentPrototype>(d, out var department) &&
                                                 department.Roles.Contains(e.Job.ID)))
                .ToList();
            AddDepartment(name, jobs);
            left.RemoveAll(jobs.Contains);
        }

        AddDepartment("misc", left);
    }

    private void AddDepartment(string name, List<Entry> jobs)
    {
        if (jobs.Count == 0)
            return;

        AddHeading(Department, new[] { Loc.GetString($"vg-lobby-department-{name}") });
        foreach (var entry in jobs)
        {
            AddRow(entry);
        }
    }

    private void AddHeading(Color color, string[] texts)
    {
        var row = Cells(color, out var cells);
        for (var i = 0; i < texts.Length; i++)
        {
            cells.AddChild(Cell(texts[i], Color.White, i == 0));
        }

        AddChild(row);
    }

    private void AddRow(Entry entry)
    {
        var row = Cells(_alternate ? AlternateRow : Row, out var cells);
        _alternate = !_alternate;

        if (entry.Pick is { } pick)
        {
            var button = new Button { Text = entry.Job.LocalizedName, Disabled = entry.Disabled, HorizontalExpand = true };
            button.OnPressed += _ => pick();
            cells.AddChild(button);
        }
        else
        {
            cells.AddChild(Cell(entry.Job.LocalizedName, Color.Black, true));
        }

        foreach (var number in entry.Numbers)
        {
            cells.AddChild(Cell(number, Color.Black, false));
        }

        AddChild(row);
    }

    private static PanelContainer Cells(Color color, out BoxContainer cells)
    {
        cells = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(4, 2) };
        var panel = new PanelContainer { PanelOverride = new StyleBoxFlat(color) };
        panel.AddChild(cells);
        return panel;
    }

    private static Label Cell(string text, Color color, bool first)
    {
        return new Label
        {
            Text = text,
            FontColorOverride = color,
            HorizontalExpand = first,
            MinWidth = first ? 180 : 70,
            Align = Label.AlignMode.Center,
        };
    }
}
