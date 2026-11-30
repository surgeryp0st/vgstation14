using Content.Server.Chat.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Popups;
using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13's water on a Grey (reagents_basic.dm, ACID4WATER): a splash burns them unless something covers their face,
///     and a big one (30 units or more) can scald the head. vg13 also disfigures the face, which isn't ported.
/// </summary>
public sealed partial class VgGreyWaterSplashSystem : EntityEffectSystem<VgBodyComponent, VgGreyWaterSplash>
{
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly VgPopupSystem _popup = default!;
    [Dependency] private readonly ChatSystem _chat = default!;

    protected override void Effect(Entity<VgBodyComponent> entity, ref EntityEffectEvent<VgGreyWaterSplash> args)
    {
        var target = entity.Owner;
        var volume = args.Scale; // the touching reagent's quantity

        // vg13 check_body_part_coverage(EYES|MOUTH); anything on the face counts.
        if (_inventory.TryGetSlotEntity(target, "eyes", out _) || _inventory.TryGetSlotEntity(target, "mask", out _)
            || _inventory.TryGetSlotEntity(target, "head", out _))
        {
            _popup.Self(target, Loc.GetString("vg-grey-water-protected"), null);
            return;
        }

        if (_random.Prob(0.15f) && volume >= 30)
        {
            var scald = new DamageSpecifier();
            scald.DamageDict["Burn"] = 25;
            _damageable.TryChangeDamage(target, scald.WithVgZone("head"), true);
            _chat.TryEmoteWithChat(target, "Scream", ignoreActionBlocker: true);
        }
        else
        {
            var burn = new DamageSpecifier();
            burn.DamageDict["Burn"] = MathF.Min(15, volume * 2);
            _damageable.TryChangeDamage(target, burn, true);
        }
    }
}

/// <summary>
///     vg13's water on a Grey (touch only; the Reactive entry sets the method). See <see cref="VgGreyWaterSplashSystem"/>.
/// </summary>
public sealed partial class VgGreyWaterSplash : EntityEffectBase<VgGreyWaterSplash>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}
