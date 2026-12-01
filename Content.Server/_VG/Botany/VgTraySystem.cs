using Content.Server.Administration;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Botany.Trays;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Labels.EntitySystems;
using Robust.Server.Player;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany;

/// <summary>
/// Server side of the /vg/ tray: sealed air while the lid is closed, topped up from the tray's gas tank.
/// </summary>
public sealed partial class VgTraySystem : SharedVgTraySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GasTankSystem _gasTank = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private LabelSystem _label = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;

    private static readonly TimeSpan TopUpInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextTopUp;

    protected override void OnLidChanged(Entity<VgTrayComponent> ent)
    {
        var tile = _atmos.GetContainingMixture(ent.Owner, ignoreExposed: true, excite: true);

        if (ent.Comp.LidClosed)
        {
            // Seal in a tray's worth of the room's air.
            var air = new GasMixture(ent.Comp.Volume) { Temperature = tile?.Temperature ?? Atmospherics.T20C };
            if (tile is { TotalMoles: > 0 })
                _atmos.Merge(air, tile.RemoveRatio(ent.Comp.Volume / tile.Volume));
            ent.Comp.Air = air;
            return;
        }

        // Release it back into the room.
        if (ent.Comp.Air is { } sealedAir && tile != null)
            _atmos.Merge(tile, sealedAir);
        ent.Comp.Air = null;
    }

    /// <summary>
    /// The plant in a closed tray breathes the tray's air (upstream's plant systems ask atmos for "exposed" air).
    /// </summary>
    [SubscribeLocalEvent]
    private void OnGetAir(Entity<VgInClosedTrayComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || !TryComp<VgTrayComponent>(ent.Comp.Tray, out var tray) || !tray.LidClosed)
            return;

        if (tray.Air == null)
            OnLidChanged((ent.Comp.Tray, tray)); // e.g. a map saved with the lid closed

        args.Gas = tray.Air;
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnLabelRequest(Entity<VgTrayComponent> ent, ref VgTrayLabelRequestEvent args)
    {
        if (!_player.TryGetSessionByEntity(args.User, out var session))
            return;

        _dialog.OpenDialog(session,
            Loc.GetString("vg-tray-label-title"),
            Loc.GetString("vg-tray-label-prompt"),
            (string text) =>
            {
                if (Deleted(ent))
                    return;
                // /vg/: up to 32 characters; empty removes the label.
                text = text.Trim();
                if (text.Length > 32)
                    text = text[..32];
                _label.Label(ent, string.IsNullOrEmpty(text) ? null : text);
            });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextTopUp)
            return;
        _nextTopUp = _timing.CurTime + TopUpInterval;

        var query = EntityQueryEnumerator<VgTrayComponent>();
        while (query.MoveNext(out var uid, out var tray))
        {
            if (!tray.LidClosed || tray.Air is not { } air)
                continue;

            UpdateClosedMarker((uid, tray)); // a new plant may have grown since the lid closed

            if (_itemSlots.GetItemOrNull(uid, tray.TankSlotId) is not { } tankUid
                || !TryComp<GasTankComponent>(tankUid, out var tank))
                continue;

            // Top the sealed air up to the target pressure from the tank.
            var temperature = air.Temperature > 0 ? air.Temperature : Atmospherics.T20C;
            var missing = (tray.TargetPressure - air.Pressure) * air.Volume / (Atmospherics.R * temperature);
            if (missing <= 0.01f)
                continue;

            var drawn = _gasTank.RemoveAir((tankUid, tank), missing);
            _atmos.Merge(air, drawn);
        }
    }
}
