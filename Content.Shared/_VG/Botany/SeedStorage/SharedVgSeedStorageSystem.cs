namespace Content.Shared._VG.Botany.SeedStorage;

/// <summary>
///     vg13 seed extractor (seed_extractor.dm): produce put in comes out as packets of its line, kept inside in piles
///     that the window lists and vends. The server does the work (seed lines are server-side); the client only draws
///     <see cref="VgSeedStorageComponent.Piles"/>.
/// </summary>
public abstract partial class SharedVgSeedStorageSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSeedStorageComponent, AfterAutoHandleStateEvent>((ent, ref _) => UpdateUI(ent));
    }

    /// <summary>Called when the pile list changes, so the client can refresh an open window.</summary>
    protected virtual void UpdateUI(Entity<VgSeedStorageComponent> ent)
    {
    }
}
