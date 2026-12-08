using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Robust.Shared.Audio;

namespace Content.Shared.Chat;

/// <summary>
///     VG: vg13's emote sounds in place of SS14's. People scream and cough aloud only when it's forced (pain,
///     sickness), as in vg13's <c>/datum/emote/living/carbon/sound</c>: a typed <c>*scream</c> is text. Silicons'
///     sound emotes always play (<c>/datum/emote/sound/silicon</c>). Anything else only plays a sound of vg13's.
/// </summary>
public abstract partial class SharedChatSystem
{
    private const string VgAudio = "/Audio/_VG/";

    /// <summary>
    ///     Set while a typed emote is being handled.
    /// </summary>
    private bool _vgTypedEmote;

    private static readonly Dictionary<string, SoundSpecifier> VgSiliconSounds = new()
    {
        ["Beep"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/twobeep.ogg"),
        ["Buzz"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/buzz-sigh.ogg"),
        ["Buzz-Two"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/buzz-two.ogg"),
        ["Chime"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/chime.ogg"),
        ["Honk"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/bikehorn.ogg"),
        ["Ping"] = new SoundPathSpecifier("/Audio/_VG/Voice/Emotes/ping.ogg"),
    };

    private static readonly SoundSpecifier VgMaleScreams = new SoundCollectionSpecifier("VgMaleScreams");
    private static readonly SoundSpecifier VgFemaleScreams = new SoundCollectionSpecifier("VgFemaleScreams");
    private static readonly SoundSpecifier VgVoxShrieks = new SoundCollectionSpecifier("VgVoxShrieks");
    private static readonly SoundSpecifier VgInsectoidChitters = new SoundCollectionSpecifier("VgInsectoidChitters");
    private static readonly SoundSpecifier VgTajaranScreams = new SoundCollectionSpecifier("VgTajaranScreams");
    private static readonly SoundSpecifier VgMaleCoughs = new SoundCollectionSpecifier("VgMaleCoughs");
    private static readonly SoundSpecifier VgFemaleCoughs = new SoundCollectionSpecifier("VgFemaleCoughs");

    /// <summary>
    ///     Plays vg13's sound for an emote, if it has one for this mob. False leaves it to the emote set's own sound,
    ///     which only plays when it is vg13's (<see cref="VgIsVgSound"/>).
    /// </summary>
    private bool VgTryPlayEmoteSound(EntityUid uid, EmoteSoundsPrototype proto, string emoteId)
    {
        if (VgEmoteSound(uid, proto, emoteId) is not { } sound)
            return false;

        if (_net.IsServer)
            _audio.PlayPvs(sound, uid);

        return true;
    }

    private SoundSpecifier? VgEmoteSound(EntityUid uid, EmoteSoundsPrototype proto, string emoteId)
    {
        if (proto.ID.StartsWith("UnisexSilicon"))
            return VgSiliconSounds.GetValueOrDefault(emoteId);

        if (_vgTypedEmote || !TryComp<HumanoidProfileComponent>(uid, out var humanoid))
            return null;

        var female = humanoid.Sex == Sex.Female;
        switch (emoteId)
        {
            // vg13 choose_sound(): species first, then women, then Tajaran men.
            case "Scream":
                if (humanoid.Species == "Vox")
                    return VgVoxShrieks;
                if (humanoid.Species == "Insectoid")
                    return VgInsectoidChitters;
                if (female)
                    return VgFemaleScreams;
                return humanoid.Species == "Tajaran" ? VgTajaranScreams : VgMaleScreams;
            case "Cough":
                return female ? VgFemaleCoughs : VgMaleCoughs;
            default:
                return null;
        }
    }

    /// <summary>
    ///     Whether a sound is one of vg13's (under /Audio/_VG/); a collection counts when all of it is.
    /// </summary>
    private bool VgIsVgSound(SoundSpecifier sound)
    {
        switch (sound)
        {
            case SoundPathSpecifier path:
                return path.Path.ToString().StartsWith(VgAudio);
            case SoundCollectionSpecifier { Collection: { } id } when ProtoMan.TryIndex<SoundCollectionPrototype>(id, out var collection):
                foreach (var file in collection.PickFiles)
                {
                    if (!file.ToString().StartsWith(VgAudio))
                        return false;
                }

                return collection.PickFiles.Count > 0;
            default:
                return false;
        }
    }
}
