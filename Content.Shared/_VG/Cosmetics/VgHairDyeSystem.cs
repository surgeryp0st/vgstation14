using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Cosmetics;

/// <summary>vg13 hair dye. See <see cref="VgHairDyeComponent"/>. The colouring itself is server-side.</summary>
public sealed class VgHairDyeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgHairDyeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgHairDyeComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgHairDyeComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgHairDyeComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgHairDyeComponent, VgHairDyeDoAfterEvent>(OnDoAfter);
    }

    /// <summary>vg13 New(): a random colour.</summary>
    private void OnMapInit(Entity<VgHairDyeComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer)
            return;
        ent.Comp.Color = new Color((byte) _random.Next(256), (byte) _random.Next(256), (byte) _random.Next(256));
        Dirty(ent);
    }

    private void OnVgUiData(Entity<VgHairDyeComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = new { Color = ent.Comp.Color.ToHexNoAlpha() };
    }

    /// <summary>vg13 attack_self(): the colour picked in the dial.</summary>
    private void OnVgUiAction(Entity<VgHairDyeComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action != "color" || !args.TryGetString("value", out var hex) || !Color.TryFromHex(hex, out var color))
            return;
        ent.Comp.Color = color.WithAlpha(1f);
        Dirty(ent);
    }

    private void OnAfterInteract(Entity<VgHairDyeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<VisualBodyComponent>(target))
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return; // vg13 does this all on the server, as the port's other item-on-mob attacks
        TryDye(ent, args.User, target);
    }

    /// <summary>vg13 hair_dye attack().</summary>
    public bool TryDye(Entity<VgHairDyeComponent> ent, EntityUid user, EntityUid target)
    {
        var facial = TryComp<VgIntentComponent>(user, out var intent) && intent.Zone == VgLimbs.Mouth;
        var self = user == target;
        var whose = self ? Loc.GetString("vg-hair-dye-your") : Loc.GetString("vg-hair-dye-their", ("target", target));
        var area = Loc.GetString(facial ? "vg-hair-dye-facial-hair" : "vg-hair-dye-hair");

        if (Covering(target, facial ? VgBodyParts.Mouth : VgBodyParts.Head) is { } cover)
        {
            _vgPopup.Self(user, Loc.GetString("vg-hair-dye-covered", ("whose", whose), ("area", area), ("cover", cover)), null);
            return false;
        }
        if (Hair(target, facial) == null)
        {
            _vgPopup.Self(user, Loc.GetString(facial ? "vg-hair-dye-no-facial-hair" : "vg-hair-dye-no-hair",
                ("self", self ? "yes" : "no"), ("target", target)), null);
            return false;
        }

        if (self)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-hair-dye-self-others", ("user", user), ("area", area), ("dye", ent.Owner)),
                Loc.GetString("vg-hair-dye-self-self", ("area", area), ("dye", ent.Owner)), null, PopupType.Small);
            ColorHair(target, facial, ent.Comp.Color);
            return true;
        }

        _vgPopup.Visible(user, Loc.GetString("vg-hair-dye-begin-others", ("user", user), ("target", target), ("area", area), ("dye", ent.Owner)),
            Loc.GetString("vg-hair-dye-begin-self", ("target", target), ("area", area), ("dye", ent.Owner)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgHairDyeDoAfterEvent { Facial = facial },
            ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        return true;
    }

    private void OnDoAfter(Entity<VgHairDyeComponent> ent, ref VgHairDyeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !_net.IsServer)
            return;
        args.Handled = true;
        var area = Loc.GetString(args.Facial ? "vg-hair-dye-facial-hair" : "vg-hair-dye-hair");
        _vgPopup.Visible(args.User, Loc.GetString("vg-hair-dye-done-others", ("user", args.User), ("target", target), ("area", area), ("dye", ent.Owner)),
            Loc.GetString("vg-hair-dye-done-self", ("target", target), ("area", area), ("dye", ent.Owner)), null, PopupType.Small);
        ColorHair(target, args.Facial, ent.Comp.Color);
    }

    /// <summary>vg13 get_body_part_coverage(): the first worn item covering that part.</summary>
    private EntityUid? Covering(EntityUid target, VgBodyParts part)
    {
        if (!_inventory.TryGetContainerSlotEnumerator(target, out var slots))
            return null;
        while (slots.NextItem(out var item))
        {
            if (_clothing.Get(item) is { } clothing && (clothing.CoverageFlags & part) != 0)
                return item;
        }
        return null;
    }

    /// <summary>The target's hair (or facial hair) markings, by organ, or null if they have none.</summary>
    private Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>? Hair(EntityUid target, bool facial)
    {
        if (!_visualBody.TryGatherMarkingsData(target, null, out _, out _, out var applied))
            return null;
        var layer = facial ? HumanoidVisualLayers.FacialHair : HumanoidVisualLayers.Hair;
        foreach (var layers in applied.Values)
        {
            if (layers.TryGetValue(layer, out var markings) && markings.Count > 0)
                return applied;
        }
        return null;
    }

    /// <summary>vg13 color_hair().</summary>
    private void ColorHair(EntityUid target, bool facial, Color color)
    {
        if (Hair(target, facial) is not { } applied)
            return;
        var layer = facial ? HumanoidVisualLayers.FacialHair : HumanoidVisualLayers.Hair;
        var recoloured = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in applied)
        {
            var copy = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            foreach (var (l, markings) in layers)
            {
                copy[l] = l == layer ? markings.ConvertAll(m => m.WithColor(color)) : new List<Marking>(markings);
            }
            recoloured[organ] = copy;
        }
        _visualBody.ApplyMarkings(target, recoloured);
    }
}
