using Content.Shared._VG.Botany.SeedStorage;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Botany;

/// <inheritdoc/>
public sealed partial class VgSeedStorageSystem : SharedVgSeedStorageSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;

    protected override void UpdateUI(Entity<VgSeedStorageComponent> ent)
    {
        if (_ui.TryGetOpenUi<VgSeedStorageBoundUserInterface>(ent.Owner, VgSeedStorageUiKey.Key, out var bui))
            bui.Refresh();
    }
}
