using Content.Server._VG.Cleaning;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 glass containers splashing the floor they're clicked on (transfer() with splashable_units, splash_sub()).
/// </summary>
public sealed class VgSplashSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private VgFloorSystem _floor = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier Slosh = new SoundPathSpecifier("/Audio/_VG/Effects/slosh.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSplashComponent, AfterInteractEvent>(OnAfterInteract, after: [typeof(SolutionTransferSystem)]);
    }

    private void OnAfterInteract(Entity<VgSplashComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target != null || _openable.IsClosed(ent, args.User))
            return;

        if (!_solutions.TryGetDrainableSolution(ent.Owner, out var soln, out var solution))
            return;

        args.Handled = true;
        var user = args.User;
        if (solution.Volume <= 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-splash-nothing"), null);
            return;
        }

        var amount = ent.Comp.Controlled && TryComp<SolutionTransferComponent>(ent, out var transfer)
            ? transfer.TransferAmount
            : solution.Volume;
        // Nowhere to splash (space): it stays in the container.
        if (!_floor.TryFloor(args.ClickLocation, out var floor))
            return;

        var split = _solutions.SplitSolution(soln.Value, amount);
        var volume = split.Volume;
        _puddle.TrySpillAt(floor.Value, split, out _, sound: false);

        _vgPopup.Visible(user, Loc.GetString("vg-splash-floor-others", ("user", user)),
            Loc.GetString("vg-splash-floor-self"), null);
        if (volume >= 10)
            _audio.PlayPvs(Slosh, args.ClickLocation, AudioParams.Default.WithVolume(-6));
    }
}
