using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Content.Client.Chat.UI;
using Content.Shared.Chat;
using Robust.Client.Graphics;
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

    // vg13 CHAT_MESSAGE_WIDTH is 96 map pixels; the map is drawn at about twice that.
    private const float Width = 192;

    // BYOND's maptext at the map's usual zoom; vg13's "small" and "very_small" classes.
    private const int NormalSize = 9;
    private const int SmallSize = 8;
    private const int VerySmallSize = 7;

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
            text = FormattedMessage.RemoveMarkupPermissive(message.WrappedMessage);
        else
            text = FormattedMessage.RemoveMarkupPermissive(text);

        var size = speechStyleClass == "whisper" ? SmallSize : NormalSize;
        if (DistanceToListener() is { } distance)
        {
            if (distance > 5)
                size = VerySmallSize;
            else if (distance >= 4)
                size = Math.Min(size, SmallSize);
        }

        var name = EntityManager.GetComponentOrNull<MetaDataComponent>(SenderEntity)?.EntityName ?? "";
        var color = NameColor(name, emote ? 0.85f : 1f);

        var markup = new StringBuilder();
        markup.Append(FormattedMessage.EscapeText(text));
        var formatted = new FormattedMessage();
        formatted.PushColor(color);
        formatted.AddMarkupPermissive(BoldListenerName(markup.ToString()));
        formatted.Pop();

        var label = new RichTextLabel
        {
            MaxWidth = Width,
            OutlineColorOverride = Color.Black,
            HorizontalAlignment = HAlignment.Center,
        };
        var font = VgChatFonts.Get("body", false, emote, size) ?? VgChatFonts.LineFont();
        // RichTextLabel takes its font from the stylesheet only: give it one of its own.
        if (font != null)
        {
            label.Stylesheet = new Stylesheet(new[]
            {
                new StyleRule(new SelectorElement(typeof(RichTextLabel), null, null, null),
                    new[] { new StyleProperty(Label.StylePropertyFont, font), new StyleProperty(Label.StylePropertyFontOutlineThickness, 1f) }),
            });
        }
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
    ///     vg13: "If we heard our name, it's important": each word of the listener's name in bold.
    /// </summary>
    private string BoldListenerName(string escaped)
    {
        var player = IoCManager.Resolve<IPlayerManager>().LocalEntity;
        if (player == null || EntityManager.GetComponentOrNull<MetaDataComponent>(player) is not { } meta)
            return escaped;

        foreach (var word in meta.EntityName.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var safe = FormattedMessage.EscapeText(word);
            escaped = Regex.Replace(escaped, $@"\b{Regex.Escape(safe)}\b", $"[bold]{safe}[/bold]");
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
