using System.Linq;
using Content.Shared._VG.Botany.Bees;
using Content.Shared._VG.Popups;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Bees;

/// <summary>vg13 bees_items.dm: the bug net, apiary kits and the deployable hornet hive.</summary>
public sealed class VgBeeItemSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgApiarySystem _apiary = default!;
    [Dependency] private VgBeeSystem _bees = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier Deconstruct = new SoundPathSpecifier("/Audio/_VG/Items/Deconstruct.ogg");
    private static readonly SoundSpecifier HiveSound = new SoundPathSpecifier("/Audio/_VG/Weapons/hivehand_empty.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBeeNetComponent, ExaminedEvent>(OnNetExamined);
        SubscribeLocalEvent<VgBeeNetComponent, AfterInteractEvent>(OnNetAfterInteract);
        SubscribeLocalEvent<VgBeeNetComponent, UseInHandEvent>(OnNetUse);
        SubscribeLocalEvent<VgApiaryKitComponent, AfterInteractEvent>(OnKitAfterInteract);
        SubscribeLocalEvent<VgApiaryKitComponent, UseInHandEvent>(OnKitUse);
        SubscribeLocalEvent<VgApiaryKitComponent, VgApiaryBuildDoAfterEvent>(OnKitDoAfter);
        SubscribeLocalEvent<VgDeployableHiveComponent, AfterInteractEvent>(OnHiveAfterInteract);
        SubscribeLocalEvent<VgDeployableHiveComponent, DroppedEvent>(OnHiveDropped);
        SubscribeLocalEvent<VgDeployableHiveComponent, LandEvent>(OnHiveLanded);
    }

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, Loc.GetString(key, args), null);
    }

    private string Name(Robust.Shared.Prototypes.ProtoId<VgBeeSpeciesPrototype>? species, bool plural = true)
    {
        var proto = _bees.SpeciesOf(species);
        return Loc.GetString(plural ? proto.CommonNamePlural : proto.CommonName);
    }

    #region Net

    private void OnNetExamined(Entity<VgBeeNetComponent> ent, ref ExaminedEvent args)
    {
        var count = ent.Comp.Caught.Count;
        args.PushMarkup(count == 0
            ? Loc.GetString("vg-net-examine-empty")
            : Loc.GetString("vg-net-examine", ("count", count), ("bee", Name(ent.Comp.Species, count != 1))));
    }

    /// <summary>vg13 bee_net afterattack(): calm (or chill) bugs on the tile go in the net; others get mad at you.</summary>
    private void OnNetAfterInteract(Entity<VgBeeNetComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is { } t && HasComp<VgApiaryComponent>(t))
            return;
        args.Handled = true;
        var user = args.User;
        var net = ent.Comp;
        var caught = false;
        foreach (var swarm in _lookup.GetEntitiesInRange<VgBeeSwarmComponent>(args.ClickLocation, 0.5f).ToList())
        {
            if (net.Caught.Count >= VgBeeNetComponent.MaxBees)
            {
                Self(user, "vg-net-full", ("bees", Name(net.Species)));
                return;
            }

            if (net.Species is { } species && species != swarm.Comp.Species)
            {
                Self(user, "vg-net-other-species", ("bees", Name(species)), ("other", Name(swarm.Comp.Species)));
                return;
            }

            net.Species ??= swarm.Comp.Species;
            caught = true;
            var speciesProto = _bees.SpeciesOf(swarm.Comp.Species);
            var bees = Name(swarm.Comp.Species);
            if (swarm.Comp.Calmed > 0 || swarm.Comp.Intent != VgBeeIntent.OutForEnemies)
            {
                if (!speciesProto.Angery || _random.Prob(Math.Clamp((100 - swarm.Comp.Bees.Count * 5) / 100f, 0, 1)))
                {
                    foreach (var bee in swarm.Comp.Bees.ToList())
                    {
                        net.Caught.Add(bee);
                        if (bee.Home is { } home && TryComp<VgApiaryComponent>(home, out var hive))
                            hive.BeesOutside.Remove(bee);
                        bee.Home = null;
                        bee.Swarm = null;
                    }

                    swarm.Comp.Bees.Clear();
                    QueueDel(swarm);
                    _vgPopup.Visible(user, Loc.GetString("vg-net-catch-others", ("user", user), ("bees", bees)),
                        Loc.GetString("vg-net-catch-self", ("bees", bees)), null);
                    continue;
                }

                _vgPopup.Visible(user, Loc.GetString("vg-net-swing-others", ("user", user), ("bees", bees)),
                    Loc.GetString("vg-net-swing-self", ("bees", bees)), null);
            }
            else
            {
                _vgPopup.Visible(user, Loc.GetString("vg-net-swing-others", ("user", user), ("bees", bees)),
                    Loc.GetString("vg-net-too-angry", ("bees", bees)), null);
            }

            _bees.MoodChange(swarm, VgBeeIntent.OutForEnemies, user);
        }

        if (!caught)
            Self(user, "vg-net-nothing");
        if (net.Caught.Count == 0)
            net.Species = null;
    }

    /// <summary>vg13 empty_bees(): out they come, in swarms of 20, furious if they're the angry kind.</summary>
    private void OnNetUse(Entity<VgBeeNetComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var net = ent.Comp;
        if (net.Caught.Count == 0)
        {
            Self(args.User, "vg-net-empty-already");
            return;
        }

        var angry = _bees.SpeciesOf(net.Species).Angery;
        Self(args.User, angry ? "vg-net-empty-angry" : "vg-net-empty", ("bees", Name(net.Species)));
        var coords = Transform(args.User).Coordinates;
        while (net.Caught.Count > 0)
        {
            var swarm = _bees.SpawnSwarm(coords);
            for (var i = 0; i < VgBeeSystem.MaxBeesPerSwarm && net.Caught.Count > 0; i++)
            {
                var bee = _random.PickAndTake(net.Caught);
                _bees.AddBee(swarm, bee, false);
            }

            _bees.UpdateDamage(swarm);
            if (angry)
                _bees.MoodChange(swarm, VgBeeIntent.OutForEnemies, args.User);
        }

        net.Species = null;
    }

    #endregion

    #region Kits

    private void OnKitUse(Entity<VgApiaryKitComponent> ent, ref UseInHandEvent args)
    {
        args.Handled = true;
        Self(args.User, "vg-apiary-kit-floor");
    }

    /// <summary>vg13 build_apiary(): 2.5 s on an empty floor next to you.</summary>
    private void OnKitAfterInteract(Entity<VgApiaryKitComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (!args.CanReach)
        {
            Self(args.User, "vg-apiary-kit-floor");
            return;
        }

        if (!_apiary.FreeFloor(args.ClickLocation))
        {
            Self(args.User, "vg-apiary-kit-no-room");
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(2.5),
            new VgApiaryBuildDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        ent.Comp.Target = args.ClickLocation;
    }

    private void OnKitDoAfter(Entity<VgApiaryKitComponent> ent, ref VgApiaryBuildDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Target is not { } coords)
            return;
        args.Handled = true;
        if (!_apiary.FreeFloor(coords))
        {
            Self(args.User, "vg-apiary-kit-no-room");
            return;
        }

        _audio.PlayPvs(Deconstruct, coords, AudioParams.Default.WithVariation(0.05f));
        var apiary = Spawn(ent.Comp.Build, _transform.ToMapCoordinates(coords));
        _transform.AnchorEntity(apiary);
        QueueDel(ent);
    }

    #endregion

    #region Deployable hornet hive

    private void SpawnHive(Entity<VgDeployableHiveComponent> ent, EntityCoordinates coords)
    {
        if (TerminatingOrDeleted(ent))
            return;
        _audio.PlayPvs(HiveSound, coords, AudioParams.Default.WithVariation(0.05f));
        var hive = Spawn(ent.Comp.Hive, _transform.ToMapCoordinates(coords));
        _transform.AnchorEntity(hive);
        QueueDel(ent);
    }

    private void OnHiveAfterInteract(Entity<VgDeployableHiveComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || !_apiary.FreeFloor(args.ClickLocation))
            return;
        args.Handled = true;
        SpawnHive(ent, args.ClickLocation);
    }

    private void OnHiveDropped(Entity<VgDeployableHiveComponent> ent, ref DroppedEvent args)
    {
        if (!Transform(ent).ParentUid.IsValid() || HasComp<ThrownItemComponent>(ent))
            return;
        SpawnHive(ent, Transform(ent).Coordinates);
    }

    private void OnHiveLanded(Entity<VgDeployableHiveComponent> ent, ref LandEvent args)
    {
        SpawnHive(ent, Transform(ent).Coordinates);
    }

    #endregion
}
