using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.NanoUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.SeedStorage;
using Content.Shared._VG.NanoUI;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Robust.Server.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany;

/// <inheritdoc/>
public sealed partial class VgSeedStorageSystem : SharedVgSeedStorageSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgSeedStorageComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgSeedStorageComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSeedStorageComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgSeedStorageComponent, EntInsertedIntoContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgSeedStorageComponent, EntRemovedFromContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgSeedStorageComponent, GetDumpableVerbEvent>(OnGetDumpableVerb);
        SubscribeLocalEvent<VgSeedStorageComponent, DumpEvent>(OnDump);

        SubscribeLocalEvent<VgSeedStorageComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgSeedStorageComponent, VgNanoActionEvent>(OnNanoAction);
    }

    private void OnInit(Entity<VgSeedStorageComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.Container);
    }

    private Container Storage(Entity<VgSeedStorageComponent> ent) =>
        _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    // vg13 attackby(): packets are stored, produce is seedify()'d.
    private void OnInteractUsing(Entity<VgSeedStorageComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var packet = HasComp<VgSeedPacketComponent>(args.Used);
        if (!packet && !HasComp<VgGrownComponent>(args.Used))
            return;

        args.Handled = true;
        if (!CheckPower(ent, args.User) || !_hands.CanDrop(args.User, args.Used))
            return;

        if (packet)
        {
            if (!HasSpace(ent, args.User))
                return;
            Store(ent, args.Used);
            _popup.PopupEntity(Loc.GetString("vg-seed-storage-added", ("item", args.Used), ("machine", ent.Owner)), ent, args.User);
            _audio.PlayPvs(ent.Comp.InsertSound, ent);
            return;
        }

        if (Seedify(ent, args.Used))
            _popup.PopupEntity(Loc.GetString("vg-seed-storage-extracted", ("item", args.Used)), ent, args.User);
    }

    /// <summary>
    ///     vg13 conveyor_act(): a plant bag on the belt gives up its packets, a packet is stored, produce is seedify()'d.
    /// </summary>
    private void OnConveyorAct(Entity<VgSeedStorageComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (Storage(ent).Count >= ent.Comp.Capacity)
            return;

        if (TryComp<Content.Shared.Storage.StorageComponent>(args.Item, out var bag))
        {
            foreach (var item in System.Linq.Enumerable.ToList(bag.Container.ContainedEntities))
            {
                if (Storage(ent).Count >= ent.Comp.Capacity)
                    break;
                if (HasComp<VgSeedPacketComponent>(item))
                    Store(ent, item);
            }
            return;
        }

        if (HasComp<VgSeedPacketComponent>(args.Item))
        {
            args.Handled = Store(ent, args.Item);
            return;
        }

        if (HasComp<VgGrownComponent>(args.Item))
            args.Handled = Seedify(ent, args.Item);
    }

    private void OnGetDumpableVerb(Entity<VgSeedStorageComponent> ent, ref GetDumpableVerbEvent args)
    {
        args.Verb = Loc.GetString("vg-seed-storage-dump-verb", ("machine", ent.Owner));
    }

    // vg13: a plant bag gives up its seed packets; produce stays in the bag.
    private void OnDump(Entity<VgSeedStorageComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!CheckPower(ent, args.User) || !HasSpace(ent, args.User))
            return;

        var loaded = 0;
        foreach (var item in args.DumpQueue)
        {
            if (!HasComp<VgSeedPacketComponent>(item))
                continue;
            Store(ent, item);
            loaded++;
            if (Storage(ent).Count >= ent.Comp.Capacity)
            {
                _popup.PopupEntity(Loc.GetString("vg-seed-storage-brim", ("machine", ent.Owner)), ent, args.User);
                args.PlaySound = true;
                return;
            }
        }

        if (loaded > 0)
        {
            args.PlaySound = true;
            _popup.PopupEntity(Loc.GetString("vg-seed-storage-bag-emptied", ("count", loaded), ("machine", ent.Owner)), ent, args.User);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("vg-seed-storage-bag-no-seeds"), ent, args.User);
        }
    }

    private bool CheckPower(Entity<VgSeedStorageComponent> ent, EntityUid user)
    {
        if (_power.IsPowered(ent.Owner))
            return true;

        _popup.PopupEntity(Loc.GetString("vg-seed-storage-unpowered", ("machine", ent.Owner)), ent, user);
        return false;
    }

    // vg13 hasSpaceCheck().
    private bool HasSpace(Entity<VgSeedStorageComponent> ent, EntityUid user)
    {
        if (Storage(ent).Count < ent.Comp.Capacity)
            return true;

        _popup.PopupEntity(Loc.GetString("vg-seed-storage-full", ("machine", ent.Owner)), ent, user);
        return false;
    }

    public bool Store(Entity<VgSeedStorageComponent> ent, EntityUid packet)
    {
        return _container.Insert(packet, Storage(ent), force: true);
    }

    /// <summary>
    ///     vg13 seedify(): produce becomes min_seeds to max_seeds packets of its line, dropped by the machine.
    /// </summary>
    public bool Seedify(Entity<VgSeedStorageComponent> ent, EntityUid produce)
    {
        if (!TryComp<VgGrownComponent>(produce, out var grown) || _grown.GetSeed(grown) is not { } seed)
            return false;

        var coords = Transform(ent).Coordinates;
        var count = _random.Next(ent.Comp.MinSeeds, ent.Comp.MaxSeeds + 1);
        for (var i = 0; i < count; i++)
            _grown.SpawnPacket(grown.Data != null ? seed.Clone() : seed, coords, grown.Seed);

        QueueDel(produce);
        return true;
    }

    private void OnContentsChanged<T>(Entity<VgSeedStorageComponent> ent, ref T args) where T : ContainerModifiedMessage
    {
        if (args.Container.ID == ent.Comp.Container)
            RebuildPiles(ent);
    }

    /// <summary>vg13 piles: one per line, however many packets of it are inside.</summary>
    public void RebuildPiles(Entity<VgSeedStorageComponent> ent)
    {
        ent.Comp.Piles.Clear();
        var byLine = new Dictionary<string, VgSeedPile>();
        foreach (var packet in Storage(ent).ContainedEntities)
        {
            if (!TryComp<VgSeedPacketComponent>(packet, out var comp) || _grown.GetSeed(comp) is not { } seed)
                continue;

            if (!byLine.TryGetValue(seed.Name, out var pile))
            {
                pile = MakePile(seed);
                byLine[seed.Name] = pile;
                ent.Comp.Piles.Add(pile);
            }

            pile.Count++;
            pile.Seeds.Add(GetNetEntity(packet));
        }

        Dirty(ent);
        _nano.Update(ent);
    }

    private VgSeedPile MakePile(VgSeedData seed)
    {
        var notes = new List<(string Short, string Long)>();
        void Note(string id) => notes.Add((Loc.GetString($"vg-seed-note-{id}"), Loc.GetString($"vg-seed-note-{id}-desc")));

        if (seed.Biolum && seed.BiolumColour != null)
            Note("lum");
        if (seed.Spread == 1)
            Note("creep");
        else if (seed.Spread == 2)
            Note("vine");
        if (seed.Voracious == 1)
            Note("vora");
        else if (seed.Voracious == 2)
            Note("carn");
        if (seed.Juicy == 1)
            Note("splat");
        else if (seed.Juicy == 2)
            Note("slip");
        if (seed.Immutable > 0)
            Note("nomut");
        if (seed.Hematophage)
            Note("blood");
        if (seed.AlterTemp != 0)
            Note("temp");
        if (seed.ConsumeGasses.Count > 0)
            Note("cgas");
        if (seed.GasAbsorb)
            Note("absor");
        if (seed.ExudeGasses.Count > 0)
            Note("egas");
        if (seed.Thorny)
            Note("thorn");
        if (seed.Stinging)
            Note("sting");
        if (seed.Ligneous)
            Note("wood");
        if (seed.Teleporting)
            Note("tele");
        if (seed.ToxinAffinity > 7)
            Note("htox");
        else if (seed.ToxinAffinity > 5)
            Note("tox");

        return new VgSeedPile
        {
            Key = seed.Name,
            Name = seed.Roundstart ? seed.DisplayName : $"{seed.DisplayName} (#{seed.Uid})",
            Lifespan = seed.Lifespan,
            Endurance = seed.Endurance,
            Maturation = seed.Maturation,
            Production = seed.Production,
            Yield = seed.Yield,
            Potency = seed.Potency,
            Traits = notes.Select(n => n.Short).ToList(),
            Tooltip = string.Join("\n", notes.Select(n => $"{n.Short}: {n.Long}")),
        };
    }

    /// <summary>vg13 interact(): the stored seeds table.</summary>
    private void OnNanoData(Entity<VgSeedStorageComponent> ent, ref VgNanoDataEvent args)
    {
        args.Data = new
        {
            Piles = ent.Comp.Piles.Select(p => new
            {
                p.Key,
                p.Name,
                Lifespan = MathF.Round(p.Lifespan, 1),
                Endurance = MathF.Round(p.Endurance, 1),
                Maturation = MathF.Round(p.Maturation, 1),
                Production = MathF.Round(p.Production, 1),
                p.Yield,
                Potency = MathF.Round(p.Potency, 1),
                p.Count,
                Notes = p.Traits.Count > 0 ? string.Join(" ", p.Traits) : "-",
                p.Tooltip,
            }).ToList(),
        };
    }

    private void OnNanoAction(Entity<VgSeedStorageComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "amt" && args.TryGetString("key", out var key) && args.TryGetInt("amount", out var amount))
            OnDispense(ent, key, amount);
    }

    // vg13 Topic() "amt": packets of the line drop out by the machine. 0 dispenses the whole pile.
    private void OnDispense(Entity<VgSeedStorageComponent> ent, string key, int requested)
    {
        var pile = ent.Comp.Piles.FirstOrDefault(p => p.Key == key);
        if (pile == null || pile.Seeds.Count == 0 || !_power.IsPowered(ent.Owner))
            return;

        var amount = requested <= 0 ? pile.Seeds.Count : Math.Min(requested, pile.Seeds.Count);
        var dispensed = 0;
        foreach (var net in pile.Seeds.ToList())
        {
            if (dispensed >= amount)
                break;
            if (TryGetEntity(net, out var seed) && _container.TryRemoveFromContainer(seed.Value))
                dispensed++;
        }

        if (dispensed > 0)
            _audio.PlayPvs(ent.Comp.DispenseSound, ent);
    }
}
