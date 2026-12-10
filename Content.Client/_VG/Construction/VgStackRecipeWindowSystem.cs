using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Construction;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Construction;

/// <summary>
///     vg13's stack recipe window (browse(t1, "window=stack")): one window, rewritten each time the server sends the
///     list; links make a recipe or open a submenu.
/// </summary>
public sealed class VgStackRecipeWindowSystem : EntitySystem
{
    private VgStackRecipeWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<VgStackRecipesPageEvent>(OnPage);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        _window = null;
    }

    private void OnPage(VgStackRecipesPageEvent ev)
    {
        var position = _window?.Position;
        _window?.Close();

        var window = new VgStackRecipeWindow(Build(ev)) { Title = ev.Title };
        _window = window;
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
        };
        if (position is { } at)
            window.Open(at);
        else
            window.OpenCentered();
    }

    private Control Build(VgStackRecipesPageEvent ev)
    {
        var page = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        page.AddChild(VgBrowserWindow.Html(ev.Header));
        foreach (var line in ev.Lines)
        {
            if (line.Text == null)
            {
                page.AddChild(VgBrowserWindow.Rule());
                continue;
            }

            if (line.Index is not { } index)
            {
                page.AddChild(VgBrowserWindow.Html(line.Text));
                continue;
            }

            var row = new List<Control>
            {
                VgBrowserWindow.Link(line.Text, () => Click(ev, index, !line.IsSublist, 1)),
            };
            if (line.Multipliers.Count > 0)
            {
                row.Add(VgBrowserWindow.Html("|"));
                foreach (var m in line.Multipliers)
                {
                    var multiplier = m;
                    row.Add(VgBrowserWindow.Link($"{multiplier * line.Amount}x", () => Click(ev, index, true, multiplier)));
                }
            }
            page.AddChild(VgBrowserWindow.Row(row.ToArray()));
        }
        return page;
    }

    private void Click(VgStackRecipesPageEvent ev, int index, bool make, int multiplier)
    {
        RaiseNetworkEvent(new VgStackRecipeClickEvent
        {
            Stack = ev.Stack,
            Sublist = make ? ev.Sublist : -1,
            Index = index,
            Make = make,
            Multiplier = multiplier,
        });
    }
}

public sealed class VgStackRecipeWindow : VgBrowserWindow
{
    public VgStackRecipeWindow(Control contents) : base(new Vector2(400, 500))
    {
        Page.AddChild(contents);
    }
}
