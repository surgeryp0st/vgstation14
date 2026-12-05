using Content.Shared.Interaction;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/weapon/kitchen/canopener: clicking a sealed can (vg13 soda cans, canned heat, Dangles; anything
///     SS14 opens by hand) opens it, as pulling its tab would.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgCanOpenerComponent : Component;

public sealed class VgCanOpenerSystem : EntitySystem
{
    [Dependency] private OpenableSystem _openable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCanOpenerComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<VgCanOpenerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            !TryComp<OpenableComponent>(target, out var openable) || !_openable.IsClosed(target, null, openable))
        {
            return;
        }

        args.Handled = _openable.TryOpen(target, openable, args.User);
    }
}
