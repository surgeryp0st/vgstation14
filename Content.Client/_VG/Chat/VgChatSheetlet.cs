using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._VG.Chat;

/// <summary>
///     The chat log in goonchat's body font, 9pt Verdana, when the player's system has it (<see cref="VgChatFonts"/>).
/// </summary>
[CommonSheetlet]
public sealed class VgChatSheetlet : Sheetlet<PalettedStylesheet>
{
    /// <summary>
    ///     Put on the chat log by <see cref="VgChatTheme.Apply"/>.
    /// </summary>
    public const string StyleClassChatLog = "VgChatLog";

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        if (VgChatFonts.Get("body", false, false, VgChatFonts.VgBodySize) is not { } font)
            return [];

        return
        [
            E<OutputPanel>()
                .Class(StyleClassChatLog)
                .Font(font),
        ];
    }
}
