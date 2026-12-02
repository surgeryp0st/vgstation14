using Content.Shared._VG.Body;
using Content.Shared.GameTicking;

namespace Content.Server._VG.Preferences;

/// <summary>
///     Applies vg13's character setup choices to whoever spawns from a profile (vg13 preferences copy_to()).
/// </summary>
public sealed partial class VgSpawnPreferencesSystem : EntitySystem
{
    [Dependency] private SharedVgBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (TryComp<VgBodyComponent>(ev.Mob, out var body))
            _body.ApplyPreferences((ev.Mob, body), ev.Profile.Vg);
    }
}
