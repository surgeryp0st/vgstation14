using Content.Shared._VG.DoAfter;
using Content.Shared.DoAfter;

namespace Content.Server._VG.DoAfter;

/// <summary>
///     vg13's do_after() for server code: one call that starts a timed action and runs a callback when it finishes,
///     in place of SS14's event class and subscription per action. It rides on SS14's do-after, so the progress bar
///     and the interruptions are SS14's.
///     <code>
///     _vgDoAfter.Start(user, 8, target, () => YankOut(target, user, item), used: item);
///     </code>
///     The callback runs later, on another tick: look components up again inside it rather than capturing them,
///     and check anything that may have changed since (the do-after itself only watches what its options say).
///     Callbacks live in memory only, so a timed action doesn't outlast the round or a saved map.
/// </summary>
public sealed partial class VgDoAfterSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCallbackDoAfterEvent>(OnDoAfter);
    }

    /// <summary>
    ///     Starts a timed action. The defaults are vg13's do_after() checks: the user and the target stay where they
    ///     are, and the user keeps the same thing in the same hand.
    /// </summary>
    /// <param name="user">Who is doing it; the progress bar is theirs.</param>
    /// <param name="seconds">How long it takes. Zero or less finishes at once, as in vg13.</param>
    /// <param name="target">What it is done to, if anything.</param>
    /// <param name="done">Run when the time is up and nothing interrupted it.</param>
    /// <param name="used">The tool, if any.</param>
    /// <param name="cancelled">Run if it was interrupted.</param>
    /// <param name="needHand">vg13 needhand: the user needs a hand and must keep its item and not switch hands.</param>
    /// <param name="breakOnMove">The user or the target moving interrupts it.</param>
    /// <param name="breakOnDamage">The user taking damage interrupts it.</param>
    /// <param name="check">vg13 custom_checks: asked while it runs; false interrupts it.</param>
    /// <param name="configure">Changes any other SS14 option before it starts.</param>
    /// <param name="key">
    ///     Names the action for SS14's duplicate rules (the same action on the same target with the same tool can't
    ///     be started twice). Left out, it is the place in the code that called this.
    /// </param>
    /// <returns>False if it couldn't start; neither callback runs then.</returns>
    public bool Start(
        EntityUid user,
        float seconds,
        EntityUid? target,
        Action done,
        EntityUid? used = null,
        Action? cancelled = null,
        bool needHand = true,
        bool breakOnMove = true,
        bool breakOnDamage = false,
        Func<bool>? check = null,
        Action<DoAfterArgs>? configure = null,
        string? key = null,
        [System.Runtime.CompilerServices.CallerFilePath] string callerFile = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int callerLine = 0)
    {
        if (!Exists(user))
        {
            Log.Error($"Timed action started by a user that doesn't exist ({user}), from {callerFile}:{callerLine}.");
            return false;
        }

        var ev = new VgCallbackDoAfterEvent
        {
            Key = key ?? $"{System.IO.Path.GetFileName(callerFile)}:{callerLine}",
            Done = done,
            Cancelled = cancelled,
        };

        var args = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(seconds), ev, null, target, used)
        {
            Broadcast = true,
            NeedHand = needHand,
            BreakOnMove = breakOnMove,
            BreakOnDamage = breakOnDamage,
        };

        // SS14 marks this obsolete in favour of an attempt event per action, which is what this system is instead of.
#pragma warning disable CS0618
        args.ExtraCheck = check;
#pragma warning restore CS0618
        configure?.Invoke(args);

        if (_doAfter.TryStartDoAfter(args))
            return true;

        // It never started, so nothing will come back to run or drop these.
        ev.Done = null;
        ev.Cancelled = null;
        return false;
    }

    private void OnDoAfter(VgCallbackDoAfterEvent ev)
    {
        // Taken off the event first, so nothing can run a callback twice.
        var done = ev.Done;
        var cancelled = ev.Cancelled;
        ev.Done = null;
        ev.Cancelled = null;
        ev.Handled = true;

        if (ev.DoAfter.Cancelled)
        {
            cancelled?.Invoke();
            return;
        }

        if (done == null)
        {
            // A do-after that came back without its callback: loaded from a saved map, or raised twice.
            Log.Error($"Timed action '{ev.Key}' of {ToPrettyString(ev.DoAfter.Args.User)} finished with nothing to run.");
            return;
        }

        done();
    }
}
