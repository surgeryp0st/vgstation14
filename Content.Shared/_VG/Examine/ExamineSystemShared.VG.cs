using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared.Examine;

/// <summary>
///     VG: examining prints into chat as one block, as vg13's examine() does, so SS14's detail panels (the examine
///     buttons for armor, contents, reagents and the like) are folded into the text instead of being buttons.
/// </summary>
public abstract partial class ExamineSystemShared
{
    [Dependency] private SharedVerbSystem _vgVerbs = default!;

    /// <summary>
    ///     While set, <see cref="AddDetailedExamineVerb(GetVerbsEvent{ExamineVerb}, Component, List{ExamineEntry}, string, string, string, bool)"/>
    ///     adds its text here instead of making a button.
    /// </summary>
    private List<FormattedMessage>? _vgDetails;

    /// <summary>
    ///     The examine text with every detail panel the examiner would get appended, each on its own line.
    /// </summary>
    public FormattedMessage VgWithDetails(EntityUid target, EntityUid user, FormattedMessage text)
    {
        var details = new List<FormattedMessage>();
        _vgDetails = details;
        try
        {
            _vgVerbs.GetLocalVerbs(target, user, typeof(ExamineVerb));
        }
        finally
        {
            _vgDetails = null;
        }

        // Grouped details (GroupExamineComponent) were collected into their groups while the verbs were made.
        if (TryComp<GroupExamineComponent>(target, out var groups))
        {
            foreach (var group in groups.Group)
            {
                if (group.Entries.Count == 0)
                    continue;

                var message = new FormattedMessage();
                if (group.Title != null)
                {
                    message.AddMarkupOrThrow(Loc.GetString(group.Title));
                    message.PushNewline();
                }

                message.AddMessage(GetFormattedMessageFromExamineEntries(group.Entries));
                group.Entries.Clear();
                details.Add(message);
            }
        }

        var result = new FormattedMessage();
        result.AddMessage(text);
        foreach (var detail in details)
        {
            if (detail.IsEmpty)
                continue;

            if (!result.IsEmpty)
                result.PushNewline();
            result.AddMessage(detail);
        }

        return result;
    }

    /// <summary>
    ///     True if the detail went into the chat examine being built.
    /// </summary>
    private bool VgCollectDetail(FormattedMessage message, string hoverMessage, bool isHoverExamine)
    {
        if (_vgDetails == null)
            return false;

        if (isHoverExamine)
        {
            if (!string.IsNullOrWhiteSpace(hoverMessage))
                _vgDetails.Add(FormattedMessage.FromMarkupPermissive(hoverMessage));
        }
        else
        {
            _vgDetails.Add(message);
        }

        return true;
    }
}
