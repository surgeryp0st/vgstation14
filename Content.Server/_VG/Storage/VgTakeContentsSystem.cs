using Content.Server.GameTicking;
using Content.Shared._VG.Storage;
using Content.Shared.GameTicking;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Map;

namespace Content.Server._VG.Storage;

/// <summary>vg13 closet take_contents() at round start.</summary>
public sealed class VgTakeContentsSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTakeContentsComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgTakeContentsComponent> ent, ref MapInitEvent args)
    {
        // vg13: only before the game is playing, so the station's maps; a closet spawned or built mid-round doesn't.
        if (_ticker.RunLevel == GameRunLevel.InRound)
            return;
        TakeContents(ent);
    }

    /// <summary>vg13 take_contents(): everything loose on the closet's tile goes in, until it's full.</summary>
    public void TakeContents(EntityUid uid)
    {
        if (!TryComp<EntityStorageComponent>(uid, out var storage) || storage.Open)
            return;

        var entities = _lookup.GetEntitiesInRange(new EntityCoordinates(uid, storage.EnteringOffset), storage.EnteringRange,
            LookupFlags.Approximate | LookupFlags.Dynamic | LookupFlags.Sundries);
        entities.Remove(uid);
        foreach (var entity in entities)
        {
            if (storage.Contents.ContainedEntities.Count >= storage.Capacity)
                break;
            if (_storage.CanInsert(entity, uid, storage))
                _storage.AddToContents(entity, uid, storage);
        }
    }
}
