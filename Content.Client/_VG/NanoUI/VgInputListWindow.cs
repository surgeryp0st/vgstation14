// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.NanoUI;

/// <summary>
///     vg13's <c>input(usr, question, title) as anything in list</c>: a small window asking a question, with the
///     choices in a list box and OK and Cancel.
/// </summary>
public sealed class VgInputListWindow : DefaultWindow
{
    private readonly ItemList _list = new() { VerticalExpand = true, SelectMode = ItemList.ItemListSelectMode.Single };

    public VgInputListWindow(string title, string question, IReadOnlyList<string> choices, int selected, Action<int> chosen)
    {
        Title = title;
        MinSize = new Vector2(280, 220);
        SetSize = new Vector2(300, 260);

        var ok = new Button { Text = Loc.GetString("vg-input-ok"), HorizontalExpand = true };
        var cancel = new Button { Text = Loc.GetString("vg-input-cancel"), HorizontalExpand = true };
        foreach (var choice in choices)
            _list.AddItem(choice);
        if (selected >= 0 && selected < choices.Count)
            _list[selected].Selected = true;

        void Accept()
        {
            var index = -1;
            for (var i = 0; i < _list.Count; i++)
            {
                if (_list[i].Selected)
                    index = i;
            }
            if (index >= 0)
                chosen(index);
            Close();
        }

        ok.OnPressed += _ => Accept();
        cancel.OnPressed += _ => Close();
        _list.OnItemSelected += _ => { };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                new Label { Text = question },
                _list,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 6,
                    Children = { ok, cancel },
                },
            },
        });
    }
}
