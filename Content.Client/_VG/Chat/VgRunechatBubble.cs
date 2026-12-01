using System.Numerics;
using System.Text.RegularExpressions;
using Content.Client.Chat.UI;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     vg13's runechat (code/datums/chat_message.dm) in place of SS14's speech bubbles: the words float over the
///     speaker with no box, in a pastel colour made from the speaker's name, outlined in black; smaller for whispers,
///     for things that aren't mobs and for speakers 4 or more tiles away; the listener's own name in bold; fading in
///     over 0.2 s and out over the last 0.7 s of 5 s. Emotes are in italics, a little darker.
/// </summary>
public sealed class VgRunechatBubble : SpeechBubble
{
    public static readonly TimeSpan Lifespan = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan EndFade = TimeSpan.FromSeconds(0.7);
    private const float SpawnTime = 0.2f;

    // vg13 CHAT_MESSAGE_WIDTH, in map pixels.
    private const float Width = 96;

    // vg13's map style (interface/skin.dmf): .maptext {font-family: 'Small Fonts'; font-size: 7px}, .small 6px,
    // .very_small 5px. Windows draws a bitmap font at the strike for that size: 7px is Small Fonts' 5pt strike, 6px
    // and 5px its 4pt one. They're map pixels: the text grows with the map's zoom, like BYOND's.
    private const int NormalStrike = 5;
    private const int SmallStrike = 4;

    private float _age;

    public VgRunechatBubble(ChatMessage message, EntityUid senderEntity, SpeechType type)
        : base(message, senderEntity, type == SpeechType.Emote ? "emote" : type == SpeechType.Whisper ? "whisper" : "say")
    {
        Modulate = Color.White.WithAlpha(0f);
    }

    protected override Control BuildBubble(ChatMessage message, string speechStyleClass, Color? fontColor = null)
    {
        var emote = speechStyleClass == "emote";
        var text = SharedChatSystem.GetStringInsideTag(message, "BubbleContent");
        if (string.IsNullOrWhiteSpace(text))
        {
            text = FormattedMessage.RemoveMarkupPermissive(message.WrappedMessage).Trim();

            // vg13 runechat shows an emote without its speaker ("screams!"): drop the name a line starts with.
            var speakerName = EntityManager.GetComponentOrNull<MetaDataComponent>(SenderEntity)?.EntityName;
            if (emote && !string.IsNullOrEmpty(speakerName))
            {
                foreach (var prefix in new[] { speakerName, "The " + speakerName })
                {
                    if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        text = text[prefix.Length..].TrimStart();
                        break;
                    }
                }
            }
        }
        else
            text = FormattedMessage.RemoveMarkupPermissive(text);

        // Whispers, and speakers 4+ tiles away, are vg13's .small / .very_small.
        var strike = speechStyleClass == "whisper" || DistanceToListener() is >= 4 ? SmallStrike : NormalStrike;

        // The Small Fonts files are made so that at size N each font pixel is N UI units: N is the map's zoom, in
        // whole pixels so the text stays sharp.
        var scale = Math.Max(1, (int) MathF.Round(MapPixel()));

        var name = EntityManager.GetComponentOrNull<MetaDataComponent>(SenderEntity)?.EntityName ?? "";
        var color = NameColor(name, emote ? 0.85f : 1f);

        var formatted = new FormattedMessage();
        formatted.PushColor(color);
        formatted.AddMarkupPermissive(BoldListenerName(FormattedMessage.EscapeText(text), strike, emote, scale));
        formatted.Pop();

        var label = new RichTextLabel
        {
            MaxWidth = Width * scale,
            // Room for the outline and the bold/italic overhang, which the bubble would otherwise clip.
            Margin = new Thickness(scale + 1),
            OutlineColorOverride = Color.Black,
            HorizontalAlignment = HAlignment.Center,
        };

