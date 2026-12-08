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
}
