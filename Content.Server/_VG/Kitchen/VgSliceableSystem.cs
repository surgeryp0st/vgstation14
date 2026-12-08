using Content.Server.Popups;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Placeable;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 food slicing (snacks attackby + slice_act): a blade (vg13 SHARP_BLADE, CHOPWOOD or SERRATED_BLADE) cuts food
///     lying on a table or tray into its slices, which share the whole thing's reagents. Below a kitchen knife's
///     sharpness (1.2) the cut is inaccurate and a slice is lost, with its share of the reagents.
/// </summary>
public sealed class VgSliceableSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>vg13 cuts without a sound; this is SS14's.</summary>
    private static readonly SoundSpecifier ChopSound = new SoundPathSpecifier("/Audio/Items/Culinary/chop.ogg");

    /// <summary>How far from where the whole thing lay its slices land, in tiles.</summary>
    private const float SpreadRadius = 0.22f;

    public const float AccurateSharpness = 1.2f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSliceableComponent, InteractUsingEvent>(OnInteractUsing);
    }

    /// <summary>
    ///     vg13 sharpness of an item, or null if it isn't a blade.
    /// </summary>
    public float? BladeSharpness(EntityUid item)
    {
        if (TryComp<VgSharpComponent>(item, out var sharp))
            return sharp.Sharpness;

        var damage = CompOrNull<MeleeWeaponComponent>(item)?.Damage;
        if (damage is { VgEdge: true, VgSharpness: > 0 })
            return damage.VgSharpness;

        return null;
    }

    private void OnInteractUsing(Entity<VgSliceableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || BladeSharpness(args.Used) is not { } sharpness)
            return;

        args.Handled = true;
        if (!OnTableOrTray(ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-food-slice-no-surface", ("food", ent.Owner)), ent, args.User);
            return;
        }

        Slice(ent, args.User, args.Used, sharpness);
    }

    private bool OnTableOrTray(EntityUid food)
    {
        var xform = Transform(food);
        if (xform.GridUid == null || xform.ParentUid != xform.GridUid)
            return false;

        foreach (var other in _lookup.GetEntitiesInRange(xform.Coordinates, 0.3f, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (other != food && (HasComp<PlaceableSurfaceComponent>(other) || HasComp<VgServingTrayComponent>(other)))
                return true;
        }

        return false;
    }

    public void Slice(Entity<VgSliceableComponent> ent, EntityUid user, EntityUid tool, float sharpness)
    {
        var count = ent.Comp.Count;
        var lost = 0;
        if (sharpness >= AccurateSharpness)
        {
            _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-food-slice-others", ("user", user), ("food", ent.Owner)),
                VgChatFormat.Wrap("vg-food-slice-self", ("food", ent.Owner)), null);
        }
        else
        {
            _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-food-slice-bad-others", ("user", user), ("food", ent.Owner), ("tool", tool)),
                VgChatFormat.Wrap("vg-food-slice-bad-self", ("food", ent.Owner), ("tool", tool)), null);
            // vg13 rand(1, min(1, round(slices_num / 2))): one slice, or none or one of a single slice.
            lost = count >= 2 ? 1 : _random.Next(0, 2);
        }

        _solutions.TryGetSolution(ent.Owner, "food", out var wholeSoln, out var whole);
        var perSlice = whole != null && count > 0 ? whole.Volume / count : 0;
        var coords = Transform(ent).Coordinates;
        _audio.PlayPvs(ChopSound, coords, AudioParams.Default.WithVariation(0.1f));

        // vg13 leaves them all on one spot, where they look like a single slice; these lie in a ring around it.
        var made = count - lost;
        var start = _random.NextAngle();
        for (var i = 0; i < made; i++)
        {
            var slice = Spawn(ent.Comp.Slice, coords);
            if (made > 1)
            {
                var offset = (start + Angle.FromDegrees(360.0 * i / made)).ToVec() * SpreadRadius;
                _transform.SetLocalPosition(slice, Transform(slice).LocalPosition + offset);
            }

            if (whole == null || wholeSoln == null || perSlice <= 0)
                continue;

            var portion = _solutions.SplitSolution(wholeSoln.Value, perSlice);
            if (_solutions.TryGetSolution(slice, "food", out var sliceSoln, out _))
                _solutions.TryAddSolution(sliceSoln.Value, portion);
        }

        QueueDel(ent);
    }
}