        // RichTextLabel takes its font from the stylesheet only: give it one of its own. vg13's .black_outline is
        // 1px, a map pixel.
        var cache = IoCManager.Resolve<IResourceCache>();
        var path = $"/Fonts/_VG/SmallFonts/SmallFonts-{strike}pt{(emote ? "-Italic" : "")}.ttf";
        var font = new VectorFont(cache.GetResource<FontResource>(path), scale);
        label.Stylesheet = new Stylesheet(new[]
        {
            new StyleRule(new SelectorElement(typeof(RichTextLabel), null, null, null),
                new[]
                {
                    new StyleProperty(Label.StylePropertyFont, font),
                    new StyleProperty(Label.StylePropertyFontOutlineThickness, (float) scale),
                }),
        });
        label.SetMessage(formatted, tagsAllowed: null);
        return label;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_age >= SpawnTime)
            return;

        // vg13 animate(alpha = 255, time = CHAT_MESSAGE_SPAWN_TIME); the end fade is the base class's.
        _age += args.DeltaSeconds;
        Modulate = Modulate.WithAlpha(Math.Min(Modulate.A, _age / SpawnTime));
    }

    /// <summary>
    ///     How big one of the map's 32-per-tile pixels is on screen, in UI units.
    /// </summary>
    private float MapPixel()
    {
        var eye = EyeManager.CurrentEye;
        var origin = eye.Position.Position;
        var a = EyeManager.WorldToScreen(origin);
        var b = EyeManager.WorldToScreen(origin + new Vector2(1, 0));
        var uiScale = IoCManager.Resolve<IUserInterfaceManager>().DefaultUIScale;
        var tile = (b - a).Length() / MathF.Max(uiScale, 0.01f);
        return tile > 0 ? tile / Robust.Client.Graphics.EyeManager.PixelsPerMeter : 2f;
    }

    private float? DistanceToListener()
    {
        var player = IoCManager.Resolve<IPlayerManager>().LocalEntity;
        if (player == null ||
            !EntityManager.TryGetComponent<TransformComponent>(player, out var listener) ||
            !EntityManager.TryGetComponent<TransformComponent>(SenderEntity, out var speaker) ||
            listener.MapID != speaker.MapID)
        {
            return null;
        }

        var transform = EntityManager.System<Robust.Client.GameObjects.TransformSystem>();
        return (transform.GetWorldPosition(listener) - transform.GetWorldPosition(speaker)).Length();
    }

    /// <summary>
    ///     vg13: "If we heard our name, it's important": each word of the listener's name in bold (Small Fonts' bold,
    ///     not the UI's).
    /// </summary>
    private string BoldListenerName(string escaped, int strike, bool italic, int scale)
    {
        var player = IoCManager.Resolve<IPlayerManager>().LocalEntity;
        if (player == null || EntityManager.GetComponentOrNull<MetaDataComponent>(player) is not { } meta)
            return escaped;

        var bold = $"VgSmallFonts{strike}{(italic ? "BoldItalic" : "Bold")}";
        foreach (var word in meta.EntityName.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var safe = FormattedMessage.EscapeText(word);
            escaped = Regex.Replace(escaped, $@"\b{Regex.Escape(safe)}\b", $"[font=\"{bold}\" size={scale}]{safe}[/font]");
        }

        return escaped;
    }

    /// <summary>
    ///     vg13 colorize_string(): a pastel colour from the name, the same every time (HSL with saturation 0.6-0.95 and
    ///     lightness 0.7-0.9), darkened for emotes. vg13 hashes with MD5; this uses FNV-1a, which the client sandbox
    ///     allows, so the colours differ from vg13's but are as stable.
    /// </summary>
    public static Color NameColor(string name, float shift = 1f)
    {
        var hash = 2166136261u;
        foreach (var c in name)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        var h = (hash & 0xFFF) / 4096f;
        var s = ((hash >> 12) & 0x3F) * ((0.95f - 0.6f) / 63f) + 0.6f;
        var l = ((hash >> 18) & 0x3F) * ((0.9f - 0.7f) / 63f) + 0.7f;
        return Color.FromHsl(new Vector4(h, s * shift, l * shift, 1f));
    }
}
