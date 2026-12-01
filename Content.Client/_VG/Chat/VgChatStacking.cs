using System.Runtime.CompilerServices;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's repeated-message stacking: a line identical to the one before it isn't added again, the earlier
///     line gets a count instead ("You can't reach that. x3"). Called from a <c>// VG</c> hook in
///     <see cref="ChatBox.AddLine"/>.
/// </summary>
public static class VgChatStacking
{
    private sealed class State
    {
        public string? Message;
        public Color Color;
        public int Count;
        public int EntryCount;
    }

    private static readonly ConditionalWeakTable<ChatBox, State> States = new();

    /// <summary>
    ///     True if <paramref name="message"/> repeats the last line and was stacked onto it; otherwise remembers it as
    ///     the last line, for the caller to add.
    /// </summary>
    public static bool TryStack(ChatBox box, OutputPanel contents, string message, Color color)
    {
        var state = States.GetOrCreateValue(box);

        // Same text and colour as the last line, which is still the last thing in the panel.
        if (state.Message == message && state.Color == color && contents.EntryCount == state.EntryCount && state.EntryCount > 0)
        {
            state.Count++;
            var formatted = new FormattedMessage(4);
            formatted.PushColor(color);
            formatted.AddMarkupOrThrow(message);
            formatted.AddMarkupOrThrow($" [vgspan=\"x0.82 #8a8a8a +b\"]x{state.Count}[/vgspan]");
            formatted.Pop();
            contents.SetMessage(^1, formatted, tagsAllowed: null);
            return true;
        }

        state.Message = message;
        state.Color = color;
        state.Count = 1;
        state.EntryCount = contents.EntryCount + 1;
        return false;
    }
}
