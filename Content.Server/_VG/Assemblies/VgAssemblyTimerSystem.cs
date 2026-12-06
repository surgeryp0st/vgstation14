using Content.Server._VG.NanoUI;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction.Events;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Timing;

namespace Content.Server._VG.Assemblies;

/// <summary>
///     vg13's timer (code/modules/assembly/timer.dm): counts down a second at a time, ticking, and pulses at zero;
///     once, or over and over. The window is vg13's timing unit menu.
/// </summary>
public sealed class VgAssemblyTimerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private VgAssemblySystem _assembly = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public const int MaxTime = 600;

    /// <summary>vg13 SPEEDSUP_SECONDS: the ticks speed up over the last 3 seconds.</summary>
    private const int SpeedupSeconds = 3;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAssemblyTimerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgAssemblyTimerComponent, VgAssemblyActivateEvent>(OnActivate);
        SubscribeLocalEvent<VgAssemblyTimerComponent, VgAssemblySecuredEvent>(OnSecured);
        SubscribeLocalEvent<VgAssemblyTimerComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgAssemblyTimerComponent, VgNanoActionEvent>(OnNanoAction);
    }

    /// <summary>vg13 interact(): only a secured timer opens its menu.</summary>
    private void OnUseInHand(Entity<VgAssemblyTimerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (TryComp(ent, out VgAssemblyComponent? asm) && !asm.Secured)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-assembly-unsecured", ("item", ent.Owner)), null);
            return;
        }
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 activate(): starts or stops the countdown.</summary>
    private void OnActivate(Entity<VgAssemblyTimerComponent> ent, ref VgAssemblyActivateEvent args)
    {
        args.Handled = true;
        if (!TryComp(ent, out VgAssemblyComponent? asm) || !_assembly.TryBaseActivate((ent, asm)))
            return;
        SetTiming(ent, !ent.Comp.Timing);
    }

    private void OnSecured(Entity<VgAssemblyTimerComponent> ent, ref VgAssemblySecuredEvent args)
    {
        if (!args.Secured)
            SetTiming(ent, false);
    }

    private void SetTiming(Entity<VgAssemblyTimerComponent> ent, bool timing)
    {
        ent.Comp.Timing = timing;
        var now = _timing.CurTime;
        ent.Comp.NextSecond = now + Second;
        ent.Comp.NextTick = now;
        ent.Comp.TickStep = Math.Clamp(SpeedupSeconds - ent.Comp.Time, 0, SpeedupSeconds) * SpeedupSeconds;
        ent.Comp.TickPitch = 1f;
        Dirty(ent);
        _appearance.SetData(ent, VgAssemblyVisuals.Timing, timing);
        _nano.Update(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAssemblyTimerComponent, VgAssemblyComponent>();
        while (query.MoveNext(out var uid, out var timer, out var asm))
        {
            if (!timer.Timing)
                continue;

            if (!asm.Silent && timer.Time > 0 && now >= timer.NextTick)
                Tick((uid, timer));

            if (now < timer.NextSecond)
                continue;
            timer.NextSecond += Second;

            // vg13 countdown()
            if (timer.Time > 0)
            {
                timer.Time--;
                Dirty(uid, timer);
                _nano.Update(uid);
                continue;
            }

            if (!timer.Repeat)
            {
                timer.Timing = false;
                _appearance.SetData(uid, VgAssemblyVisuals.Timing, false);
            }
            TimerEnd((uid, asm));
            timer.Time = timer.DefaultTime;
            timer.TickStep = 0;
            timer.TickPitch = 1f;
            Dirty(uid, timer);
            _nano.Update(uid);
        }
    }

    /// <summary>vg13 timesoundloop(): a tick, sooner and higher over the last seconds.</summary>
    private void Tick(Entity<VgAssemblyTimerComponent> ent)
    {
        var timer = ent.Comp;
        var fast = timer.TickStep >= 7 && timer.Speedup == VgTimerSpeedup.Speed;
        _audio.PlayPvs(fast ? timer.FastTickSound : timer.TickSound, ent,
            AudioParams.Default.WithVariation(0.05f).WithPitchScale(timer.TickPitch));

        timer.NextTick = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1, 10 - timer.TickStep) / 10.0);
        if (timer.Speedup != VgTimerSpeedup.None && timer.Time <= SpeedupSeconds)
        {
            timer.TickStep++;
            if (timer.Speedup == VgTimerSpeedup.SpeedAndPitch)
                timer.TickPitch *= 1.03f;
        }
        else
        {
            timer.TickStep = 0;
            timer.TickPitch = 1f;
        }
    }

    /// <summary>vg13 timer_end(): a secured timer pulses and beeps.</summary>
    private void TimerEnd(Entity<VgAssemblyComponent> asm)
    {
        if (!asm.Comp.Secured)
            return;
        _assembly.Pulse(asm);
        _vgPopup.Visible(asm, Loc.GetString("vg-assembly-beep"), null, null);
        _assembly.StartCooldown(asm);
    }

    private void OnNanoData(Entity<VgAssemblyTimerComponent> ent, ref VgNanoDataEvent args)
    {
        var t = ent.Comp;
        args.Data = new
        {
            Timing = t.Timing,
            Time = $"{t.Time / 60}:{t.Time % 60:D2}",
            DefaultTime = $"{t.DefaultTime / 60}:{t.DefaultTime % 60:D2}",
            Silent = TryComp(ent, out VgAssemblyComponent? asm) && asm.Silent,
            Speedup = t.Speedup switch
            {
                VgTimerSpeedup.SpeedAndPitch => Loc.GetString("vg-timer-speedup-pitch"),
                VgTimerSpeedup.Speed => Loc.GetString("vg-timer-speedup-speed"),
                _ => Loc.GetString("vg-timer-speedup-none"),
            },
            Repeat = t.Repeat,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgAssemblyTimerComponent> ent, ref VgNanoActionEvent args)
    {
        if (!TryComp(ent, out VgAssemblyComponent? asm))
            return;
        var t = ent.Comp;
        switch (args.Action)
        {
            case "time":
                _assembly.Activate(ent, args.Actor);
                break;
            case "tp" when args.TryGetInt("d", out var d):
                t.Time = Math.Clamp(t.Time + d, 0, MaxTime);
                break;
            case "mode":
                t.Repeat = !t.Repeat;
                break;
            case "silent":
                asm.Silent = !asm.Silent;
                break;
            case "speedup":
                t.Speedup = (VgTimerSpeedup) (((int) t.Speedup + 1) % 3);
                break;
            case "default":
                t.DefaultTime = t.Time;
                break;
            default:
                return;
        }
        Dirty(ent);
    }
}
