// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>
///     vg13's <c>input(usr, question, title, default) as text|num|message</c>: a small window asking a question, with
///     a line (or, for a message, a box) to type in and OK and Cancel.
/// </summary>
public sealed class VgInputTextWindow : DefaultWindow
{
    public VgInputTextWindow(string title, string question, string initial, bool message, Action<string> entered)
    {
        Title = title;
        MinSize = message ? new Vector2(360, 260) : new Vector2(300, 120);
        SetSize = message ? new Vector2(420, 320) : new Vector2(320, 130);

        var ok = new Button { Text = Loc.GetString("vg-input-ok"), HorizontalExpand = true };
        var cancel = new Button { Text = Loc.GetString("vg-input-cancel"), HorizontalExpand = true };
        Func<string> text;
        Control box;
        if (message)
        {
            var edit = new TextEdit { VerticalExpand = true, TextRope = new Rope.Leaf(initial) };
            text = () => Rope.Collapse(edit.TextRope);
            box = edit;
        }
        else
        {
            var edit = new LineEdit { Text = initial, HorizontalExpand = true };
            edit.OnTextEntered += _ =>
            {
                entered(edit.Text);
                Close();
            };
            text = () => edit.Text;
            box = edit;
            OnOpen += () => edit.GrabKeyboardFocus();
        }

        ok.OnPressed += _ =>
        {
            entered(text());
            Close();
        };
        cancel.OnPressed += _ => Close();

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                new Label { Text = question },
                box,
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
