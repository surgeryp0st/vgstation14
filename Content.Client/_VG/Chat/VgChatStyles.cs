using Content.Shared._VG.CCVar;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Chat;

/// <summary>
///     One of vg13's goonchat classes: what it does to text inside it. A null colour or face keeps the one around it.
///     <see cref="Face"/> is a chat font face (see <see cref="VgSpanTag"/>): serif, mono, comic or rough.
/// </summary>
public readonly record struct VgChatStyle(Color? Color, bool Bold, bool Italic, float Scale, string? Face = null);

/// <summary>
///     vg13's goonchat classes for the current chat theme (<see cref="VgCCVars.ChatTheme"/>). The tables are generated
///     from vg13's CSS by Tools/_VG/chat/gen_chat_styles.py.
/// </summary>
public static partial class VgChatStyles
{
    public static bool IsLight(IConfigurationManager cfg)
    {
        return cfg.GetCVar(VgCCVars.ChatTheme) == "light";
    }

    public static Dictionary<string, VgChatStyle> Classes(IConfigurationManager cfg)
    {
        return IsLight(cfg) ? Light : Dark;
    }

    public static Color Text(IConfigurationManager cfg)
    {
        return IsLight(cfg) ? LightText : DarkText;
    }

    public static Color Background(IConfigurationManager cfg)
    {
        return IsLight(cfg) ? LightBackground : DarkBackground;
    }
}
