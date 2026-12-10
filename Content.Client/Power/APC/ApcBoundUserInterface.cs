using Content.Client.Power.APC.UI;
using Content.Shared.Access.Systems;
using Content.Shared.APC;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Player;

namespace Content.Client.Power.APC
{
    [UsedImplicitly]
    public sealed class ApcBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ApcMenu? _menu;

        public ApcBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();
            _menu = this.CreateWindow<ApcMenu>();
            _menu.SetEntity(Owner);
            _menu.OnBreaker += BreakerPressed;
            _menu.SetVgApc(Owner); // VG
            _menu.OnVgChannel += (channel, mode) => SendMessage(new Content.Shared._VG.Power.VgApcSetChannelMessage(channel, mode)); // VG
            _menu.OnVgCoverLock += () => SendMessage(new Content.Shared._VG.Power.VgApcCoverLockMessage()); // VG

            var hasAccess = false;
            if (PlayerManager.LocalEntity != null)
            {
                var accessReader = EntMan.System<AccessReaderSystem>();
                hasAccess = Content.Shared._VG.Power.VgApcInterface.Allowed(EntMan, (EntityUid)PlayerManager.LocalEntity, Owner) ?? accessReader.IsAllowed((EntityUid)PlayerManager.LocalEntity, Owner); // VG: vg13's interface lock
            }
            _menu?.SetAccessEnabled(hasAccess);
            _menu?.SetVgAccess(hasAccess); // VG
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (ApcBoundInterfaceState) state;
            if (PlayerManager.LocalEntity is { } vgUser && Content.Shared._VG.Power.VgApcInterface.Allowed(EntMan, vgUser, Owner) is { } vgAllowed) { _menu?.SetAccessEnabled(vgAllowed); _menu?.SetVgAccess(vgAllowed); } // VG: an ID swipe can lock it while open
            _menu?.UpdateState(castState);
        }

        public void BreakerPressed()
        {
            SendMessage(new ApcToggleMainBreakerMessage());
        }
    }
}
