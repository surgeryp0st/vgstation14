using Content.Server.Wires;
using Content.Shared._VG.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Wires;

namespace Content.Server._VG.Doors;

/// <summary>
///     One of vg13's airlock wires (code/datums/wires/airlock.dm) in SS14's wire window. What cutting, mending and
///     pulsing do is <see cref="VgAirlockSystem"/>'s. Six of them carry the lights that stand for the six status
///     lines of vg13's window.
/// </summary>
[DataDefinition]
public sealed partial class VgAirlockWireAction : BaseWireAction
{
    [DataField(required: true)]
    public VgAirlockWire Kind;

    private string? _name;
    private Color? _color;

    /// <summary>The wire's name in logs: vg13's wire_names.</summary>
    public override string Name
    {
        get => _name ?? "wire-name-vg-airlock-" + Kind.ToString().ToLowerInvariant();
        set => _name = value;
    }

    public override Color Color
    {
        get => _color ?? Kind switch
        {
            VgAirlockWire.Bolts => Color.Red,
            VgAirlockWire.Lights => Color.Yellow,
            VgAirlockWire.MainPower => Color.LimeGreen,
            VgAirlockWire.AiControl => Color.DeepSkyBlue,
            VgAirlockWire.Safety => Color.Orange,
            VgAirlockWire.Speed => Color.Orange,
            _ => Color.White,
        };
        set => _color = value;
    }

    // vg13's window shows its status lines with or without power; only the test light says whether there's power.
    public override bool LightRequiresPower { get; set; } = false;

    public override object? StatusKey => Kind switch
    {
        VgAirlockWire.Bolts => VgAirlockWireKey.Bolts,
        VgAirlockWire.Lights => VgAirlockWireKey.BoltLights,
        VgAirlockWire.MainPower => VgAirlockWireKey.TestLight,
        VgAirlockWire.AiControl => VgAirlockWireKey.AiControl,
        VgAirlockWire.Safety => VgAirlockWireKey.CheckWiring,
        VgAirlockWire.Speed => VgAirlockWireKey.CheckTiming,
        _ => null,
    };

    public override StatusLightData? GetStatusLightData(Wire wire)
    {
        if (StatusKey is not VgAirlockWireKey key)
            return null;
        var state = GetLightState(wire);
        return state == null
            ? null
            : new StatusLightData(Color, state.Value, Loc.GetString("wire-light-vg-airlock-" + key.ToString().ToLowerInvariant()));
    }

    /// <summary>vg13's GetInteractWindow() lines, as lights.</summary>
    public override StatusLightState? GetLightState(Wire wire)
    {
        var uid = wire.Owner;
        if (!EntityManager.TryGetComponent(uid, out VgAirlockComponent? comp))
            return null;

        static StatusLightState On(bool on) => on ? StatusLightState.On : StatusLightState.Off;

        return Kind switch
        {
            // "The door bolts have fallen!" / "The door bolts look up."
            VgAirlockWire.Bolts => On(EntityManager.TryGetComponent(uid, out DoorBoltComponent? bolts) && bolts.BoltsDown),
            // "The door bolt lights are on." / "... are off!"
            VgAirlockWire.Lights => On(EntityManager.TryGetComponent(uid, out DoorBoltComponent? lights) && lights.BoltLightsEnabled),
            // "The test light is on." while the door has power.
            VgAirlockWire.MainPower => On(IsPowered(uid)),
            // "The 'AI control allowed' light is on."
            VgAirlockWire.AiControl => On(EntityManager.TryGetComponent(uid, out StationAiWhitelistComponent? ai) && ai.Enabled),
            // "The 'Check Wiring' light is on." with the safety off.
            VgAirlockWire.Safety => On(EntityManager.TryGetComponent(uid, out AirlockComponent? airlock) && !airlock.Safety),
            // "The 'Check Timing Mechanism' light is on." at the fast speed.
            VgAirlockWire.Speed => On(!comp.NormalSpeed),
            _ => null,
        };
    }

    public override bool Cut(EntityUid user, Wire wire)
    {
        base.Cut(user, wire);
        if (EntityManager.TryGetComponent(wire.Owner, out VgAirlockComponent? comp))
            EntityManager.System<VgAirlockSystem>().WireCut((wire.Owner, comp), user, wire, mended: false);
        return true;
    }

    public override bool Mend(EntityUid user, Wire wire)
    {
        base.Mend(user, wire);
        if (EntityManager.TryGetComponent(wire.Owner, out VgAirlockComponent? comp))
            EntityManager.System<VgAirlockSystem>().WireCut((wire.Owner, comp), user, wire, mended: true);
        return true;
    }

    public override void Pulse(EntityUid user, Wire wire)
    {
        base.Pulse(user, wire);
        if (EntityManager.TryGetComponent(wire.Owner, out VgAirlockComponent? comp))
            EntityManager.System<VgAirlockSystem>().WirePulsed((wire.Owner, comp), user, wire);
    }

    // vg13 has two main and two backup power wires; one of each kind otherwise.
    public override bool AddWire(Wire wire, int count) => true;
}
