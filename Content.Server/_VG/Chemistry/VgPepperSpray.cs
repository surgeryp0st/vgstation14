using Content.Server._VG.Body;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.EntityEffects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 condensedcapsaicin reaction_mob(): pepper spray in an unprotected face. Something over the mouth and eyes
///     stops it; over one of them only, it does less.
/// </summary>
public sealed partial class VgPepperSpraySystem : EntityEffectSystem<VgBodyComponent, VgPepperSpray>
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgBodySystem _body = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    protected override void Effect(Entity<VgBodyComponent> entity, ref EntityEffectEvent<VgPepperSpray> args)
    {
        var target = entity.Owner;
        var mouth = Covering(target, VgBodyParts.Mouth);
        var eyes = Covering(target, VgBodyParts.Eyes);

        if (eyes != null && mouth != null)
        {
            var cover = mouth == eyes
                ? Loc.GetString("vg-pepper-spray-protects-one", ("item", mouth))
                : Loc.GetString("vg-pepper-spray-protects-both", ("mouth", mouth), ("eyes", eyes));
            _popup.Self(target, cover, null);
            return;
        }

        if (mouth != null)
        {
            _popup.Self(target, Loc.GetString("vg-pepper-spray-protects-mouth", ("item", mouth)), null);
            Blind(target, 15);
            return;
        }

        _body.AudibleScream(target);
        if (eyes != null)
        {
            _popup.Self(target, Loc.GetString("vg-pepper-spray-protects-eyes", ("item", eyes)), null);
            _status.Blur(target, 5);
            return;
        }

        _popup.Self(target, Loc.GetString("vg-pepper-spray-eyes"), null);
        Blind(target, 20, 25);
    }

    private void Blind(EntityUid target, float ticks, float? blur = null)
    {
        _status.Blur(target, blur ?? ticks);
        _status.Blind(target, ticks);
        _status.Paralyse(target, 1);
        _hands.TryDrop(target, checkActionBlocker: false);
    }

    private EntityUid? Covering(EntityUid target, VgBodyParts part)
    {
        foreach (var slot in new[] { "mask", "head", "eyes" })
        {
            if (_inventory.TryGetSlotEntity(target, slot, out var item) &&
                _clothing.Get(item.Value) is { } clothing &&
                (clothing.CoverageFlags & part) != 0)
            {
                return item;
            }
        }

        return null;
    }
}
