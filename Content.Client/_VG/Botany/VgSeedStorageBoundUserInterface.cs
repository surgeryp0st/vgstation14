using Content.Shared._VG.Botany.SeedStorage;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Botany;

public sealed class VgSeedStorageBoundUserInterface : BoundUserInterface
{
    private VgSeedStorageWindow? _window;

    public VgSeedStorageBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VgSeedStorageWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.OnDispense += (key, amount) => SendPredictedMessage(new VgSeedStorageDispenseMessage(key, amount));
        Refresh();
    }

    public void Refresh()
    {
        if (_window == null || !EntMan.TryGetComponent(Owner, out VgSeedStorageComponent? storage))
            return;

        _window.Populate(storage.Piles);
    }
}
