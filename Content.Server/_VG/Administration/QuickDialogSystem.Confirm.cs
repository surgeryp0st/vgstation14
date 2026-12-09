using Content.Shared.Administration;
using Robust.Shared.Player;

namespace Content.Server.Administration;

public sealed partial class QuickDialogSystem
{
    /// <summary>
    ///     VG: a yes/no question (vg13 alert(M, question, , "Yes", "No")): the question is the window's title, OK is yes;
    ///     cancelling or closing it is no.
    /// </summary>
    public void OpenConfirm(ICommonSession session, string question, Action yes, Action no)
    {
        OpenDialogInternal(session, question, new List<QuickDialogEntry>(),
            QuickDialogButtonFlag.OkButton | QuickDialogButtonFlag.CancelButton, _ => yes(), no);
    }

    /// <summary>
    ///     VG: vg13 <c>input(user, message, title, default) as text</c>: the default shows in the empty box, and an empty
    ///     answer counts as cancelling.
    /// </summary>
    public void OpenText(ICommonSession session, string title, string prompt, string? placeholder, Action<string> ok,
        Action? cancel = null)
    {
        var type = TypeToEntryType(typeof(string));
        OpenDialogInternal(session, title, new List<QuickDialogEntry> { new("1", type, prompt, placeholder) },
            QuickDialogButtonFlag.OkButton | QuickDialogButtonFlag.CancelButton,
            ev =>
            {
                if (TryParseQuickDialog<string>(type, ev.Responses["1"], out var text) && !string.IsNullOrWhiteSpace(text))
                    ok(text);
                else
                    cancel?.Invoke();
            },
            cancel ?? (() => { }));
    }
}
