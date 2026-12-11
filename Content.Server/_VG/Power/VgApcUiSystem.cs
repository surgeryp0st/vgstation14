using Content.Server.Power.Components;
using Content.Shared._VG.Power;
using Content.Shared._VG.VGUI;
using Content.Shared.Access.Systems;
using Content.Shared.APC;

namespace Content.Server._VG.Power;

/// <summary>
///     vg13's APC window (apc.tmpl) on SS14's APCs. SS14's access reader stands in for vg13's interface lock (locked for
///     whoever lacks the access), charge mode is the battery's charging, and the channels are the port's vg13 channels.
/// </summary>
public sealed class VgApcUiSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private VgApcChannelSystem _channels = default!;

    private static readonly (VgPowerChannel Channel, string Title)[] Channels =
    {
        (VgPowerChannel.Equipment, "Equipment"),
        (VgPowerChannel.Lighting, "Lighting"),
        (VgPowerChannel.Environment, "Environment"),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ApcComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<ApcComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private void OnVgUiData(Entity<ApcComponent> ent, ref VgUiDataEvent args)
    {
        if (!TryComp<PowerNetworkBatteryComponent>(ent, out var net))
            return;

        var battery = net.NetworkBattery;
        var charge = battery.Capacity > 0 ? battery.CurrentStorage / battery.Capacity : 0;
        // Every APC has the vg13 channels (VgApcChannelSystem adds them on its next tick).
        var vgChannels = EnsureComp<VgApcChannelsComponent>(ent);
        var channels = new List<object>();
        foreach (var (channel, title) in Channels)
        {
            channels.Add(new
            {
                Id = channel.ToString().ToLowerInvariant(),
                Title = title,
                PowerLoad = MathF.Round(_channels.ChannelLoad(ent.Comp, channel)),
                Status = (int) _channels.GetState(vgChannels, channel),
            });
        }

        args.Data = new
        {
            Locked = !_access.IsAllowed(args.Actor, ent),
            IsOperating = ent.Comp.MainBreakerEnabled,
            ExternalPower = ent.Comp.LastExternalState switch
            {
                ApcExternalPowerState.Good => 2,
                ApcExternalPowerState.Low => 1,
                _ => 0,
            },
            PowerCellStatus = charge * 100,
            PowerCellCharge = MathF.Round(battery.CurrentStorage / 1000),
            PowerCellMaxCharge = MathF.Round(battery.Capacity / 1000),
            ChargeMode = net.CanCharge,
            // vg13 charging: 0 not charging, 1 charging, 2 full.
            ChargingStatus = charge > 0.99f ? 2 : battery.CurrentReceiving > battery.CurrentSupply ? 1 : 0,
            PowerChannels = channels,
            TotalLoad = MathF.Round(battery.CurrentSupply),
        };
    }

    /// <summary>vg13 Topic(): breaker, cmode and the channels' auto/on/off, behind SS14's access reader.</summary>
    private void OnVgUiAction(Entity<ApcComponent> ent, ref VgUiActionEvent args)
    {
        switch (args.Action)
        {
            case "breaker":
                RaiseLocalEvent(ent, new ApcToggleMainBreakerMessage { Actor = args.Actor });
                break;
            case "cmode" when _access.IsAllowed(args.Actor, ent) && TryComp<PowerNetworkBatteryComponent>(ent, out var net):
                net.CanCharge = !net.CanCharge;
                break;
            case "channel" when args.TryGetString("channel", out var channel) && args.TryGetString("mode", out var mode)
                                && Enum.TryParse<VgPowerChannel>(channel, true, out var which)
                                && Enum.TryParse<VgApcChannelMode>(mode, true, out var setting):
                RaiseLocalEvent(ent, new VgApcSetChannelMessage(which, setting) { Actor = args.Actor });
                break;
        }
    }
}
