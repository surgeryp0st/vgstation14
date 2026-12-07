using System.Linq;
using Content.Server._VG.Kitchen;
using Content.Server.Administration;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Traits;
using Content.Shared._VG.Chat;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Burial.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared._VG.Damage;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._VG.Botany.Hydroponics;

public sealed partial class VgHydroTraySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgPlantTraitSystem _traits = default!;
    [Dependency] private VgSliceableSystem _slicing = default!;
    [Dependency] private Content.Shared._VG.Combat.VgCombatSystem _vgCombat = default!;

    private static readonly ProtoId<TagPrototype> SurgeryToolTag = "SurgeryTool";

    private static readonly ProtoId<TagPrototype> BotanyShovelTag = "BotanyShovel";

    private void InitializeInteraction()
    {
        SubscribeLocalEvent<VgHydroTrayComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(AnchorableSystem)]);
        SubscribeLocalEvent<VgHydroTrayComponent, VgTransplantDoAfterEvent>(OnTransplant);
        SubscribeLocalEvent<VgHydroTrayComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgHydroTrayComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<VgHydroTrayComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgHydroTrayComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgHydroTrayComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, VgChatFormat.Wrap(key, args), null);
    }

    // ------------------------------------------------------------------ attackby()

    private void OnInteractUsing(Entity<VgHydroTrayComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var tray = ent.Comp;
        var used = args.Used;
        var user = args.User;

        if (TryComp<VgSeedPacketComponent>(used, out var packet))
        {
            args.Handled = true;
            PlantPacket(ent, (used, packet), user);
            return;
        }

        // vg13: on harm intent anything with force hits the plant itself, before any tool use.
        if (tray.Seed is { } attacked
            && _vgCombat.GetIntent(user) == Content.Shared._VG.Combat.VgIntent.Harm
            && TryComp<MeleeWeaponComponent>(used, out var weapon)
            && weapon.Damage.GetTotal() > 0)
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("vg-tray-attacked", ("plant", attacked.DisplayName), ("user", user), ("item", used)),
                ent, Content.Shared.Popups.PopupType.MediumCaution);
            _audio.PlayPvs(weapon.HitSound ?? weapon.SwingSound, ent);
            AddHealth(ent, -weapon.Damage.GetTotal().Float());
            return;
        }

        if (HasComp<ShovelComponent>(used) || _tag.HasTag(used, BotanyShovelTag))
        {
            args.Handled = true;
            // vg13 soil/attackby(): an empty plot is cleared up.
            if (tray.IsSoil && tray.Seed == null)
                Scrap(ent, user, used);
            else
                Dig(ent, user);
            return;
        }

        // vg13 plastic/attackby(): an empty plastic tray wrenches apart; with a plant, the wrench anchors it.
        if (tray.IsPlastic && tray.Seed == null && _tool.HasQuality(used, "Anchoring"))
        {
            args.Handled = true;
            Scrap(ent, user, used);
            return;
        }

        if (TryComp<VgClayPotComponent>(used, out _))
        {
            args.Handled = true;
            Self(user, "vg-tray-claypot-hint", ("tray", ent.Owner));
            return;
        }

        // vg13 checks scalpels and wirecutters before blades, so a scalpel takes a sample even from a ready plant.
        // Plant clippers are vg13 wirecutters (SS14's have Shearing). Only those sample: SS14 gives knives and the
        // hatchet the scalpel's Slicing quality too, and in vg13 those are blades, which harvest.
        if (_tool.HasQuality(used, "Slicing") && _tag.HasTag(used, SurgeryToolTag)
            || _tool.HasQuality(used, "Cutting") || _tool.HasQuality(used, "Shearing"))
        {
            args.Handled = true;
            Sample(ent, user, used);
            return;
        }

        if (HasComp<BotanyHoeComponent>(used))
        {
            args.Handled = true;
            Hoe(ent, user);
            return;
        }

        if (TryComp<StorageComponent>(used, out var bag) && bag.Whitelist?.Components?.Contains("VgGrown") == true)
        {
            args.Handled = true;
            Activate(ent, user);
            foreach (var produce in _lookup.GetEntitiesInRange<VgGrownComponent>(Transform(user).Coordinates, 0.5f).ToList())
            {
                if (!_storage.Insert(used, produce, out _, user: user, playSound: false))
                    break;
            }

            return;
        }

        if (tray.Harvest > 0 && _slicing.BladeSharpness(used) != null)
        {
            args.Handled = true;
            Activate(ent, user);
            return;
        }

        if (HasComp<VgGrownComponent>(used))
        {
            args.Handled = true;
            Compost(ent, used, user);
        }
    }

    private void PlantPacket(Entity<VgHydroTrayComponent> ent, Entity<VgSeedPacketComponent> packet, EntityUid user)
    {
        if (ent.Comp.Seed != null)
        {
            Self(user, "vg-tray-already-planted", ("tray", ent.Owner));
            return;
        }

        if (_grown.GetSeed(packet.Comp) is not { } seed)
        {
            Self(user, "vg-tray-empty-packet");
            QueueDel(packet);
            return;
        }

        Self(user, "vg-tray-plant", ("seed", seed.SeedName), ("noun", seed.SeedNoun));
        Plant(ent, seed, packet.Comp.Data == null ? packet.Comp.Seed : null);
        if (packet.Comp.Data != null)
            ent.Comp.Seed = packet.Comp.Data; // a numbered line stays the same line
        QueueDel(packet);
    }

    private void Dig(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        if (ent.Comp.LidClosed)
        {
            Self(user, "vg-tray-dig-lid");
            return;
        }

        if (ent.Comp.Dead)
        {
            RemoveDead(ent, user);
            return;
        }

        if (ent.Comp.Seed != null)
            StartTransplant(ent, user);
    }

    private void Sample(Entity<VgHydroTrayComponent> ent, EntityUid user, EntityUid tool)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } seed)
        {
            Self(user, "vg-tray-sample-nothing", ("tray", ent.Owner));
            return;
        }

        if (tray.Sampled)
        {
            Self(user, "vg-tray-sample-already");
            return;
        }

        if (tray.Dead)
        {
            Self(user, "vg-tray-sample-dead");
            return;
        }

        SpawnPacket(ent, Transform(user).Coordinates);
        Self(user, tray.LidClosed ? "vg-tray-sample-port" : "vg-tray-sample", ("tool", tool), ("plant", seed.DisplayName));
        AddHealth(ent, -_random.Next(3, 6) * 10);
        if (_random.Prob(0.3f))
            tray.Sampled = true;

        tray.SkipAging++;
        tray.ForceUpdate = true;
    }

    private void Hoe(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        if (ent.Comp.WeedLevel <= 0)
        {
            Self(user, "vg-tray-no-weeds");
            return;
        }

        _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-tray-weeding-others", ("user", user)),
            VgChatFormat.Wrap(ent.Comp.LidClosed ? "vg-tray-weeding-port" : "vg-tray-weeding-self", ("tray", ent.Owner)), null);
        ent.Comp.WeedLevel = 0;
        UpdateAppearance(ent);
    }

    private void Compost(Entity<VgHydroTrayComponent> ent, EntityUid produce, EntityUid user)
    {
        Self(user, "vg-tray-compost", ("produce", produce), ("tray", ent.Owner));
        if (_solutions.TryGetSolution(produce, VgGrownSystem.Solution, out var from, out var fromSolution) &&
            _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var to, out _))
        {
            var moved = _solutions.SplitSolution(from.Value, fromSolution.Volume);
            _solutions.TryAddSolution(to.Value, moved);
        }

        QueueDel(produce);
    }

    private void OnAttacked(Entity<VgHydroTrayComponent> ent, ref AttackedEvent args)
    {
        if (ent.Comp.Seed is not { } seed || !TryComp<MeleeWeaponComponent>(args.Used, out var melee) || args.Used == args.User)
            return;

        var force = melee.Damage.GetTotal().Float();
        if (force <= 0)
            return;

        _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-tray-plant-attacked", ("plant", seed.DisplayName), ("user", args.User), ("item", args.Used)), null, null);
        AddHealth(ent, -force);
        UpdateAppearance(ent);
    }

    // ------------------------------------------------------------------ attack_hand(), harvest()

    private void OnInteractHand(Entity<VgHydroTrayComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        if (ent.Comp.Harvest > 0 || ent.Comp.Dead)
        {
            args.Handled = true;
            Activate(ent, args.User);
        }
    }

    private void Activate(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        if (ent.Comp.Harvest > 0)
            Harvest(ent, user);
        else if (ent.Comp.Dead)
            RemoveDead(ent, user);
    }

    private void RemoveDead(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        if (!ent.Comp.Dead)
            return;
        if (ent.Comp.LidClosed)
        {
            Self(user, "vg-tray-remove-dead-lid");
            return;
        }

        RemovePlant(ent);
        Self(user, "vg-tray-remove-dead", ("tray", ent.Owner));
    }

    public void Harvest(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } seed || tray.Harvest == 0)
            return;

        if (tray.LidClosed)
        {
            Self(user, "vg-tray-harvest-lid");
            return;
        }

        if (!CheckHarvest(ent, seed, user))
            return;

        if (seed.Products.Count == 0 || seed.Yield <= 0)
            Self(user, "vg-tray-harvest-fail");
        else
        {
            Self(user, "vg-tray-harvest", ("plant", seed.DisplayName));
            UpdateProduct(seed, tray.Harvest);
            var coords = _xform.InRange(Transform(user).Coordinates, Transform(ent).Coordinates, 1.5f)
                ? Transform(user).Coordinates
                : Transform(ent).Coordinates;
            GenerateProduct(ent, coords);
        }

        AfterHarvest(ent);
    }

    private void AutoHarvest(Entity<VgHydroTrayComponent> ent)
    {
        if (ent.Comp.Seed is not { } seed || ent.Comp.Harvest == 0 || seed.Products.Count == 0)
            return;

        var coords = Transform(ent).Coordinates;
        if (_lookup.GetEntitiesInRange(coords, 0.5f).Count > 50)
            return;
        if (seed.Yield > 0)
            GenerateProduct(ent, coords);
        AfterHarvest(ent);
    }

    private void GenerateProduct(Entity<VgHydroTrayComponent> ent, EntityCoordinates coords)
    {
        var seed = ent.Comp.Seed!;
        RegisterLine(seed);
        if (seed.Yield < 1)
            return;

        var line = ent.Comp.SeedProto != null ? seed : seed.Clone();
        for (var i = 0; i < seed.Yield; i++)
        {
            var product = _grown.SpawnProduct(_random.Pick(seed.Products), coords, line);
            if (HasComp<MobStateComponent>(product))
                _seedMobs.HandleLivingProduct(product, line, ent.Comp.SeedProto);
        }
    }

    private void AfterHarvest(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        tray.Harvest = 0;
        tray.LastProduce = tray.Age;
        if (tray.Seed is { HarvestRepeat: 0 })
            RemovePlant(ent);
        UpdateAppearance(ent);
    }

    /// <summary>
    ///     vg13 seed.check_harvest(): thorns prick and stingers sting bare hands (the pain stops a thorny harvest),
    ///     and a woody plant needs a blade in hand.
    /// </summary>
    private bool CheckHarvest(Entity<VgHydroTrayComponent> ent, VgSeedData seed, EntityUid user)
    {
        var success = true;
        if ((seed.Thorny || seed.Stinging) && HasComp<DamageableComponent>(user) && !_traits.HasHandProtection(user))
        {
            var hand = _random.Prob(0.5f) ? "r_hand" : "l_hand";
            if (seed.Thorny)
            {
                var damage = new DamageSpecifier(_proto.Index<Shared.Damage.Prototypes.DamageTypePrototype>("Brute"), FixedPoint2.New(5 + seed.Voracious * 5));
                _damageable.TryChangeDamage(user, damage.WithVgZone(hand), origin: ent);
                Self(user, "vg-plant-trait-thorns-prickled", ("plant", seed.SeedName));
                success = false;
            }

            if (seed.Stinging && seed.Chems.Count > 0 && TryComp<BloodstreamComponent>(user, out var blood))
            {
                var sting = new Solution();
                var amount = FixedPoint2.New(MathF.Min(5, seed.Potency / 10f));
                foreach (var chem in seed.Chems)
                    sting.AddReagent(chem.Reagent, amount);
                _bloodstream.TryAddToBloodstream((user, blood), sting);
                Self(user, "vg-plant-trait-stung-by", ("plant", seed.SeedName));
            }
        }

        if (seed.Ligneous && success)
        {
            success = _hands.EnumerateHeld(user).Any(held => _slicing.BladeSharpness(held) != null);
            if (!success)
                Self(user, "vg-plant-ligneous-need-blade");
        }

        return success;
    }

    private void SpawnPacket(Entity<VgHydroTrayComponent> ent, EntityCoordinates coords)
    {
        if (ent.Comp.Seed is not { } seed)
            return;
        RegisterLine(seed);
        if (ent.Comp.SeedProto is { } proto && _proto.TryIndex(proto, out var p))
            _grown.SpawnPacket(p.Seed, coords, proto);
        else
            _grown.SpawnPacket(seed.Clone(), coords);
    }

    // ------------------------------------------------------------------ verbs: lid, light, label

    private void OnAltVerbs(Entity<VgHydroTrayComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Simple)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-tray-verb-lid"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/open.svg.192dpi.png")),
            Act = () => ToggleLid(ent, user),
            Priority = 2,
        });
    }

    private void OnVerbs(Entity<VgHydroTrayComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Simple)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-tray-verb-light"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/light.svg.192dpi.png")),
            Act = () => ToggleLight(ent, user),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-tray-verb-label"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/settings.svg.192dpi.png")),
            Act = () => AskLabel(ent, user),
        });
    }

    public void ToggleLid(Entity<VgHydroTrayComponent> ent, EntityUid? user)
    {
        var tray = ent.Comp;
        tray.LidClosed = !tray.LidClosed;
        if (tray.LidClosed)
            SealAir(ent);
        else
            ReleaseAir(ent);
        Dirty(ent);

        _audio.PlayPvs(tray.LidClosed ? tray.LidCloseSound : tray.LidOpenSound, ent);
        if (user != null)
            Self(user.Value, tray.LidClosed ? "vg-tray-lid-close" : "vg-tray-lid-open");
        UpdateAppearance(ent);
    }

    public void ToggleLight(Entity<VgHydroTrayComponent> ent, EntityUid? user)
    {
        ent.Comp.LightOn = !ent.Comp.LightOn;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.LightSound, ent);
        CheckLight(ent);
        UpdateAppearance(ent);
    }

    private void AskLabel(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        if (!_player.TryGetSessionByEntity(user, out var session))
            return;

        _dialog.OpenDialog(session, Loc.GetString("vg-tray-label-title"), Loc.GetString("vg-tray-label-prompt"),
            (string text) =>
            {
                if (Deleted(ent))
                    return;
                text = text.Trim();
                if (text.Length > 32)
                    text = text[..32];
                ent.Comp.Label = string.IsNullOrEmpty(text) ? null : text;
                UpdateName(ent);
            });
    }

    // ------------------------------------------------------------------ view_contents()

    private void OnExamined(Entity<VgHydroTrayComponent> ent, ref ExaminedEvent args)
    {
        var tray = ent.Comp;
        using (args.PushGroup(nameof(VgHydroTrayComponent)))
        {
            if (tray.Seed is { } seed && !tray.Dead)
            {
                args.PushMarkup(Loc.GetString("vg-tray-examine-growing", ("plant", seed.DisplayName)));
                if (tray.PlantHealth <= seed.Endurance / 2)
                    args.PushMarkup(Loc.GetString(tray.Age > seed.Lifespan ? "vg-tray-examine-wilting" : "vg-tray-examine-unhealthy"));
            }
            else if (tray.Seed != null)
                args.PushMarkup(Loc.GetString("vg-tray-examine-dead", ("tray", ent.Owner)));
            else
                args.PushMarkup(Loc.GetString(tray.Simple ? "vg-tray-examine-empty-soil" : "vg-tray-examine-empty"));

            if (!args.IsInDetailsRange)
                return;

            args.PushMarkup(Loc.GetString("vg-tray-examine-water", ("level", tray.WaterLevel)));
            if (tray.Seed is { ToxinAffinity: >= 5 })
                args.PushMarkup(Loc.GetString("vg-tray-examine-toxin", ("level", tray.ToxinLevel)));
            args.PushMarkup(Loc.GetString(tray.Seed is { Hematophage: true } ? "vg-tray-examine-blood" : "vg-tray-examine-nutrient", ("level", tray.NutrientLevel)));
            if (tray.WeedLevel >= VgHydroTrayComponent.LevelMax / 2)
                args.PushMarkup(Loc.GetString("vg-tray-examine-weeds", ("tray", ent.Owner)));
            if (tray.PestLevel >= VgHydroTrayComponent.LevelMax / 2)
                args.PushMarkup(Loc.GetString("vg-tray-examine-pests", ("tray", ent.Owner)));

            if (tray.Seed is { } s && tray.DrawWarnings)
            {
                if (s.ToxinAffinity < 5 && tray.ToxinLevel >= VgHydroTrayComponent.LevelMax / 2)
                    args.PushMarkup(Loc.GetString("vg-tray-examine-alert-toxin"));
                if (tray.ImproperLight)
                    args.PushMarkup(Loc.GetString("vg-tray-examine-alert-light"));
                if (tray.ImproperHeat)
                    args.PushMarkup(Loc.GetString("vg-tray-examine-alert-heat"));
                if (tray.ImproperKpa)
                    args.PushMarkup(Loc.GetString("vg-tray-examine-alert-kpa"));
                if (tray.MissingGas > 0)
                    args.PushMarkup(Loc.GetString("vg-tray-examine-alert-gas"));
            }

            if (!tray.Simple)
            {
                var air = Environment(ent);
                args.PushMarkup(Loc.GetString("vg-tray-examine-sensors", ("light", MathF.Round(tray.LastLight, 1)), ("temperature", MathF.Round(air?.Temperature ?? tray.LastTemperature, 2))));
            }
        }
    }
}
