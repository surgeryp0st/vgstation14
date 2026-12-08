using Content.Server._VG.Chemistry;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Smoking;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Melee.EnergySword;
using Robust.Shared.Random;

namespace Content.Server._VG.Smoking;

/// <summary>
///     vg13 /obj/item/clothing/mask/cigarette attackby() and light(): what lights a cigarette, cigar or blunt, with
///     vg13's line for each, and what keeps it from lighting (wet) or blows it up (plasma, welding fuel).
/// </summary>
public sealed partial class VgLighterSystem
{
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SmokingSystem _smoking = default!;
    [Dependency] private VgReagentExplosionSystem _reagentExplosion = default!;

    private void InitializeSmokables()
    {
        SubscribeLocalEvent<VgSmokeTimeComponent, InteractUsingEvent>(OnSmokableInteractUsing, before: InteractUsingBefore);
        SubscribeLocalEvent<InventoryComponent, InteractUsingEvent>(OnMobInteractUsing, before: InteractUsingBefore);
    }

    private void OnSmokableInteractUsing(Entity<VgSmokeTimeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<SmokableComponent>(ent, out var smokable) || !IsHot(args.Used))
            return;

        args.Handled = true;
        if (smokable.State == SmokableState.Lit)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-smoke-already-lit", ("item", ent.Owner)), null);
            return;
        }

        if (smokable.State == SmokableState.Unlit)
            LightWith((ent, smokable), args.User, args.Used);
    }

    /// <summary>vg13 attack() of lighters, matches, cigarettes and packets, which come before surgery's.</summary>
    private void OnMobInteractUsing(Entity<InventoryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<VgLighterComponent>(args.Used) || HasComp<VgMatchComponent>(args.Used))
            args.Handled = TryLightMouth(args.Used, args.User, ent);
        else
            args.Handled = TryCigaretteOnMob(args.Used, args.User, ent);
    }

    /// <summary>vg13 attackby(): the line for what lit it.</summary>
    private void LightWith(Entity<SmokableComponent> cig, EntityUid user, EntityUid tool)
    {
        var args = new (string, object)[] { ("user", user), ("item", cig.Owner), ("tool", tool) };
        string message;
        if (TryComp<VgLighterComponent>(tool, out var lighter))
        {
            if (lighter.Zippo && VgMutations.Has(EntityManager, user, VgMutations.Clumsy) && _random.Prob(0.5f))
            {
                // "...as well as themselves": half a fire stack and on fire.
                if (Light(cig, user, Loc.GetString("vg-smoke-light-zippo-clumsy", args)))
                {
                    _flammable.AdjustFireStacks(user, 0.5f, ignite: true);
                    _audio.PlayPvs("/Audio/_VG/Effects/bamf.ogg", user);
                }
                return;
            }
            message = lighter.Zippo ? "vg-smoke-light-zippo" : "vg-smoke-light-lighter";
        }
        else if (TryComp<WelderComponent>(tool, out var welder) && welder.Enabled)
            message = "vg-smoke-light-welder";
        else if (HasComp<EnergySwordComponent>(tool))
            message = "vg-smoke-light-esword";
        else
            message = "vg-smoke-light-generic";

        Light(cig, user, Loc.GetString(message, args));
    }

    /// <summary>
    ///     vg13 /cigarette/light(): a wet one won't light, plasma (amount / 2.5) or welding fuel (amount / 5) in it
    ///     explodes, and otherwise it lights with the flavour text for everyone around.
    /// </summary>
    public bool Light(Entity<SmokableComponent> cig, EntityUid user, string flavour)
    {
        // vg13 /pipe/light() skips the wet and explosive checks.
        var pipe = TryComp<VgSmokeTimeComponent>(cig, out var time) && time.Pipe;
        if (!pipe && _solutions.TryGetSolution(cig.Owner, cig.Comp.Solution, out _, out var solution))
        {
            if (solution.GetTotalPrototypeQuantity("Water") > 0)
            {
                _vgPopup.Self(user, Loc.GetString("vg-smoke-wet", ("item", cig.Owner)), null);
                return false;
            }

            var plasma = solution.GetTotalPrototypeQuantity("Plasma");
            var fuel = solution.GetTotalPrototypeQuantity("WeldingFuel");
            if (plasma > 0 || fuel > 0)
            {
                var amount = plasma > 0 ? MathF.Round(plasma.Float() / 2.5f) : MathF.Round(fuel.Float() / 5f);
                _reagentExplosion.Explode(cig.Owner, amount);
                QueueDel(cig);
                return false;
            }
        }

        _smoking.SetSmokableState(cig, SmokableState.Lit, cig.Comp);
        _vgPopup.Visible(user, flavour, flavour, null);
        return true;
    }

    /// <summary>
    ///     vg13 /lighter/attack() and /match/attack(): a lit one used on a mouth (the mouth zone selected) with an unlit
    ///     cigarette in it lights the cigarette: through attackby() for your own, held out for someone else's.
    /// </summary>
    private bool TryLightMouth(EntityUid tool, EntityUid user, EntityUid target)
    {
        if (!IsHot(tool) || !TryComp<VgIntentComponent>(user, out var intent) || intent.Zone != VgLimbs.Mouth
            || !_inventory.TryGetSlotEntity(target, "mask", out var mask)
            || !HasComp<VgSmokeTimeComponent>(mask) || !TryComp<SmokableComponent>(mask, out var smokable)
            || smokable.State != SmokableState.Unlit)
            return false;

        var cig = (mask.Value, smokable);
        if (target == user)
        {
            LightWith(cig, user, tool);
            return true;
        }

        var message = TryComp<VgLighterComponent>(tool, out var lighter)
            ? lighter.Zippo ? "vg-smoke-light-for-zippo" : "vg-smoke-light-for-lighter"
            : HasComp<VgMatchComponent>(tool) ? "vg-smoke-light-for-match" : "vg-smoke-light-for-cig";
        Light(cig, user, Loc.GetString(message, ("user", user), ("target", target), ("item", mask.Value), ("tool", tool)));
        return true;
    }
}
