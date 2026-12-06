namespace Content.Shared._VG.Botany.SeedStorage;

/// <summary>
///     vg13 seed extractor (seed_extractor.dm): produce put in comes out as packets of its line, kept inside in piles
///     that the window (NanoUI seed_storage) lists and vends. The server does the work (seed lines are server-side).
/// </summary>
public abstract partial class SharedVgSeedStorageSystem : EntitySystem;
