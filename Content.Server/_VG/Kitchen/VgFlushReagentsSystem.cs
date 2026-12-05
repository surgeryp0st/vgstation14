using Content.Server.Popups;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/cooking/verb/flush_reagents ("Remove ingredients"): emptying a machine that cooks in
///     reagents (the deep fryer's oil, the grill's and the still's reagents) takes a tenth of a second a unit, and not
///     while it's cooking.
/// </summary>
public sealed class VgFlushReagentsSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDeepFryerComponent, GetVerbsEvent<Verb>>(OnFryerVerbs);
        SubscribeLocalEvent<VgCookingMachineComponent, GetVerbsEvent<Verb>>(OnMachineVerbs);
        SubscribeLocalEvent<VgDeepFryerComponent, VgFlushReagentsDoAfterEvent>(OnFryerFlush);
        SubscribeLocalEvent<VgCookingMachineComponent, VgFlushReagentsDoAfterEvent>(OnMachineFlush);
    }

    private void OnFryerVerbs(Entity<VgDeepFryerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddVerb(ent, ref args, ent.Comp.Solution, ent.Comp.CookEnd != null);
    }

    private void OnMachineVerbs(Entity<VgCookingMachineComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (ent.Comp.Solution is { } solution)
            AddVerb(ent, ref args, solution, ent.Comp.Active);
    }

    private void OnFryerFlush(Entity<VgDeepFryerComponent> ent, ref VgFlushReagentsDoAfterEvent args)
    {
        Flush(ent, ent.Comp.Solution, ent.Comp.CookEnd != null, ref args);
    }

    private void OnMachineFlush(Entity<VgCookingMachineComponent> ent, ref VgFlushReagentsDoAfterEvent args)
    {
        if (ent.Comp.Solution is { } solution)
            Flush(ent, solution, ent.Comp.Active, ref args);
    }

    private void AddVerb(EntityUid uid, ref GetVerbsEvent<Verb> args, string solution, bool busy)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-flush-reagents-verb"),
            Category = VerbCategory.Eject,
            Act = () => StartFlush(uid, user, solution, busy),
        });
    }

    public void StartFlush(EntityUid uid, EntityUid user, string solution, bool busy)
    {
        if (busy)
        {
            _popup.PopupEntity(Loc.GetString("vg-flush-reagents-busy", ("machine", uid)), uid, user);
            return;
        }

        if (!_solutions.TryGetSolution(uid, solution, out _, out var soln))
            return;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(soln.Volume.Float() / 10f),
            new VgFlushReagentsDoAfterEvent(), uid, uid)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void Flush(EntityUid uid, string solution, bool busy, ref VgFlushReagentsDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || busy || !_solutions.TryGetSolution(uid, solution, out var soln, out _))
            return;
        args.Handled = true;
        _solutions.RemoveAllSolution(soln.Value);
        _popup.PopupEntity(Loc.GetString("vg-flush-reagents-done", ("machine", uid)), uid, args.User);
    }
}
