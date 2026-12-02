using Content.Shared._VG.Body;
using Content.Shared._VG.Preferences;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Preferences;

/// <summary>
///     Applies vg13's character setup choices to whoever spawns from a profile (vg13 preferences copy_to()).
/// </summary>
public sealed partial class VgSpawnPreferencesSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgHandicapSystem _handicaps = default!;

    private static readonly EntProtoId Inhaler = "VgInhaler";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        Apply(ev.Mob, ev.Profile.Vg);
    }

    public void Apply(EntityUid mob, VgCharacterSettings settings)
    {
        if (!TryComp<VgBodyComponent>(mob, out var body))
            return;

        _body.ApplyPreferences((mob, body), settings);
        _handicaps.Apply(mob, settings.Disabilities);

        if ((settings.Disabilities & VgDisability.Asthma) != 0)
            Give(mob, Inhaler);
    }

    /// <summary>
    ///     Into the bag on their back, or else a free hand.
    /// </summary>
    private void Give(EntityUid mob, EntProtoId prototype)
    {
        var item = Spawn(prototype, Transform(mob).Coordinates);
        if (_inventory.TryGetSlotEntity(mob, "back", out var bag) &&
            TryComp<StorageComponent>(bag, out var storage) &&
            _storage.Insert(bag.Value, item, out _, storageComp: storage, playSound: false))
        {
            return;
        }

        _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
    }
}
