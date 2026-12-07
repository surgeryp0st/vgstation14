using Content.Server._VG.NanoUI;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Assemblies;

/// <summary>
///     vg13's remote signaling device (code/modules/assembly/signaler.dm): sends "ACTIVATE" on its frequency with its
///     code; every other signaler on that frequency and code pulses. The window is vg13's frequency and code menu.
/// </summary>
public sealed class VgSignalerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VgAssemblySystem _assembly = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public const int MinFrequency = 1201;
    public const int MaxFrequency = 1599;

    /// <summary>The signaler's own cooldown (vg13 cooldown = 1).</summary>
    private static readonly TimeSpan SendCooldown = TimeSpan.FromSeconds(1);

    /// <summary>vg13 processing_objects: the deadman check runs on the 2 s object tick.</summary>
    private static readonly TimeSpan DeadmanTick = TimeSpan.FromSeconds(2);

    private TimeSpan _nextDeadman;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSignalerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgSignalerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgSignalerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSignalerComponent, VgAssemblyActivateEvent>(OnActivate);
        SubscribeLocalEvent<VgSignalerComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgSignalerComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgSignalerComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgSignalerComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnStartup(Entity<VgSignalerComponent> ent, ref ComponentStartup args)
    {
        if (TryComp(ent, out VgAssemblyComponent? asm))
            asm.Wires = VgAssemblyWires.Receive | VgAssemblyWires.Pulse | VgAssemblyWires.RadioReceive | VgAssemblyWires.RadioPulse;
        _appearance.SetData(ent, VgAssemblyVisuals.AutoSignal, ent.Comp.AutoSignal);
    }

    /// <summary>vg13 interact(): send at once with autosignal, else the menu.</summary>
    private void OnUseInHand(Entity<VgSignalerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (ent.Comp.AutoSignal)
            AttemptActivate(ent, args.User);
        else
            _nano.Open(ent, args.User);
    }

    /// <summary>vg13: a signaler used on another copies its frequency and code, if both are secured.</summary>
    private void OnInteractUsing(Entity<VgSignalerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp(args.Used, out VgSignalerComponent? other))
            return;
        args.Handled = true;

        if (!IsSecured(ent) || !IsSecured(args.Used))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-signaler-resecure"), null);
            return;
        }

        ent.Comp.Code = other.Code;
        ent.Comp.Frequency = other.Frequency;
        Dirty(ent);
        _nano.Update(ent);
        _vgPopup.Self(args.User, Loc.GetString("vg-signaler-copied", ("item", ent.Owner)), null);
    }

    private bool IsSecured(EntityUid uid) => TryComp(uid, out VgAssemblyComponent? asm) && asm.Secured;

    /// <summary>vg13 attempt_activate(): from the window or autosignal, with a message while cooling down.</summary>
    private void AttemptActivate(Entity<VgSignalerComponent> ent, EntityUid user)
    {
        if (!TryComp(ent, out VgAssemblyComponent? asm))
            return;
        if (_assembly.OnCooldown((ent, asm)))
        {
            _vgPopup.Self(user, Loc.GetString("vg-signaler-wait"), null);
            return;
        }
        _assembly.Activate(ent, user);
    }

    /// <summary>vg13 activate(): one signal a second; the signaler doesn't need to be secured.</summary>
    private void OnActivate(Entity<VgSignalerComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || _assembly.OnCooldown((ent, asm)))
            return;
        _assembly.StartCooldown((ent, asm), SendCooldown);
        Signal((ent, ent.Comp, asm));
        args.Activated = true;
    }

    /// <summary>vg13 signal() and receive_signal(): every other signaler on the frequency and code pulses.</summary>
    public void Signal(Entity<VgSignalerComponent, VgAssemblyComponent> ent)
    {
        var (uid, signaler, asm) = ent;
        if (signaler.Frequency is < MinFrequency or > MaxFrequency || signaler.Code is < 1 or > 100)
            return;

        if (!asm.Silent)
            _audio.PlayPvs(signaler.SendSound, uid);

        Broadcast(uid, signaler.Frequency, signaler.Code);
    }

    /// <summary>
    ///     A signal on a frequency and code from something that isn't a signaler itself (a PDA cartridge's radio).
    /// </summary>
    public void Broadcast(EntityUid? uid, int frequency, int code)
    {
        if (frequency is < MinFrequency or > MaxFrequency || code is < 1 or > 100)
            return;

        var query = EntityQueryEnumerator<VgSignalerComponent, VgAssemblyComponent>();
        var receivers = new List<Entity<VgAssemblyComponent>>();
        while (query.MoveNext(out var other, out var otherSignaler, out var otherAsm))
        {
            if (other == uid
                || otherSignaler.Frequency != frequency
                || otherSignaler.Code != code
                || (otherAsm.Wires & VgAssemblyWires.RadioReceive) == 0)
                continue;
            receivers.Add((other, otherAsm));
        }

        foreach (var receiver in receivers)
        {
            _assembly.Pulse(receiver, radio: true);
            _vgPopup.Visible(receiver, Loc.GetString("vg-assembly-beep"), null, null);
        }
    }

    private void OnNanoData(Entity<VgSignalerComponent> ent, ref VgNanoDataEvent args)
    {
        var silent = TryComp(ent, out VgAssemblyComponent? asm) && asm.Silent;
        args.Data = new
        {
            Frequency = ent.Comp.Frequency,
            FrequencyText = FormatFrequency(ent.Comp.Frequency),
            Code = ent.Comp.Code,
            Silent = silent,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgSignalerComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "freq" when args.TryGetInt("d", out var d):
                ent.Comp.Frequency = SanitizeFrequency(ent.Comp.Frequency + d);
                break;
            case "code" when args.TryGetInt("d", out var d):
                ent.Comp.Code = Math.Clamp(ent.Comp.Code + d, 1, 100);
                break;
            case "send":
                AttemptActivate(ent, args.Actor);
                break;
            case "silent" when TryComp(ent, out VgAssemblyComponent? asm):
                asm.Silent = !asm.Silent;
                break;
            default:
                return;
        }
        Dirty(ent);
    }

    /// <summary>vg13 AltClick(): switch between the menu and sending on use.</summary>
    private void OnAltVerbs(Entity<VgSignalerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-signaler-verb-autosignal"),
            Act = () =>
            {
                ent.Comp.AutoSignal = !ent.Comp.AutoSignal;
                Dirty(ent);
                _appearance.SetData(ent, VgAssemblyVisuals.AutoSignal, ent.Comp.AutoSignal);
                _vgPopup.Self(user, Loc.GetString(ent.Comp.AutoSignal ? "vg-signaler-autosignal-on" : "vg-signaler-autosignal-off"), null);
            },
        });
    }

    /// <summary>vg13 deadman_it(): "Threaten to push the button!"</summary>
    private void OnVerbs(Entity<VgSignalerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !_hands.IsHolding(args.User, ent))
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-signaler-verb-deadman"),
            Act = () =>
            {
                ent.Comp.Deadman = true;
                _vgPopup.Visible(user, Loc.GetString("vg-signaler-deadman", ("user", user), ("item", ent.Owner)), null, null);
            },
        });
    }

    /// <summary>vg13 process() while deadman: let go of it and there's a 5% chance a tick it goes off.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextDeadman)
            return;
        _nextDeadman = now + DeadmanTick;

        var query = EntityQueryEnumerator<VgSignalerComponent>();
        while (query.MoveNext(out var uid, out var signaler))
        {
            if (!signaler.Deadman)
                continue;

            var holder = Transform(uid).ParentUid;
            if (!_hands.IsHolding(holder, uid))
            {
                if (_random.Prob(0.05f))
                    _assembly.Activate(uid);
                signaler.Deadman = false;
            }
            else if (_random.Prob(0.05f))
            {
                _vgPopup.Visible(holder, Loc.GetString("vg-signaler-twitch", ("user", holder), ("item", uid)), null, null);
            }
        }
    }

    /// <summary>vg13 sanitize_frequency(): 120.1 to 159.9, odd last digit.</summary>
    public static int SanitizeFrequency(int f)
    {
        f = Math.Clamp(f, MinFrequency, MaxFrequency);
        if (f % 2 == 0)
            f += 1;
        return f;
    }

    /// <summary>vg13 format_frequency(): 1457 is "145.7".</summary>
    public static string FormatFrequency(int f) => $"{f / 10}.{f % 10}";
}
