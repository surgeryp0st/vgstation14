using Content.Server.Speech;
using Content.Shared._VG.Status;
using Robust.Shared.Random;
using Content.Shared.Speech;

namespace Content.Server._VG.Speech;

/// <summary>
///     vg13 treat_speech(): slurring mangles what you say with slur().
/// </summary>
public sealed class VgSpeechSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgStatusComponent, AccentGetEvent>(OnAccent);
    }

    private void OnAccent(EntityUid uid, VgStatusComponent comp, AccentGetEvent args)
    {
        if (comp.Slurring > 0)
            args.Message = VgSpeech.Slur(args.Message, _random);
    }
}
