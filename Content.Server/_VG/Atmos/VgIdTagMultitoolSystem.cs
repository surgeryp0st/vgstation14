// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Tools;
using Content.Server.Administration;
using Content.Server.Atmos.Piping.Binary.Components;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Shared._VG.Security;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Interaction;
using Robust.Shared.Player;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13 multitool_topic() "set_id": a multitool on a device an atmospherics automations console drives (pumps,
///     digital valves, injectors, vents, scrubbers, sensors, meters, emitters) asks for its new ID tag. vg13's
///     configuration page also set the device's radio frequency; frequencies aren't kept here.
/// </summary>
public sealed class VgIdTagMultitoolSystem : EntitySystem
{
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private VgToolUseSystem _tools = default!;

    private const string Pulsing = "Pulsing";
    /// <summary>Long enough for any tag vg13's maps use.</summary>
    private const int MaxLength = 50;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GasPressurePumpComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<GasVolumePumpComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<SignalControlledValveComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<GasOutletInjectorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<GasVentPumpComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<GasVentScrubberComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgGasSensorComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing<T>(Entity<T> ent, ref InteractUsingEvent args) where T : IComponent
    {
        TryRetag(ent, ref args);
    }

    /// <summary>A multitool on the device: asks for its ID tag. Also for systems that handle the device's other tools.</summary>
    public void TryRetag(EntityUid device, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.Is(args.Used, Pulsing) || !TryComp<ActorComponent>(args.User, out var actor))
            return;
        args.Handled = true;

        var user = args.User;
        var old = CompOrNull<VgIdTagComponent>(device)?.IdTag ?? "";
        _dialog.OpenText(actor.PlayerSession, Name(device), Loc.GetString("vg-id-tag-prompt"), old, text =>
        {
            if (TerminatingOrDeleted(device) || !_interaction.InRangeUnobstructed(user, device))
                return;
            var tag = text.Trim();
            if (tag.Length == 0)
                return;
            EnsureComp<VgIdTagComponent>(device).IdTag = tag[..Math.Min(tag.Length, MaxLength)];
        });
    }
}
