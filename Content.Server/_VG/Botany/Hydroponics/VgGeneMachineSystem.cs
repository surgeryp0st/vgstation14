using System.Linq;
using Content.Server._VG.NanoUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 seed_machines.dm: the lysis-isolation centrifuge and the bioballistic delivery system, and flora data disks.
/// </summary>
public sealed class VgGeneMachineSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgGrownSystem _grown = default!;
    [Dependency] private VgHydroTraySystem _tray = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGeneMachineComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgGeneMachineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgGeneMachineComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgGeneMachineComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgGeneMachineComponent, VgNanoActionEvent>(OnNanoAction);

        SubscribeLocalEvent<VgFloraDiskComponent, ExaminedEvent>(OnDiskExamined);
        SubscribeLocalEvent<VgFloraDiskComponent, GetVerbsEvent<Verb>>(OnDiskVerbs);
    }

    private void OnInit(Entity<VgGeneMachineComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.SeedContainer);
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.DiskContainer);
    }

    private EntityUid? Seed(Entity<VgGeneMachineComponent> ent) =>
        _container.TryGetContainer(ent, ent.Comp.SeedContainer, out var c) ? c.ContainedEntities.Cast<EntityUid?>().FirstOrDefault() : null;

    private EntityUid? Disk(Entity<VgGeneMachineComponent> ent) =>
        _container.TryGetContainer(ent, ent.Comp.DiskContainer, out var c) ? c.ContainedEntities.Cast<EntityUid?>().FirstOrDefault() : null;

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, VgChatFormat.Wrap(key, args), null);
    }

    private void Visible(EntityUid uid, string key, params (string, object)[] args)
    {
        _vgPopup.Visible(uid, VgChatFormat.Wrap(key, args), null, null);
    }

    // ------------------------------------------------------------------ attackby()

    private void OnInteractUsing(Entity<VgGeneMachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;
        if (TryComp<VgSeedPacketComponent>(used, out var packet))
        {
            args.Handled = true;
            if (Seed(ent) != null)
            {
                Self(user, "vg-gene-machine-seed-loaded");
                return;
            }

            if (_grown.GetSeed(packet) is { Immutable: > 0 })
            {
                Self(user, "vg-gene-machine-seed-incompatible");
                return;
            }

            if (_container.Insert(used, _container.GetContainer(ent, ent.Comp.SeedContainer)))
                Self(user, "vg-gene-machine-load", ("item", used), ("machine", ent.Owner));
            UpdateUi(ent);
            return;
        }

        if (TryComp<VgFloraDiskComponent>(used, out var disk))
        {
            args.Handled = true;
            if (Disk(ent) != null)
            {
                Self(user, "vg-gene-machine-disk-loaded");
                return;
            }

            // vg13 disk_needs_genes: the delivery system takes a disk with genes, the centrifuge a blank one.
            var needsGenes = ent.Comp.Kind == VgGeneMachineKind.Editor;
            if (disk.Genes.Count > 0 && !needsGenes)
            {
                Self(user, "vg-gene-machine-disk-full");
                return;
            }

            if (disk.Genes.Count == 0 && needsGenes)
            {
                Self(user, "vg-gene-machine-disk-empty");
                return;
            }

            if (_container.Insert(used, _container.GetContainer(ent, ent.Comp.DiskContainer)))
                Self(user, "vg-gene-machine-load", ("item", used), ("machine", ent.Owner));
            UpdateUi(ent);
        }
    }

    /// <summary>vg13 conveyor_act(): a mutable seed packet or a suitable disk on the belt loads into an empty slot.</summary>
    private void OnConveyorAct(Entity<VgGeneMachineComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (TryComp<VgSeedPacketComponent>(args.Item, out var packet))
        {
            if (Seed(ent) != null || _grown.GetSeed(packet) is { Immutable: > 0 })
                return;
            args.Handled = _container.Insert(args.Item, _container.GetContainer(ent, ent.Comp.SeedContainer));
            UpdateUi(ent);
            return;
        }

        if (TryComp<VgFloraDiskComponent>(args.Item, out var disk))
        {
            var needsGenes = ent.Comp.Kind == VgGeneMachineKind.Editor;
            if (Disk(ent) != null || (disk.Genes.Count > 0) != needsGenes)
                return;
            args.Handled = _container.Insert(args.Item, _container.GetContainer(ent, ent.Comp.DiskContainer));
            UpdateUi(ent);
        }
    }

    // ------------------------------------------------------------------ Topic()

    /// <summary>The window works only when the machine is powered and isn't busy (vg13 nanoui greys it out).</summary>
    private bool Ready(Entity<VgGeneMachineComponent> ent) => !ent.Comp.Active && _power.IsPowered(ent);

    private void Drop(Entity<VgGeneMachineComponent> ent, EntityUid item)
    {
        _container.TryRemoveFromContainer(item);
        _xform.SetCoordinates(item, Transform(ent).Coordinates);
    }

    private void OnEjectPacket(Entity<VgGeneMachineComponent> ent)
    {
        if (ent.Comp.Active || Seed(ent) is not { } seed)
            return;

        Drop(ent, seed);
        if (TryComp<VgSeedPacketComponent>(seed, out var packet))
        {
            // vg13: a line the delivery system made gets its variety number as it leaves.
            if (packet.Data is { } data)
                _tray.RegisterLine(data);
            _grown.UpdatePacket((seed, packet));
        }

        Visible(ent, "vg-gene-machine-spit", ("machine", ent.Owner), ("item", seed));
        UpdateUi(ent);
    }

    private void OnEjectDisk(Entity<VgGeneMachineComponent> ent)
    {
        if (ent.Comp.Active || Disk(ent) is not { } disk)
            return;

        Drop(ent, disk);
        Visible(ent, "vg-gene-machine-spit", ("machine", ent.Owner), ("item", disk));
        UpdateUi(ent);
    }

    private void Start(Entity<VgGeneMachineComponent> ent, TimeSpan time)
    {
        ent.Comp.Active = true;
        ent.Comp.FinishAt = _timing.CurTime + time / MathF.Max(ent.Comp.TimeCoeff, 0.01f);
    }

    /// <summary>vg13 extractor scan_genome: the packet goes into the buffer and is destroyed.</summary>
    private void OnScan(Entity<VgGeneMachineComponent> ent)
    {
        if (ent.Comp.Kind != VgGeneMachineKind.Extractor || !Ready(ent) || Seed(ent) is not { } seed)
            return;

        Start(ent, ent.Comp.ActionTime);
        if (TryComp<VgSeedPacketComponent>(seed, out var packet) && _grown.GetSeed(packet) is { } data)
            ent.Comp.Genetics = data.Clone();
        QueueDel(seed);
        _container.TryRemoveFromContainer(seed);
        UpdateUi(ent);
    }

    /// <summary>vg13 extractor get_gene: copies a gene group from the buffer onto the disk, which comes out after.</summary>
    private void OnGetGene(Entity<VgGeneMachineComponent> ent, VgPlantGene geneId)
    {
        if (ent.Comp.Kind != VgGeneMachineKind.Extractor || !Ready(ent) || ent.Comp.Genetics is not { } genetics ||
            Disk(ent) is not { } diskUid || !TryComp<VgFloraDiskComponent>(diskUid, out var disk))
            return;

        Start(ent, ent.Comp.ActionTime);
        disk.Genes.Add(VgPlantGenes.Get(genetics, geneId));
        disk.GeneSource = SourceName(genetics);

        var gene = Loc.GetString($"vg-gene-{geneId.ToString().ToLowerInvariant()}");
        _meta.SetEntityName(diskUid, Loc.GetString("vg-flora-disk-name-gene", ("name", Name(diskUid)), ("gene", gene), ("uid", genetics.Uid)));
        _meta.SetEntityDescription(diskUid, Loc.GetString("vg-flora-disk-desc-gene", ("desc", Description(diskUid)), ("gene", gene), ("plant", genetics.DisplayName)));
        ent.Comp.EjectDisk = true;
        UpdateUi(ent);
    }

    private void OnClearBuffer(Entity<VgGeneMachineComponent> ent)
    {
        if (!Ready(ent))
            return;
        ent.Comp.Genetics = null;
        UpdateUi(ent);
    }

    /// <summary>vg13 editor apply_gene: fires the disk's genes into the packet's line, made its own modified line first.</summary>
    private void OnApply(Entity<VgGeneMachineComponent> ent)
    {
        if (ent.Comp.Kind != VgGeneMachineKind.Editor || !Ready(ent) ||
            Disk(ent) is not { } diskUid || !TryComp<VgFloraDiskComponent>(diskUid, out var disk) ||
            Seed(ent) is not { } seedUid || !TryComp<VgSeedPacketComponent>(seedUid, out var packet) ||
            _grown.GetSeed(packet) is not { } line)
            return;

        var comp = ent.Comp;
        // vg13: splicing takes (50 - 1.5n) × n deciseconds for n splices, a purge 5 s.
        var n = comp.TimesToSplice;
        Start(ent, comp.Mode == VgGeneGunMode.Splice ? TimeSpan.FromSeconds((50f - n - n / 2f) * n / 10f) : comp.ActionTime);

        // A registered line (a roundstart one, or one with its variety number) diverges into a new modified line.
        if (packet.Data == null || line.Roundstart || line.Uid != 0)
        {
            packet.Data = VgHydroTraySystem.Diverge(line, 1);
            packet.Seed = null;
            line = packet.Data;
        }

        if (_random.Prob(packet.Modified / 100f))
        {
            comp.Failed = true;
            packet.Modified = 101;
        }

        foreach (var gene in disk.Genes)
        {
            var times = comp.Mode == VgGeneGunMode.Splice ? n : 1;
            for (var i = 0; i < times; i++)
                VgPlantGenes.Apply(line, gene, comp.Mode, _random);
        }

        _grown.UpdatePacket((seedUid, packet));
        UpdateUi(ent);
    }

    private void OnToggleMode(Entity<VgGeneMachineComponent> ent)
    {
        if (ent.Comp.Kind != VgGeneMachineKind.Editor || ent.Comp.Active)
            return;
        ent.Comp.Mode = ent.Comp.Mode == VgGeneGunMode.Splice ? VgGeneGunMode.Purge : VgGeneGunMode.Splice;
        UpdateUi(ent);
    }

    private void OnSpliceAmount(Entity<VgGeneMachineComponent> ent, int amount)
    {
        if (ent.Comp.Kind != VgGeneMachineKind.Editor || ent.Comp.Active)
            return;
        ent.Comp.TimesToSplice = Math.Clamp(amount, 1, 10);
        UpdateUi(ent);
    }

    // ------------------------------------------------------------------ process() and finished_task()

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgGeneMachineComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Active && now >= comp.FinishAt)
                Finish((uid, comp));
        }
    }

    private void Finish(Entity<VgGeneMachineComponent> ent)
    {
        var comp = ent.Comp;
        comp.Active = false;
        if (comp.Failed)
        {
            comp.Failed = false;
            Visible(ent, "vg-gene-machine-unhappy", ("machine", ent.Owner));
            _audio.PlayPvs(comp.UnhappySound, ent);
        }
        else
        {
            Visible(ent, "vg-gene-machine-happy", ("machine", ent.Owner));
            _audio.PlayPvs(comp.HappySound, ent);
        }

        if (comp.EjectDisk)
        {
            comp.EjectDisk = false;
            if (Disk(ent) is { } disk)
            {
                Drop(ent, disk);
                Visible(ent, "vg-gene-machine-spit", ("machine", ent.Owner), ("item", disk));
                _audio.PlayPvs(comp.EjectSound, ent);
            }
        }

        UpdateUi(ent);
    }

    // ------------------------------------------------------------------ ui_interact()

    private string SourceName(VgSeedData seed) =>
        seed.Roundstart ? seed.DisplayName : Loc.GetString("vg-gene-machine-variety", ("plant", seed.DisplayName), ("uid", seed.Uid));

    public void UpdateUi(Entity<VgGeneMachineComponent> ent) => _nano.Update(ent);

    /// <summary>vg13 ui_interact(): botany_isolator.tmpl's and botany_editor.tmpl's data.</summary>
    private void OnNanoData(Entity<VgGeneMachineComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        var disk = Disk(ent) is { } d && TryComp<VgFloraDiskComponent>(d, out var dc) ? dc : null;
        var extractor = comp.Kind == VgGeneMachineKind.Extractor;
        args.Data = new
        {
            Activity = comp.Active,
            Loaded = Seed(ent) is { } seed ? Name(seed) : null,
            Disk = extractor ? disk != null : disk is { Genes.Count: > 0 },
            HasGenetics = comp.Genetics != null,
            SourceName = extractor
                ? comp.Genetics is { } g ? SourceName(g) : null
                : disk?.GeneSource,
            Locus = extractor || disk == null
                ? null
                : string.Join(", ", disk.Genes.Select(x => Loc.GetString($"vg-gene-{x.Gene.ToString().ToLowerInvariant()}"))),
            GeneTags = Enum.GetValues<VgPlantGene>()
                .Select(x => new { Id = x.ToString(), Tag = Loc.GetString($"vg-gene-{x.ToString().ToLowerInvariant()}") })
                .ToList(),
            Splice = comp.Mode == VgGeneGunMode.Splice,
            TimesToSplice = comp.TimesToSplice,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgGeneMachineComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "eject_packet":
                OnEjectPacket(ent);
                break;
            case "eject_disk":
                OnEjectDisk(ent);
                break;
            case "scan_genome":
                OnScan(ent);
                break;
            case "get_gene" when args.TryGetString("gene", out var gene) && Enum.TryParse<VgPlantGene>(gene, out var id):
                OnGetGene(ent, id);
                break;
            case "clear_buffer":
                OnClearBuffer(ent);
                break;
            case "apply_gene":
                OnApply(ent);
                break;
            case "toggle_mode":
                OnToggleMode(ent);
                break;
            case "splice_amount" when args.TryGetInt("value", out var amount):
                OnSpliceAmount(ent, amount);
                break;
        }
    }

    // ------------------------------------------------------------------ flora data disks

    private void OnDiskExamined(Entity<VgFloraDiskComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Genes.Count > 0)
            args.PushMarkup(Loc.GetString("vg-flora-disk-examine", ("source", ent.Comp.GeneSource)));
    }

    /// <summary>vg13 attack_self(): wiping the disk.</summary>
    private void OnDiskVerbs(Entity<VgFloraDiskComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Genes.Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-flora-disk-wipe-verb"),
            Act = () => Wipe(ent, user),
        });
    }

    public void Wipe(Entity<VgFloraDiskComponent> ent, EntityUid? user)
    {
        ent.Comp.Genes.Clear();
        ent.Comp.GeneSource = "unknown";
        if (Prototype(ent) is { } proto)
        {
            _meta.SetEntityName(ent, proto.Name);
            _meta.SetEntityDescription(ent, proto.Description);
        }

        if (user != null)
            Self(user.Value, "vg-flora-disk-wiped");
    }
}
