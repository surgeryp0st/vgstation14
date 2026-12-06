using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.Popups;
using Content.Shared.Chat;
using Content.Shared.Interaction;
using Content.Shared.Speech;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._VG.Assemblies;

/// <summary>
///     vg13's voice analyzer (code/modules/assembly/voice.dm) and igniter (igniter.dm).
///     The voice analyzer, used, starts recording: the next thing said near it is its activation message, and it
///     pulses whenever that's said again (with no message, whenever anything is said). The igniter, activated, sparks
///     and heats its tile.
/// </summary>
public sealed class VgVoiceIgniterSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private VgAssemblySystem _assembly = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier BuzzSound = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");
    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");

    /// <summary>vg13 try_hotspot_expose(1000, LARGE_FLAME).</summary>
    private const float IgniteTemperature = 1000f;
    private const float LargeFlame = 675f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgVoiceAnalyzerComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<VgVoiceAnalyzerComponent, VgAssemblyActivateEvent>(OnVoiceActivate);
        SubscribeLocalEvent<VgVoiceAnalyzerComponent, VgAssemblySecuredEvent>(OnVoiceSecured);
        SubscribeLocalEvent<VgVoiceAnalyzerComponent, InteractUsingEvent>(OnVoiceInteractUsing);
        SubscribeLocalEvent<VgIgniterAssemblyComponent, VgAssemblyActivateEvent>(OnIgniterActivate);
        SubscribeLocalEvent<VgIgniterAssemblyComponent, ComponentStartup>((uid, _, _) =>
        {
            if (TryComp(uid, out VgAssemblyComponent? asm))
                asm.Wires = VgAssemblyWires.Receive;
        });
    }

    /// <summary>vg13 Hear().</summary>
    private void OnListen(Entity<VgVoiceAnalyzerComponent> ent, ref ListenEvent args)
    {
        if (args.Source == ent.Owner)
            return;

        if (ent.Comp.Listening)
        {
            ent.Comp.Recorded = args.Message;
            ent.Comp.Listening = false;
            Say(ent, Loc.GetString("vg-voice-recorded", ("message", args.Message)));
            return;
        }

        if (ent.Comp.Recorded.Length > 0
            && !args.Message.Contains(ent.Comp.Recorded, StringComparison.OrdinalIgnoreCase))
            return;

        // Assemblies can't set each other off by talking.
        if (HasComp<VgAssemblyComponent>(args.Source))
        {
            _audio.PlayPvs(BuzzSound, ent, AudioParams.Default.WithVolume(-6f));
            return;
        }

        if (TryComp(ent, out VgAssemblyComponent? asm))
            _assembly.Pulse((ent, asm));
    }

    /// <summary>vg13 activate(): a secured analyzer starts or stops recording.</summary>
    private void OnVoiceActivate(Entity<VgVoiceAnalyzerComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !asm.Secured)
            return;
        ent.Comp.Listening = !ent.Comp.Listening;
        Say(ent, Loc.GetString(ent.Comp.Listening ? "vg-voice-recording-on" : "vg-voice-recording-off"));
        args.Activated = true;
    }

    private void OnVoiceSecured(Entity<VgVoiceAnalyzerComponent> ent, ref VgAssemblySecuredEvent args)
    {
        ent.Comp.Listening = false;
    }

    /// <summary>vg13: a multitool mutes or unmutes its speaker.</summary>
    private void OnVoiceInteractUsing(Entity<VgVoiceAnalyzerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, "Pulsing"))
            return;
        args.Handled = true;
        ent.Comp.Muted = !ent.Comp.Muted;
        _vgPopup.Self(args.User, Loc.GetString(ent.Comp.Muted ? "vg-voice-muted" : "vg-voice-unmuted", ("item", ent.Owner)), null);
    }

    private void Say(Entity<VgVoiceAnalyzerComponent> ent, string message)
    {
        if (ent.Comp.Muted)
            return;
        _chat.TrySendInGameICMessage(ent, message, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    /// <summary>vg13 igniter activate(): sparks and a hotspot on its tile.</summary>
    private void OnIgniterActivate(Entity<VgIgniterAssemblyComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !_assembly.TryBaseActivate((ent, asm)))
            return;
        args.Activated = true;

        var coords = _transform.GetMoverCoordinates(ent);
        Spawn("EffectSparks", coords);
        _audio.PlayPvs(SparkSound, ent);

        var xform = Transform(ent);
        if (xform.GridUid is { } grid)
        {
            var tile = _transform.GetGridTilePositionOrDefault((ent, xform));
            _atmos.HotspotExpose(grid, tile, IgniteTemperature, LargeFlame, ent, soh: true);
        }
    }
}
