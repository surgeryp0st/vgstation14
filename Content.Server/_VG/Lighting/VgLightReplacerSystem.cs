// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Linq;
using Content.Server._VG.NanoUI;
using Content.Server.Administration.Logs;
using Content.Shared._VG.Lighting;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Database;
using Content.Shared.Emag.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Content.Shared.Tag;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Lighting;

/// <summary>vg13 /obj/item/device/lightreplacer. See <see cref="VgLightReplacerComponent"/>.</summary>
public sealed class VgLightReplacerSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedLightBulbSystem _bulbs = default!;
    [Dependency] private SharedPoweredLightSystem _fixtures = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public const string GlassStack = "Glass";
    public const string CardboardStack = "Cardboard";
    public static readonly ProtoId<TagPrototype> LightBoxTag = "VgLightBox";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLightReplacerComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgLightReplacerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgLightReplacerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgLightReplacerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgLightReplacerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgLightReplacerComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgLightReplacerComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgLightReplacerComponent, VgNanoActionEvent>(OnNanoAction);
    }

    private void OnInit(Entity<VgLightReplacerComponent> ent, ref ComponentInit args)
    {
        _containers.EnsureContainer<ContainerSlot>(ent, VgLightReplacerComponent.SupplySlot);
        _containers.EnsureContainer<ContainerSlot>(ent, VgLightReplacerComponent.WasteSlot);
    }

    /// <summary>vg13 /loaded New(): its boxes, and full of glass and cardboard.</summary>
    private void OnMapInit(Entity<VgLightReplacerComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.StartFull)
        {
            ent.Comp.Glass = ent.Comp.GlassMax;
            ent.Comp.Cardboard = ent.Comp.CardboardMax;
        }
        if (ent.Comp.StartSupply is { } supply)
            _containers.Insert(Spawn(supply), Slot(ent, VgLightReplacerComponent.SupplySlot));
        if (ent.Comp.StartWaste is { } waste)
            _containers.Insert(Spawn(waste), Slot(ent, VgLightReplacerComponent.WasteSlot));
        _appearance.SetData(ent, VgLightReplacerVisuals.Emagged, ent.Comp.Emagged);
    }

    private ContainerSlot Slot(EntityUid uid, string id) => (ContainerSlot) _containers.GetContainer(uid, id);

    private EntityUid? Supply(EntityUid uid) => Slot(uid, VgLightReplacerComponent.SupplySlot).ContainedEntity;

    private EntityUid? Waste(EntityUid uid) => Slot(uid, VgLightReplacerComponent.WasteSlot).ContainedEntity;

    private void OnUseInHand(Entity<VgLightReplacerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 emag_act(): toggles; while emagged, it rigs the lights it puts in.</summary>
    private void OnEmagged(Entity<VgLightReplacerComponent> ent, ref GotEmaggedEvent args)
    {
        if (args.Type != EmagType.Interaction)
            return;
        args.Handled = true;
        args.Repeatable = true;
        ent.Comp.Emagged = !ent.Comp.Emagged;
        _audio.PlayPvs(ent.Comp.EmagSound, ent);
        var name = MetaData(ent).EntityPrototype?.Name ?? Name(ent);
        if (ent.Comp.Emagged)
        {
            _vgPopup.Self(args.UserUid, Loc.GetString("vg-light-replacer-emagged", ("replacer", ent.Owner)), null);
            name = Loc.GetString("vg-light-replacer-short-circuited", ("name", name));
        }
        _meta.SetEntityName(ent, name);
        _appearance.SetData(ent, VgLightReplacerVisuals.Emagged, ent.Comp.Emagged);
    }

    /// <summary>vg13 attackby(): glass and cardboard sheets, lights, and light boxes.</summary>
    private void OnInteractUsing(Entity<VgLightReplacerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var used = args.Used;
        var user = args.User;

        if (TryComp(used, out StackComponent? stack)
            && (stack.StackTypeId == GlassStack || stack.StackTypeId == CardboardStack))
        {
            args.Handled = true;
            var glass = stack.StackTypeId == GlassStack;
            var left = glass
                ? (ent.Comp.GlassMax - ent.Comp.Glass) / VgLightReplacerComponent.GlassPerSheet
                : ent.Comp.CardboardMax - ent.Comp.Cardboard;
            if (left <= 0)
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-replacer-full", ("replacer", ent.Owner), ("sheets", used)), null);
                return;
            }
            // vg13 asks how many, defaulting to as many as fit.
            var amount = Math.Min(left, _stacks.GetCount((used, stack)));
            if (glass)
                AddGlass(ent, amount * VgLightReplacerComponent.GlassPerSheet, 1);
            else
                ent.Comp.Cardboard = Math.Min(ent.Comp.CardboardMax, ent.Comp.Cardboard + amount);
            _vgPopup.Self(user, Loc.GetString("vg-light-replacer-insert-sheets", ("amount", amount), ("sheets", used), ("replacer", ent.Owner)), null);
            _stacks.TryUse((used, stack), amount);
            _nano.Update(ent);
            return;
        }

        if (HasComp<VgLightItemComponent>(used))
        {
            args.Handled = true;
            InsertIfPossible(ent, used, user);
            _nano.Update(ent);
            return;
        }

        if (IsLightBox(used))
        {
            args.Handled = true;
            InsertBox(ent, used, user);
            _nano.Update(ent);
        }
    }

    /// <summary>vg13 /obj/item/weapon/storage/box/lights.</summary>
    private bool IsLightBox(EntityUid uid) => HasComp<StorageComponent>(uid) && _tags.HasTag(uid, LightBoxTag);

    private void InsertBox(Entity<VgLightReplacerComponent> ent, EntityUid box, EntityUid user)
    {
        foreach (var (slot, key) in new[] { (VgLightReplacerComponent.SupplySlot, "supply"), (VgLightReplacerComponent.WasteSlot, "waste") })
        {
            var container = Slot(ent, slot);
            if (container.ContainedEntity != null)
                continue;
            if (_containers.Insert(box, container))
            {
                _vgPopup.Visible(user,
                    Loc.GetString("vg-light-replacer-box-inserted-others", ("user", user), ("box", box), ("replacer", ent.Owner)),
                    Loc.GetString("vg-light-replacer-box-inserted-" + key, ("box", box), ("replacer", ent.Owner)), null);
            }
            return;
        }

        var lights = Lights(box).ToList();
        if (lights.Count == 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-replacer-both-boxes", ("replacer", ent.Owner)), null);
            return;
        }
        var inserted = false;
        foreach (var light in lights)
            inserted |= InsertIfPossible(ent, light, null);
        _vgPopup.Self(user, Loc.GetString(inserted ? "vg-light-replacer-accepts" : "vg-light-replacer-accepts-none",
            ("replacer", ent.Owner), ("box", box)), null);
    }

    private IEnumerable<EntityUid> Lights(EntityUid? box)
    {
        if (box == null || !TryComp(box, out StorageComponent? storage))
            yield break;
        foreach (var item in storage.Container.ContainedEntities.ToList())
        {
            if (HasComp<VgLightItemComponent>(item))
                yield return item;
        }
    }

    private static bool Working(LightBulbComponent bulb) => bulb.State == LightBulbState.Normal;

    /// <summary>vg13 insert_if_possible(): a working light into the supply box, a broken or burnt-out one into waste.</summary>
    public bool InsertIfPossible(Entity<VgLightReplacerComponent> ent, EntityUid light, EntityUid? user)
    {
        if (!TryComp(light, out LightBulbComponent? bulb))
            return false;
        var working = Working(bulb);
        var box = working ? Supply(ent) : Waste(ent);
        if (box == null || !_storage.CanInsert(box.Value, light, out _) )
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString(working ? "vg-light-replacer-no-supply" : "vg-light-replacer-no-waste", ("replacer", ent.Owner)), null);
            return false;
        }
        var fromStorage = _containers.TryGetContainingContainer(light, out var from) && HasComp<StorageComponent>(from.Owner);
        if (!_storage.Insert(box.Value, light, out _, playSound: false))
            return false;
        if (user != null && !fromStorage)
        {
            _vgPopup.Visible(user.Value,
                Loc.GetString("vg-light-replacer-pick-up-others", ("user", user.Value), ("light", light), ("replacer", ent.Owner)),
                Loc.GetString(working ? "vg-light-replacer-pick-up" : "vg-light-replacer-pick-up-broken", ("light", light), ("replacer", ent.Owner)), null);
        }
        return true;
    }

    /// <summary>vg13 add_glass(): force 0 needs room for all of it, 1 only some room, 2 always fills.</summary>
    private bool AddGlass(VgLightReplacerComponent comp, int amount, int force)
    {
        if (force == 0 && comp.Glass + amount > comp.GlassMax || force == 1 && comp.Glass >= comp.GlassMax)
            return false;
        comp.Glass = Math.Min(comp.GlassMax, comp.Glass + amount);
        return true;
    }

    private bool AddGlass(Entity<VgLightReplacerComponent> ent, int amount, int force) => AddGlass(ent.Comp, amount, force);

    /// <summary>vg13 preattack(): on a tile with a fixture, put in a better light; otherwise pick up the lights there.</summary>
    private void OnAfterInteract(Entity<VgLightReplacerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;
        var coords = args.Target is { } target && !HasComp<MapGridComponent>(target)
            ? Transform(target).Coordinates
            : args.ClickLocation;
        if (!coords.IsValid(EntityManager) || args.Target is { } t && _containers.IsEntityInContainer(t))
            return;

        var tile = _lookup.GetEntitiesIntersecting(_transform.ToMapCoordinates(coords), LookupFlags.Uncontained).ToList();
        var fixture = tile.FirstOrDefault(HasComp<PoweredLightComponent>);
        if (fixture == default)
        {
            foreach (var uid in tile)
            {
                if (HasComp<VgLightItemComponent>(uid))
                    args.Handled |= InsertIfPossible(ent, uid, args.User);
            }
            if (args.Handled)
                _nano.Update(ent);
            return;
        }

        if (BestLight(ent, fixture) is not { } best)
            return;
        var current = _fixtures.GetBulb(fixture);
        if (current == null || IsBetter(best, current.Value))
        {
            args.Handled = true;
            ReplaceLight(ent, fixture, args.User);
        }
    }

    /// <summary>vg13 get_best_light(): smart, then high efficiency, then standard, of the fixture's shape.</summary>
    private EntityUid? BestLight(Entity<VgLightReplacerComponent> ent, EntityUid fixture)
    {
        if (!TryComp(fixture, out PoweredLightComponent? light))
            return null;
        EntityUid? best = null;
        var rank = -1;
        foreach (var uid in Lights(Supply(ent)))
        {
            if (!TryComp(uid, out LightBulbComponent? bulb) || bulb.Type != light.BulbType || !Working(bulb))
                continue;
            var item = Comp<VgLightItemComponent>(uid);
            var r = item.Smart ? 2 : item.HighEfficiency ? 1 : 0;
            if (r > rank)
            {
                best = uid;
                rank = r;
            }
        }
        return best;
    }

    /// <summary>vg13 is_light_better(): a working light beats a broken or burnt-out one, and high efficiency beats
    /// standard.</summary>
    private bool IsBetter(EntityUid tested, EntityUid comparison)
    {
        if (!TryComp(tested, out LightBulbComponent? a) || !TryComp(comparison, out LightBulbComponent? b))
            return false;
        if (!Working(a))
            return false;
        if (!Working(b))
            return true;
        return TryComp(tested, out VgLightItemComponent? ta) && ta.HighEfficiency
            && !(TryComp(comparison, out VgLightItemComponent? tb) && tb.HighEfficiency);
    }

    /// <summary>vg13 ReplaceLight().</summary>
    public void ReplaceLight(Entity<VgLightReplacerComponent> ent, EntityUid fixture, EntityUid user)
    {
        if (Supply(ent) == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-replacer-no-supply", ("replacer", ent.Owner)), null);
            return;
        }
        if (BestLight(ent, fixture) is not { } best)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-replacer-no-compatible", ("replacer", ent.Owner)), null);
            return;
        }
        var light = Comp<PoweredLightComponent>(fixture);
        var fitting = Loc.GetString(light.BulbType == LightBulbType.Bulb ? "vg-light-fitting-bulb" : "vg-light-fitting-tube");
        _vgPopup.Self(user, Loc.GetString("vg-light-replacer-replace", ("fitting", fitting), ("replacer", ent.Owner)), null);
        _audio.PlayPvs(ent.Comp.ReplaceSound, ent);

        _containers.TryRemoveFromContainer(best, true);
        if (_fixtures.EjectBulb(fixture, null, light) is { } old && !InsertIfPossible(ent, old, null))
        {
            _vgPopup.Self(user, Loc.GetString(Waste(ent) != null ? "vg-light-replacer-waste-full" : "vg-light-replacer-no-waste-drop",
                ("replacer", ent.Owner)), null);
        }

        if (ent.Comp.Emagged && TryComp(best, out VgLightItemComponent? item) && !item.Rigged)
        {
            _vgPopup.Self(user, Loc.GetString("vg-light-replacer-rigs", ("replacer", ent.Owner), ("light", best)), null);
            item.Rigged = true;
            Dirty(best, item);
            _adminLog.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(user):user} rigged {ToPrettyString(best):light} to explode with an emagged light replacer");
        }

        if (!_fixtures.InsertBulb(fixture, best, light, user))
            _transform.DropNextTo(best, fixture);
    }

    private void OnNanoData(Entity<VgLightReplacerComponent> ent, ref VgNanoDataEvent args)
    {
        var supply = Supply(ent);
        var waste = Waste(ent);
        args.Data = new
        {
            supply = new { exists = supply != null ? null : "disabled", notexists = supply != null ? "disabled" : null, amount = Lights(supply).Count() },
            waste = new { exists = waste != null ? null : "disabled", notexists = waste != null ? "disabled" : null, amount = Lights(waste).Count() },
            resources = new
            {
                glass = ent.Comp.Glass,
                glass_max = ent.Comp.GlassMax,
                cardboard = ent.Comp.Cardboard,
                cardboard_max = ent.Comp.CardboardMax,
            },
            settings = new
            {
                advanced = ent.Comp.Advanced,
                borg = false,
                shape = ent.Comp.Shape,
                type = ent.Comp.Type,
                color = ent.Comp.Color,
                brightness = ent.Comp.Brightness,
                frequency = ent.Comp.Frequency,
            },
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgLightReplacerComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        args.Args.TryGetValue(args.Action, out var arg);
        switch (args.Action)
        {
            case "eject":
            {
                var slot = arg == "supply" ? VgLightReplacerComponent.SupplySlot : arg == "waste" ? VgLightReplacerComponent.WasteSlot : null;
                if (slot == null || Slot(ent, slot).ContainedEntity is not { } box)
                    return;
                _containers.Remove(box, Slot(ent, slot));
                _hands.PickupOrDrop(user, box);
                _vgPopup.Visible(user,
                    Loc.GetString("vg-light-replacer-remove-others", ("user", user), ("box", box), ("replacer", ent.Owner)),
                    Loc.GetString("vg-light-replacer-remove-" + arg, ("box", box), ("replacer", ent.Owner)), null);
                break;
            }
            case "build" when arg == "single":
                BuildLight(ent, user);
                break;
            case "fold":
            {
                if (ent.Comp.Cardboard <= 0)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-light-replacer-no-cardboard", ("replacer", ent.Owner)), null);
                    return;
                }
                var slot = arg == "supply" ? VgLightReplacerComponent.SupplySlot : arg == "waste" ? VgLightReplacerComponent.WasteSlot : null;
                if (slot == null || Slot(ent, slot).ContainedEntity != null)
                    return;
                _containers.Insert(Spawn(ent.Comp.EmptyBox), Slot(ent, slot));
                ent.Comp.Cardboard--;
                _vgPopup.Self(user, Loc.GetString("vg-light-replacer-fold-" + arg, ("replacer", ent.Owner)), null);
                break;
            }
            case "recycle":
                Recycle(ent, arg, user);
                break;
            case "settings":
                Settings(ent, arg, args.Args.GetValueOrDefault("value"));
                break;
            default:
                return;
        }
        _nano.Update(ent);
    }

    private void Settings(Entity<VgLightReplacerComponent> ent, string? setting, string? value)
    {
        switch (setting)
        {
            // vg13 select_shape()
            case "shape":
                ent.Comp.Shape = ent.Comp.Shape == "Tube" ? "Bulb" : "Tube";
                break;
            // vg13 select_type()
            case "type":
                ent.Comp.Type = ent.Comp.Type switch
                {
                    "Standard" => "High Efficiency",
                    "High Efficiency" when ent.Comp.Advanced => "Smart",
                    _ => "Standard",
                };
                break;
            case "color" when ent.Comp.Advanced && value != null && Color.TryFromHex(value.StartsWith('#') ? value : "#" + value, out var color):
                ent.Comp.Color = color.ToHex()[..7];
                break;
            case "brightness" when ent.Comp.Advanced && TryNumber(value, out var brightness):
                ent.Comp.Brightness = Math.Clamp(brightness, 1, 10);
                break;
            case "frequency" when ent.Comp.Advanced && TryNumber(value, out var frequency):
                ent.Comp.Frequency = Math.Clamp(frequency, 3000, 4000);
                break;
        }
    }

    private static bool TryNumber(string? text, out int value)
    {
        value = 0;
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
            return false;
        value = (int) MathF.Round(f);
        return true;
    }

    /// <summary>vg13 build_light(): a light of the chosen shape and type from glass, into the supply box or onto the
    /// floor.</summary>
    public void BuildLight(Entity<VgLightReplacerComponent> ent, EntityUid? user)
    {
        if (!ent.Comp.Builds.TryGetValue($"{ent.Comp.Shape}/{ent.Comp.Type}", out var protoId)
            || !_proto.Index(protoId).TryGetComponent(out VgLightItemComponent? template, Factory))
            return;
        var cost = (int) MathF.Round(template.Glass * ent.Comp.ProdEff);
        if (ent.Comp.Glass < cost)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-light-replacer-no-glass", ("replacer", ent.Owner)), null);
            return;
        }
        ent.Comp.Glass -= cost;

        var light = Spawn(protoId, _transform.GetMapCoordinates(ent));
        var item = Comp<VgLightItemComponent>(light);
        item.SwitchCount = ent.Comp.ProdQuality;
        if (item.Smart && TryComp(light, out LightBulbComponent? bulb))
        {
            bulb.LightRadius = ent.Comp.Brightness;
            _bulbs.SetColor(light, Color.FromHex(ent.Comp.Color), bulb);
            item.Frequency = ent.Comp.Frequency;
        }
        Dirty(light, item);

        if (!InsertIfPossible(ent, light, null))
        {
            _transform.DropNextTo(light, ent.Owner);
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-light-replacer-built-dropped", ("replacer", ent.Owner), ("light", light)), null);
        }
        else if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-light-replacer-built", ("replacer", ent.Owner), ("light", light)), null);
    }

    /// <summary>vg13 recycle_waste(): every light in the box back into glass: three quarters of a working one, half of
    /// a burnt-out one, a quarter of a broken one.</summary>
    public void Recycle(Entity<VgLightReplacerComponent> ent, string? which, EntityUid? user)
    {
        var box = which == "supply" ? Supply(ent) : which == "waste" ? Waste(ent) : null;
        var glass = 0f;
        foreach (var light in Lights(box))
        {
            var item = Comp<VgLightItemComponent>(light);
            glass += Comp<LightBulbComponent>(light).State switch
            {
                LightBulbState.Normal => item.Glass * 0.75f,
                LightBulbState.Burned => item.Glass * 0.5f,
                _ => item.Glass * 0.25f,
            };
            Del(light);
        }
        if (glass <= 0)
            return;
        var amount = (int) glass;
        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-light-replacer-recycled", ("replacer", ent.Owner), ("box", which!), ("glass", amount)), null);
        AddGlass(ent, amount, 2);
    }
}
