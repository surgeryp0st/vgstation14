using System.Linq;
using Content.Shared._VG.Movement;
using Content.Shared.Camera;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 symptoms that dress the infected (clown, Elvis, horse, anime) and other helpers for stage 3 and 4 effects.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;

    private void InitializeWear()
    {
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgSteppedEvent>(OnStepped);
    }

    /// <summary>
    ///     vg13 <c>u_equip(old); equip_to_slot(new)</c>: puts a new <paramref name="proto"/> in the slot, dropping
    ///     what was there, unless what's there already is one of <paramref name="keep"/> (or <paramref name="proto"/>).
    ///     <paramref name="glue"/> makes it unremovable (vg13 canremove = 0). Returns what's worn there now.
    /// </summary>
    public EntityUid? ForceWear(EntityUid mob, string slot, EntProtoId proto, bool glue, params string[] keep)
    {
        if (_inventory.TryGetSlotEntity(mob, slot, out var worn) && (IsA(worn.Value, keep) || IsA(worn.Value, new[] { proto.Id })))
        {
            if (glue)
                Glue(worn.Value);
            return worn;
        }

        if (worn != null)
        {
            RemComp<UnremoveableComponent>(worn.Value);
            _inventory.TryUnequip(mob, slot, silent: true, force: true);
        }

        var item = Spawn(proto, Transform(mob).Coordinates);
        if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
        {
            Del(item);
            return null;
        }

        if (glue)
            Glue(item);
        return item;
    }

    private void Glue(EntityUid item)
    {
        EnsureComp<UnremoveableComponent>(item).DeleteOnDrop = false;
    }

    /// <summary>
    ///     vg13 <c>canremove = 1</c> on what's in the slot, if it's one of <paramref name="kinds"/>. Returns it.
    /// </summary>
    public EntityUid? Unglue(EntityUid mob, string slot, params string[] kinds)
    {
        if (!_inventory.TryGetSlotEntity(mob, slot, out var worn) || !IsA(worn.Value, kinds))
            return null;

        RemComp<UnremoveableComponent>(worn.Value);
        return worn;
    }

    /// <summary>
    ///     vg13 put_in_hands(): in a free hand, or on the floor.
    /// </summary>
    public void GiveItem(EntityUid mob, EntProtoId proto)
    {
        var item = Spawn(proto, Transform(mob).Coordinates);
        _hands.PickupOrDrop(mob, item, animate: false);
    }

    /// <summary>
    ///     vg13 shake_camera(mob, duration): random jolts every tick (0.1 s) for <paramref name="ticks"/>.
    /// </summary>
    public void ShakeCamera(EntityUid mob, int ticks, float strength = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            After(TimeSpan.FromSeconds(0.1 * i), mob, () => _recoil.KickCamera(mob, _random.NextVector2(0.25f * strength)));
        }
    }

    /// <summary>
    ///     vg13 visible_message() with locale keys and extra arguments (the mob is <c>$mob</c>).
    /// </summary>
    public void VisibleWith(EntityUid uid, string others, string? self, params (string, object)[] args)
    {
        var all = new (string, object)[args.Length + 1];
        all[0] = ("mob", uid);
        args.CopyTo(all, 1);
        _vgPopup.Visible(uid, Loc.GetString(others, all), self == null ? null : Loc.GetString(self, all), null);
    }

    /// <summary>
    ///     vg13 adjacent_atoms(): visible things on the tiles around the mob (not the mob itself).
    /// </summary>
    public List<EntityUid> Adjacent(EntityUid mob)
    {
        var found = new HashSet<EntityUid>();
        _lookup.GetEntitiesInRange(Transform(mob).Coordinates, 1.4f, found, LookupFlags.Uncontained);
        found.Remove(mob);
        return found.Where(e => HasComp<Robust.Shared.Physics.Components.PhysicsComponent>(e) && !HasComp<Robust.Shared.Map.Components.MapGridComponent>(e)).ToList();
    }

    /// <summary>
    ///     vg13 face_atom(): turns the mob towards the target (server side, as all movement is).
    /// </summary>
    public void Face(EntityUid mob, EntityUid target)
    {
        var delta = _transformSystem.GetWorldPosition(target) - _transformSystem.GetWorldPosition(mob);
        if (delta.LengthSquared() > 0.01f)
            _transformSystem.SetWorldRotation(mob, delta.ToWorldAngle());
    }

    /// <summary>
    ///     vg13 emote("me", 1, text) with text already localised.
    /// </summary>
    public void EmoteText(EntityUid uid, string text)
    {
        _chat.VgEmoteLine(uid, text);
    }

    /// <summary>
    ///     A puddle of plain reagent under the mob (vg13 turf wet(), splatters), carrying no disease.
    /// </summary>
    public void Spill(EntityUid mob, string reagent, float amount)
    {
        _puddle.TrySpillAt(mob, new Solution(reagent, FixedPoint2.New(amount)), out _, sound: false);
    }

    /// <summary>
    ///     vg13 slippy clown shoes: each step may lube the floor (TURF_WET_LUBE).
    /// </summary>
    private void OnStepped(Entity<VgDiseaseCarrierComponent> ent, ref VgSteppedEvent args)
    {
        if (!_inventory.TryGetSlotEntity(ent, "shoes", out var shoes) ||
            !TryComp<VgLubeShoesComponent>(shoes, out var lube) ||
            !_random.Prob(Math.Clamp(lube.Chance / 100f, 0f, 1f)))
        {
            return;
        }

        Spill(ent, "SpaceLube", 5);
    }
}
