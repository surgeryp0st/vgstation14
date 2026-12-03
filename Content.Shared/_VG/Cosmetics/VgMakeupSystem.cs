using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared._VG.Cosmetics;

/// <summary>
///     vg13 makeup (cosmetics.dm): lipstick, eyeshadow and face paint, wiped off with paper. See
///     <see cref="VgMakeupComponent"/> and <see cref="VgCosmeticComponent"/>. The work is server-side, as the port's
///     other item-on-mob attacks.
/// </summary>
public sealed class VgMakeupSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;

    /// <summary>vg13 facepaint_spray pattern_list: the dial's names and the face_style each gives.</summary>
    public static readonly (string Name, string Style)[] FacePaintPatterns =
    {
        ("Deathly Pallor", "pallor"),
        ("Zombie Fever", "zombie"),
        ("Martian Menace", "alien"),
        ("Impish Visage", "devil"),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCosmeticComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCosmeticComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgCosmeticComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgCosmeticComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgCosmeticComponent, VgCosmeticDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<PaperComponent, AfterInteractEvent>(OnPaperAfterInteract);
        SubscribeLocalEvent<PaperComponent, VgMakeupWipeDoAfterEvent>(OnWipeDoAfter);
    }

    /// <summary>vg13 lipstick/random and eyeshadow/random New(): a random colour, named after it.</summary>
    private void OnMapInit(Entity<VgCosmeticComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.RandomColours is not { Count: > 0 } colours)
            return;
        ent.Comp.Colour = _random.Pick(colours);
        Dirty(ent);
        _meta.SetEntityName(ent, Loc.GetString(ent.Comp.Kind == VgCosmeticKind.Lipstick ? "vg-lipstick-name" : "vg-eyeshadow-name",
            ("colour", ent.Comp.Colour)));
    }

    /// <summary>vg13 attack_self(): twisting a lipstick open or closed, or turning the face paint's dial.</summary>
    private void OnUseInHand(Entity<VgCosmeticComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        switch (ent.Comp.Kind)
        {
            case VgCosmeticKind.Lipstick:
                args.Handled = true;
                _popup.Self(args.User, Loc.GetString(ent.Comp.Open ? "vg-lipstick-twist-closed" : "vg-lipstick-twist-open",
                    ("lipstick", ent.Owner)), args.User, PopupType.Small);
                ent.Comp.Open = !ent.Comp.Open;
                Dirty(ent);
                break;
            case VgCosmeticKind.FacePaint:
                args.Handled = true;
                ent.Comp.Pattern = (ent.Comp.Pattern + 1) % FacePaintPatterns.Length;
                Dirty(ent);
                _popup.Self(args.User, Loc.GetString("vg-face-paint-mode", ("mode", FacePaintPatterns[ent.Comp.Pattern].Name)),
                    args.User, PopupType.Small);
                break;
        }
    }

    private void OnExamined(Entity<VgCosmeticComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Kind == VgCosmeticKind.FacePaint)
            args.PushMarkup(Loc.GetString("vg-face-paint-examine", ("mode", FacePaintPatterns[ent.Comp.Pattern].Name)));
    }

    private void OnAfterInteract(Entity<VgCosmeticComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || target == ent.Owner)
            return;
        // vg13: a closed lipstick does nothing at all.
        if (ent.Comp.Kind == VgCosmeticKind.Lipstick && !ent.Comp.Open)
            return;
        if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(target))
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return;
        TryApply(ent, args.User, target);
    }

    private string Style(VgCosmeticComponent comp)
    {
        return comp.Kind == VgCosmeticKind.FacePaint ? FacePaintPatterns[comp.Pattern].Style : comp.Colour;
    }

    private static string? Current(VgMakeupComponent? makeup, VgCosmeticKind kind)
    {
        return kind switch
        {
            VgCosmeticKind.Lipstick => makeup?.Lips,
            VgCosmeticKind.Eyeshadow => makeup?.Eyes,
            _ => makeup?.Face,
        };
    }

    private bool HasLips(EntityUid uid)
    {
        return _species.Get(uid)?.Lips == true;
    }

    /// <summary>vg13 lipstick, eyeshadow and facepaint_spray attack().</summary>
    public bool TryApply(Entity<VgCosmeticComponent> ent, EntityUid user, EntityUid target)
    {
        var kind = ent.Comp.Kind;
        if (!HasComp<VgBodyComponent>(target))
        {
            _popup.Self(user, Loc.GetString(kind == VgCosmeticKind.Lipstick ? "vg-lipstick-stupid" : "vg-makeup-no-eyes"), null,
                PopupType.Small);
            return false;
        }

        TryComp<VgMakeupComponent>(target, out var makeup);
        if (Current(makeup, kind) != null)
        {
            _popup.Self(user, Loc.GetString(kind switch
            {
                VgCosmeticKind.Lipstick => "vg-lipstick-wipe-first",
                VgCosmeticKind.Eyeshadow => "vg-eyeshadow-wipe-first",
                _ => "vg-face-paint-wipe-first",
            }), null, PopupType.Small);
            return false;
        }

        if (kind == VgCosmeticKind.Lipstick)
        {
            if (_species.Get(target)?.NoMouth == true)
            {
                _popup.Self(user, Loc.GetString("vg-lipstick-no-mouth"), null);
                return false;
            }
            if (Covered(target, VgBodyParts.Mouth))
            {
                _popup.Self(user, Loc.GetString("vg-lipstick-covered"), null);
                return false;
            }
        }

        if (user == target)
        {
            var key = kind switch
            {
                VgCosmeticKind.Lipstick => HasLips(target) ? "vg-lipstick-self" : "vg-lipstick-self-lipless",
                VgCosmeticKind.Eyeshadow => "vg-eyeshadow-self",
                _ => "vg-face-paint-self",
            };
            _popup.Visible(user, Loc.GetString(key + "-others", ("user", user), ("item", ent.Owner)),
                Loc.GetString(key + "-self", ("item", ent.Owner)), null, PopupType.Small);
            Apply(target, kind, Style(ent.Comp));
            return true;
        }

        var begin = kind switch
        {
            VgCosmeticKind.Lipstick => "vg-lipstick-begin",
            VgCosmeticKind.Eyeshadow => "vg-eyeshadow-begin",
            _ => "vg-face-paint-begin",
        };
        _popup.Visible(user, Loc.GetString(begin + "-others", ("user", user), ("target", target), ("item", ent.Owner)),
            Loc.GetString("vg-makeup-begin-self", ("item", ent.Owner)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgCosmeticDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        return true;
    }

    private void OnDoAfter(Entity<VgCosmeticComponent> ent, ref VgCosmeticDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !_net.IsServer)
            return;
        args.Handled = true;
        var user = args.User;
        var key = ent.Comp.Kind switch
        {
            VgCosmeticKind.Lipstick => HasLips(target) ? "vg-lipstick-done" : "vg-lipstick-done-lipless",
            // vg13's face paint says it does the eyes when it's done.
            _ => "vg-eyeshadow-done",
        };
        _popup.Visible(user, Loc.GetString(key + "-others", ("user", user), ("target", target), ("item", ent.Owner)),
            Loc.GetString(key + "-self", ("target", target), ("item", ent.Owner)), null, PopupType.Small);
        Apply(target, ent.Comp.Kind, Style(ent.Comp));
    }

    private void Apply(EntityUid target, VgCosmeticKind kind, string? style)
    {
        var makeup = EnsureComp<VgMakeupComponent>(target);
        switch (kind)
        {
            case VgCosmeticKind.Lipstick:
                makeup.Lips = style;
                break;
            case VgCosmeticKind.Eyeshadow:
                makeup.Eyes = style;
                break;
            default:
                makeup.Face = style;
                break;
        }
        Dirty(target, makeup);
    }

    /// <summary>vg13 check_body_part_coverage().</summary>
    private bool Covered(EntityUid target, VgBodyParts part)
    {
        if (!_inventory.TryGetContainerSlotEnumerator(target, out var slots))
            return false;
        while (slots.NextItem(out var item))
        {
            if (_clothing.Get(item) is { } clothing && (clothing.CoverageFlags & part) != 0)
                return true;
        }
        return false;
    }

    /// <summary>vg13 paper attack(): wipes off the face paint (head), eyeshadow (eyes) or lipstick (mouth).</summary>
    private void OnPaperAfterInteract(Entity<PaperComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryComp<VgMakeupComponent>(target, out var makeup)
            || !TryComp<VgIntentComponent>(args.User, out var intent) || !HasComp<VgBodyComponent>(target))
            return;
        var kind = intent.Zone switch
        {
            VgLimbs.Head => VgCosmeticKind.FacePaint,
            VgLimbs.Eyes => VgCosmeticKind.Eyeshadow,
            VgLimbs.Mouth => VgCosmeticKind.Lipstick,
            _ => (VgCosmeticKind?) null,
        };
        if (kind is not { } k || Current(makeup, k) == null)
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return;
        TryWipe(ent, args.User, target, intent.Zone);
    }

    private static string WipeName(string zone)
    {
        return zone switch
        {
            VgLimbs.Head => "face-paint",
            VgLimbs.Eyes => "eyeshadow",
            _ => "lipstick",
        };
    }

    public void TryWipe(EntityUid paper, EntityUid user, EntityUid target, string zone)
    {
        var what = WipeName(zone);
        if (user == target)
        {
            _popup.Self(user, Loc.GetString($"vg-wipe-{what}-self", ("paper", paper)), null, PopupType.Small);
            Wipe(target, zone);
            return;
        }
        _popup.Visible(user, Loc.GetString($"vg-wipe-{what}-begin-others", ("user", user), ("target", target), ("paper", paper)),
            Loc.GetString($"vg-wipe-{what}-begin-self", ("target", target)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(1),
            new VgMakeupWipeDoAfterEvent { Zone = zone }, paper, target, paper)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnWipeDoAfter(Entity<PaperComponent> ent, ref VgMakeupWipeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !_net.IsServer)
            return;
        args.Handled = true;
        var what = WipeName(args.Zone);
        _popup.Visible(args.User, Loc.GetString($"vg-wipe-{what}-done-others", ("user", args.User), ("target", target), ("paper", ent.Owner)),
            Loc.GetString($"vg-wipe-{what}-done-self", ("target", target)), null, PopupType.Small);
        Wipe(target, args.Zone);
    }

    private void Wipe(EntityUid target, string zone)
    {
        if (!TryComp<VgMakeupComponent>(target, out var makeup))
            return;
        switch (zone)
        {
            case VgLimbs.Head:
                makeup.Face = null;
                break;
            case VgLimbs.Eyes:
                makeup.Eyes = null;
                break;
            default:
                makeup.Lips = null;
                break;
        }
        Dirty(target, makeup);
    }
}
