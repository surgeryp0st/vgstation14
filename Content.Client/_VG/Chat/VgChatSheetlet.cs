using Content.Client.Stylesheets;
using Content.Client.UserInterface.Screens;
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
    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        if (VgChatFonts.Get("body", false, false, VgChatFonts.VgBodySize) is not { } font)
            return [];

        return
        [
            E<OutputPanel>()
                .Class(SeparatedChatGameScreen.StyleClassChatOutput)
                .Font(font),
        ];
    }
}
