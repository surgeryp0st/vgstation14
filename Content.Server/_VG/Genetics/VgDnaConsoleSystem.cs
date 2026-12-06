using System.Linq;
using Content.Server._VG.Medical;
using Content.Server._VG.NanoUI;
using Content.Server.Administration;
using Content.Shared._VG.NanoUI;
using Content.Shared.ActionBlocker;
using Robust.Shared.Player;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13 /obj/machinery/computer/scan_consolenew: the DNA modifier access console. Radiation pulses at the
///     occupant's identity and structural enzyme blocks, three transfer buffers, injectors, data disks and block
///     labels. Everything happens on the server; the window is vg13's NanoUI template
///     (Resources/_VG/NanoUI/dna_modifier.nano).
/// </summary>
public sealed class VgDnaConsoleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private VgDnaScannerSystem _scanner = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgSleeperSystem _sleeper = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private const int MaxRadiationDuration = 20;
    private const int MaxRadiationIntensity = 10;
    private const int BlockSize = 3;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDnaConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDnaConsoleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgDnaConsoleComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgDnaConsoleComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgDnaConsoleComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<VgDataDiskComponent, MapInitEvent>(OnDiskMapInit);
    }

    private void OnMapInit(Entity<VgDnaConsoleComponent> ent, ref MapInitEvent args)
    {
        EnsureLabels(ent.Comp.Labels);
        ent.Comp.InjectorReadyAt = _timing.CurTime + ent.Comp.FirstInjectorDelay;
        _containers.EnsureContainer<ContainerSlot>(ent, VgDnaConsoleComponent.DiskId);
    }

    private static void EnsureLabels(List<VgBlockLabel> labels)
    {
        while (labels.Count < VgDna.SeLength)
            labels.Add(new VgBlockLabel());
    }

    private void OnTerminating(Entity<VgDnaConsoleComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_containers.TryGetContainer(ent, VgDnaConsoleComponent.DiskId, out var disk))
            _containers.EmptyContainer(disk, force: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgDnaConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Pending != null && now >= comp.IrradiatingUntil)
            {
                var pending = comp.Pending;
                comp.Pending = null;
                pending();
                if (Scanner((uid, comp)) is { } scanner)
                    _scanner.SetLocked(scanner, comp.LockState);
                UpdateUi((uid, comp));
            }
        }
    }

    #region Machine

    /// <summary>vg13 findScanner(): a DNA modifier in any of the eight tiles around.</summary>
    public Entity<VgDnaScannerComponent>? Scanner(Entity<VgDnaConsoleComponent> ent)
    {
        if (ent.Comp.Scanner is { } known && TryComp<VgDnaScannerComponent>(known, out var knownComp) &&
            !TerminatingOrDeleted(known))
        {
            return (known, knownComp);
        }

        ent.Comp.Scanner = null;
        foreach (var scanner in _lookup.GetEntitiesInRange<VgDnaScannerComponent>(Transform(ent).Coordinates, 1.5f))
        {
            ent.Comp.Scanner = scanner;
            return scanner;
        }

        return null;
    }

    private EntityUid? Disk(EntityUid console)
    {
        return _containers.TryGetContainer(console, VgDnaConsoleComponent.DiskId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>vg13 attackby(): a data disk goes in.</summary>
    private void OnInteractUsing(Entity<VgDnaConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgDataDiskComponent>(args.Used))
            return;

        args.Handled = true;
        if (Disk(ent) != null)
            return;

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, VgDnaConsoleComponent.DiskId);
        if (!_hands.TryDrop(args.User, args.Used) || !_containers.Insert(args.Used, slot))
            return;

        Chat(args.User, Loc.GetString("vg-dna-console-insert-disk", ("disk", VgHtml.Escape(Name(args.Used)))));
        UpdateUi(ent);
    }

    /// <summary>vg13 contains_husk(): nobody, nothing with DNA, or a husk.</summary>
    private bool NoDna(EntityUid? occupant)
    {
        return occupant == null || !HasComp<VgDnaComponent>(occupant);
    }

    #endregion

    #region Topic

    /// <summary>vg13 Topic(): one link clicked by <paramref name="user"/>.</summary>
    public void Handle(Entity<VgDnaConsoleComponent> ent, EntityUid user, VgDnaConsoleMessage args)
    {
        var comp = ent.Comp;
        if (!_power.IsPowered(ent.Owner) || Scanner(ent) is not { } scanner)
            return;

        // vg13: nothing while it's irradiating someone.
        if (comp.Pending != null)
            return;

        var occupant = _scanner.Occupant(scanner);
        switch (args.Action)
        {
            case VgDnaConsoleAction.SelectMenu:
                comp.Menu = args.A switch { 1 => "se", 2 => "buffer", 3 => "rejuvenators", _ => "ui" };
                break;

            case VgDnaConsoleAction.ToggleLock:
                if (occupant != null)
                    _scanner.SetLocked(scanner, !scanner.Comp.Locked);
                break;

            case VgDnaConsoleAction.PulseRadiation:
                PulseRadiation(ent, scanner, user);
                break;

            case VgDnaConsoleAction.RadiationDuration:
                comp.RadiationDuration = args.A > 0
                    ? Math.Min(comp.RadiationDuration + 2, MaxRadiationDuration)
                    : comp.RadiationDuration > 2 ? comp.RadiationDuration - 2 : comp.RadiationDuration;
                break;

            case VgDnaConsoleAction.RadiationIntensity:
                comp.RadiationIntensity = Math.Clamp(comp.RadiationIntensity + (args.A > 0 ? 1 : -1), 1, MaxRadiationIntensity);
                break;

            case VgDnaConsoleAction.ChangeUITarget:
                // vg13 wraps around from F to 0 and back.
                comp.SelectedUITarget = args.A > 0
                    ? comp.SelectedUITarget < 15 ? comp.SelectedUITarget + 1 : 0
                    : comp.SelectedUITarget > 0 ? comp.SelectedUITarget - 1 : 15;
                break;

            case VgDnaConsoleAction.SelectUIBlock:
                if (args.A is >= 1 and <= VgDna.UiLength)
                    comp.SelectedUIBlock = args.A;
                if (args.B is >= 1 and <= BlockSize)
                    comp.SelectedUISubblock = args.B;
                break;

            case VgDnaConsoleAction.SelectSEBlock:
                if (args.A is >= 1 and <= VgDna.SeLength)
                    comp.SelectedSEBlock = args.A;
                if (args.B is >= 1 and <= BlockSize)
                    comp.SelectedSESubblock = args.B;
                break;

            case VgDnaConsoleAction.PulseUIRadiation:
                PulseUIRadiation(ent, scanner, user);
                break;

            case VgDnaConsoleAction.PulseSERadiation:
                PulseSERadiation(ent, scanner, user);
                break;

            case VgDnaConsoleAction.InjectRejuvenators:
                InjectRejuvenators(scanner, occupant, args.A);
                break;

            case VgDnaConsoleAction.EjectBeaker:
                _scanner.EjectBeaker(scanner);
                break;

            case VgDnaConsoleAction.ChangeBlockLabel:
                ChangeBlockLabel(ent, args.A, args.Text, args.Color);
                break;

            case VgDnaConsoleAction.CopyLabelsFromDisk:
                if (DiskComp(ent) is { } fromDisk)
                {
                    EnsureLabels(fromDisk.Comp.Labels);
                    for (var i = 0; i < VgDna.SeLength; i++)
                        comp.Labels[i] = fromDisk.Comp.Labels[i].Clone();
                }
                break;

            case VgDnaConsoleAction.CopyLabelsToDisk:
                if (DiskComp(ent) is { } toDisk)
                {
                    if (toDisk.Comp.ReadOnly)
                    {
                        Chat(user, Loc.GetString("vg-dna-console-disk-read-only"));
                        break;
                    }

                    BackupLabels(comp, toDisk);
                }
                break;

            case VgDnaConsoleAction.EjectOccupant:
                _scanner.GoOut(scanner);
                break;

            case VgDnaConsoleAction.WipeDisk:
                if (DiskComp(ent) is { } wipe && !wipe.Comp.ReadOnly)
                {
                    wipe.Comp.Record = null;
                    Dirty(wipe);
                }
                break;

            case VgDnaConsoleAction.EjectDisk:
                if (_containers.TryGetContainer(ent, VgDnaConsoleComponent.DiskId, out var diskSlot))
                {
                    var ejected = _containers.EmptyContainer(diskSlot, force: true);
                    foreach (var disk in ejected)
                        _hands.TryPickupAnyHand(user, disk);
                }
                break;

            default:
                BufferOption(ent, scanner, occupant, user, args);
                break;
        }

        UpdateUi(ent);
    }

    /// <summary>vg13 bufferOption hrefs that take a bufferId.</summary>
    private void BufferOption(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner,
        EntityUid? occupant, EntityUid user, VgDnaConsoleMessage args)
    {
        var comp = ent.Comp;
        if (args.A is < 1 or > 3)
            return;

        var index = args.A - 1;
        var buffer = comp.Buffers[index];
        switch (args.Action)
        {
            case VgDnaConsoleAction.SaveUI:
            case VgDnaConsoleAction.SaveUIAndUE:
            case VgDnaConsoleAction.SaveSE:
                if (NoDna(occupant))
                {
                    Chat(user, Loc.GetString("vg-dna-console-no-dna"));
                    return;
                }

                var dna = Comp<VgDnaComponent>(occupant!.Value);
                var (types, name) = args.Action switch
                {
                    VgDnaConsoleAction.SaveUI => (VgDnaBuffer.UI, "Unique Identifier"),
                    VgDnaConsoleAction.SaveUIAndUE => (VgDnaBuffer.UI | VgDnaBuffer.UE, "Unique Identifier + Unique Enzymes"),
                    _ => (VgDnaBuffer.SE, "Structural Enzymes"),
                };
                var record = _genetics.Record(dna, types, name);
                // vg13: the medical record's name, or failing that the name they go by.
                record.RealName = Name(occupant.Value);
                comp.Buffers[index] = record;
                break;

            case VgDnaConsoleAction.Clear:
                comp.Buffers[index] = new VgDnaRecord();
                break;

            case VgDnaConsoleAction.ChangeLabel:
                if (args.Text != null)
                    buffer.Name = args.Text.Length > 26 ? args.Text[..26] : args.Text;
                break;

            case VgDnaConsoleAction.Transfer:
                if (buffer.Empty)
                    return;
                if (NoDna(occupant))
                {
                    Chat(user, Loc.GetString("vg-dna-console-no-dna"));
                    return;
                }

                var copy = buffer.Clone();
                StartPulse(ent, scanner, 2, () =>
                {
                    if (_scanner.Occupant(scanner) is not { } now || !TryComp<VgDnaComponent>(now, out var nowDna))
                        return;

                    _genetics.ApplyRecord((now, nowDna), copy);
                    _radiation.Add(now, _random.Next(1, 11));
                });
                break;

            case VgDnaConsoleAction.CreateInjector:
                CreateInjector(ent, scanner, buffer, args.B);
                break;

            case VgDnaConsoleAction.LoadDisk:
                if (DiskComp(ent) is { Comp.Record: { } stored })
                    comp.Buffers[index] = stored.Clone();
                break;

            case VgDnaConsoleAction.SaveDisk:
                if (DiskComp(ent) is not { } saveDisk || saveDisk.Comp.ReadOnly || buffer.Empty)
                    return;

                saveDisk.Comp.Record = buffer.Clone();
                Dirty(saveDisk);
                _meta.SetEntityName(saveDisk, Loc.GetString("vg-data-disk-named", ("name", buffer.RealName)));
                break;
        }
    }

    private Entity<VgDataDiskComponent>? DiskComp(EntityUid console)
    {
        return Disk(console) is { } disk && TryComp<VgDataDiskComponent>(disk, out var comp) ? (disk, comp) : null;
    }

    #endregion

    #region Radiation

    /// <summary>
    ///     vg13 irradiating: the scanner locks for the pulse's duration and the console takes nothing; then the pulse
    ///     lands and the lock goes back as it was.
    /// </summary>
    private void StartPulse(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner, int seconds, Action then)
    {
        ent.Comp.IrradiatingUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        ent.Comp.LockState = scanner.Comp.Locked;
        ent.Comp.Pending = then;
        _scanner.SetLocked(scanner, true);
    }

    /// <summary>vg13 pulse_radiation(): a random mutation, usually a bad one.</summary>
    private void PulseRadiation(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner, EntityUid user)
    {
        if (_scanner.Occupant(scanner) is not { } occupant)
            return;

        if (NoDna(occupant))
        {
            Chat(user, Loc.GetString("vg-dna-console-no-dna"));
            return;
        }

        var intensity = ent.Comp.RadiationIntensity;
        var duration = ent.Comp.RadiationDuration;
        StartPulse(ent, scanner, duration, () =>
        {
            if (_scanner.Occupant(scanner) is not { } now || !TryComp<VgDnaComponent>(now, out var dna))
                return;

            Entity<VgDnaComponent> target = (now, dna);
            if (_random.Prob(0.95f))
            {
                if (_random.Prob(0.75f))
                    _genetics.RandMutBad(target);
                else
                    RandMutIdentity(target);
            }
            else
            {
                if (_random.Prob(0.95f))
                    _genetics.RandMutGood(target);
                else
                    RandMutIdentity(target);
            }

            _radiation.Add(now, intensity * 3 + duration * 3);
        });
    }

    /// <summary>
    ///     vg13 pulseUIRadiation: the selected identity digit pulled towards the target digit, or, if the pulse
    ///     misses, a bad gene or a random identity change.
    /// </summary>
    private void PulseUIRadiation(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner, EntityUid user)
    {
        if (NoDna(_scanner.Occupant(scanner)))
        {
            Chat(user, Loc.GetString("vg-dna-console-no-dna"));
            return;
        }

        var comp = ent.Comp;
        var (block, subblock, target) = (comp.SelectedUIBlock, comp.SelectedUISubblock, comp.SelectedUITarget);
        var (intensity, duration) = (comp.RadiationIntensity, comp.RadiationDuration);
        StartPulse(ent, scanner, duration, () =>
        {
            if (_scanner.Occupant(scanner) is not { } now || !TryComp<VgDnaComponent>(now, out var dna))
                return;

            Entity<VgDnaComponent> mob = (now, dna);
            if (_random.Prob(Math.Min(1f, (80 + duration / 2f) / 100f)))
            {
                var digit = _genetics.MiniScrambleTarget(target, intensity, duration);
                _genetics.SetUIValue(mob, block, VgGeneticsSystem.SetSubBlock(_genetics.GetUIValue(dna, block), subblock, digit));
                _genetics.UpdateAppearance(mob);
                _radiation.Add(now, intensity + duration);
            }
            else
            {
                if (_random.Prob((20 + intensity) / 100f))
                {
                    _genetics.RandMutBad(mob);
                    _genetics.DomutCheck(mob);
                }
                else
                {
                    RandMutIdentity(mob);
                }

                _radiation.Add(now, intensity * 2 + duration);
            }
        });
    }

    /// <summary>
    ///     vg13 pulseSERadiation: the selected structural enzyme digit scrambled (now and then the block next to it
    ///     instead), then a mutation check; a miss gives a bad gene or an identity change.
    /// </summary>
    private void PulseSERadiation(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner, EntityUid user)
    {
        if (NoDna(_scanner.Occupant(scanner)))
        {
            Chat(user, Loc.GetString("vg-dna-console-no-dna"));
            return;
        }

        var comp = ent.Comp;
        var (block, subblock) = (comp.SelectedSEBlock, comp.SelectedSESubblock);
        var (intensity, duration) = (comp.RadiationIntensity, comp.RadiationDuration);
        StartPulse(ent, scanner, duration, () =>
        {
            if (_scanner.Occupant(scanner) is not { } now || !TryComp<VgDnaComponent>(now, out var dna))
                return;

            Entity<VgDnaComponent> mob = (now, dna);
            if (_random.Prob(Math.Min(1f, (80 + duration / 2f) / 100f)))
            {
                var digit = _genetics.MiniScramble(VgGeneticsSystem.GetSubBlock(_genetics.GetSEValue(dna, block), subblock),
                    intensity, duration);

                var realBlock = block;
                if (_random.Prob(0.2f))
                {
                    if (block > 1 && block < VgDna.SeLength / 2f)
                        realBlock++;
                    else if (block > VgDna.SeLength / 2f && block < VgDna.SeLength)
                        realBlock--;
                }

                _genetics.SetSEValue(mob, realBlock,
                    VgGeneticsSystem.SetSubBlock(_genetics.GetSEValue(dna, realBlock), subblock, digit));
                _radiation.Add(now, intensity + duration);
                _genetics.DomutCheck(mob);
            }
            else
            {
                _radiation.Add(now, intensity * 2 + duration);
                if (_random.Prob((80 - duration) / 100f))
                {
                    _genetics.RandMutBad(mob);
                    _genetics.DomutCheck(mob);
                }
                else
                {
                    RandMutIdentity(mob);
                }
            }
        });
    }

    private void RandMutIdentity(Entity<VgDnaComponent> mob)
    {
        _genetics.RandMutIdentity(mob);
        _genetics.UpdateAppearance(mob);
    }

    #endregion

    #region Buffers, injectors, labels, rejuvenators

    /// <summary>
    ///     vg13 createInjector: the whole buffer, or one block of it, in an injector on the console's tile. Then the
    ///     scanner's injector cooldown.
    /// </summary>
    private void CreateInjector(Entity<VgDnaConsoleComponent> ent, Entity<VgDnaScannerComponent> scanner,
        VgDnaRecord buffer, int block)
    {
        if (buffer.Empty || _timing.CurTime < ent.Comp.InjectorReadyAt)
            return;

        if (block < 0 || block > buffer.Blocks.Count)
            return;

        var injector = Spawn(ent.Comp.Injector, Transform(ent).Coordinates);
        var comp = EnsureComp<VgDnaInjectorComponent>(injector);
        comp.Record = buffer.Clone();
        comp.Block = block;

        var name = $"{Name(injector)} ({buffer.Name})";
        if (block > 0)
            name += $" (Block {block})";
        _meta.SetEntityName(injector, name);

        ent.Comp.InjectorReadyAt = _timing.CurTime + scanner.Comp.InjectorCooldown;
    }

    /// <summary>vg13 changeBlockLabel: a label and colour for an SE block, backed up to a writable disk.</summary>
    private void ChangeBlockLabel(Entity<VgDnaConsoleComponent> ent, int block, string? text, Color? color)
    {
        if (block is < 1 or > VgDna.SeLength)
            return;

        EnsureLabels(ent.Comp.Labels);
        var label = ent.Comp.Labels[block - 1];
        if (!string.IsNullOrEmpty(text))
            label.Name = text.Length > 26 ? text[..26] : text;
        if (color != null)
            label.Color = color.Value;

        if (DiskComp(ent) is { } disk && !disk.Comp.ReadOnly)
            BackupLabels(ent.Comp, disk);
    }

    private void BackupLabels(VgDnaConsoleComponent comp, Entity<VgDataDiskComponent> disk)
    {
        disk.Comp.Labels = comp.Labels.Select(l => l.Clone()).ToList();
        Dirty(disk);
    }

    /// <summary>vg13 injectRejuvenators: up to 50 units of the beaker, rounded to 5, into the occupant.</summary>
    private void InjectRejuvenators(Entity<VgDnaScannerComponent> scanner, EntityUid? occupant, int amount)
    {
        if (occupant == null || _scanner.Beaker(scanner) is not { } beaker ||
            !_solutions.TryGetFitsInDispenser(beaker, out var soln, out _))
        {
            return;
        }

        amount = Math.Clamp((int) MathF.Round(amount / 5f) * 5, 0, 50);
        if (amount == 0)
            return;

        var split = _solutions.SplitSolution(soln.Value, amount);
        _bloodstream.TryAddToBloodstream(occupant.Value, split);
    }

    #endregion

    #region Disks

    /// <summary>The premade disks (vg13 demo and monkey disks) fill their record in.</summary>
    private void OnDiskMapInit(Entity<VgDataDiskComponent> ent, ref MapInitEvent args)
    {
        EnsureLabels(ent.Comp.Labels);
        if (ent.Comp.Record != null)
            return;

        if (ent.Comp.PresetUI is { } ui)
        {
            var name = Loc.GetString("vg-data-disk-demo-name");
            ent.Comp.Record = new VgDnaRecord
            {
                Types = VgDnaBuffer.UI | VgDnaBuffer.UE,
                UI = new List<int>(ui),
                RealName = name,
                UniqueEnzymes = VgGeneticsSystem.Md5(name),
            };
        }
        else if (ent.Comp.PresetSE is { } se)
        {
            var blocks = new List<int>(se);
            while (blocks.Count < VgDna.SeLength)
                blocks.Add(_random.Next(1, 1025));

            ent.Comp.Record = new VgDnaRecord { Types = VgDnaBuffer.SE, SE = blocks, RealName = "Mr. Muggles" };
            if (ent.Comp.PresetMonkey && _genetics.GetBlock("MONKEY") is > 0 and var monkey)
                blocks[monkey - 1] = _random.Next(0xDAC, VgDna.MaxValue + 1);
        }

        Dirty(ent);
    }

    #endregion

    #region UI

    /// <summary>vg13 nanomanager.update_uis(src).</summary>
    public void UpdateUi(Entity<VgDnaConsoleComponent> ent) => _nano.Update(ent);

    /// <summary>vg13 GetData(): a buffer or disk record as the template reads it.</summary>
    private static Dictionary<string, object?> RecordData(VgDnaRecord? record)
    {
        if (record == null || record.Empty)
            return new() { ["data"] = null, ["owner"] = null, ["label"] = null, ["type"] = null, ["ue"] = false };

        return new()
        {
            ["data"] = true,
            ["owner"] = record.RealName,
            ["label"] = record.Name,
            ["type"] = (record.Types & VgDnaBuffer.UI) != 0 ? "ui" : "se",
            ["ue"] = (record.Types & VgDnaBuffer.UE) == VgDnaBuffer.UE,
        };
    }

    /// <summary>vg13 displayDNABlocks()' input: each block's number, hex digits and (SE) label.</summary>
    private static List<Dictionary<string, object?>> Blocks(List<int> values, List<VgBlockLabel>? labels)
    {
        var blocks = new List<Dictionary<string, object?>>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            var block = new Dictionary<string, object?>
            {
                ["block"] = i + 1,
                ["digits"] = VgDna.Encode(values[i]).Select(c => c.ToString()).ToList(),
            };
            if (labels != null && i < labels.Count)
            {
                block["label"] = labels[i].Name;
                block["color"] = labels[i].Color.ToHexNoAlpha();
            }
            blocks.Add(block);
        }
        return blocks;
    }

    /// <summary>vg13 ui_interact()'s data, with vg13's field names.</summary>
    private void OnNanoData(Entity<VgDnaConsoleComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        EnsureLabels(comp.Labels);
        var disk = DiskComp(ent);
        var scanner = Scanner(ent);

        var data = new Dictionary<string, object?>
        {
            ["selectedMenuKey"] = comp.Menu,
            ["locked"] = scanner?.Comp.Locked ?? false,
            ["hasOccupant"] = false,
            ["isInjectorReady"] = _timing.CurTime >= comp.InjectorReadyAt,
            ["hasDisk"] = disk != null,
            ["isDiskProtected"] = disk?.Comp.ReadOnly ?? false,
            ["disk"] = RecordData(disk?.Comp.Record),
            ["buffers"] = comp.Buffers.Select(RecordData).ToList(),
            ["radiationIntensity"] = comp.RadiationIntensity,
            ["radiationDuration"] = comp.RadiationDuration,
            ["irradiating"] = comp.Pending != null
                ? Math.Max(1, (int) Math.Ceiling((comp.IrradiatingUntil - _timing.CurTime).TotalSeconds))
                : 0,
            ["dnaBlockSize"] = BlockSize,
            ["selectedUIBlock"] = comp.SelectedUIBlock,
            ["selectedUISubBlock"] = comp.SelectedUISubblock,
            ["selectedSEBlock"] = comp.SelectedSEBlock,
            ["selectedSESubBlock"] = comp.SelectedSESubblock,
            ["selectedUITarget"] = comp.SelectedUITarget,
            ["selectedUITargetHex"] = comp.SelectedUITarget.ToString("X"),
            ["isBeakerLoaded"] = false,
            ["beakerLabel"] = null,
            ["beakerVolume"] = 0f,
        };

        var occupantData = new Dictionary<string, object?> { ["name"] = null };
        if (scanner != null)
        {
            if (_scanner.Beaker(scanner.Value) is { } beaker)
            {
                data["isBeakerLoaded"] = true;
                data["beakerLabel"] = Name(beaker);
                if (_solutions.TryGetFitsInDispenser(beaker, out _, out var solution))
                    data["beakerVolume"] = solution.Volume.Float();
            }

            if (_scanner.Occupant(scanner.Value) is { } occupant)
            {
                data["hasOccupant"] = true;
                occupantData["name"] = Name(occupant);
                occupantData["stat"] = _mobState.IsDead(occupant) ? 2
                    : _mobState.IsCritical(occupant) || _status.IsParalysed(occupant) || _status.IsAsleep(occupant) ? 1
                    : 0;
                occupantData["health"] = _sleeper.Health(occupant);
                occupantData["maxHealth"] = 100;
                occupantData["minHealth"] = -100; // vg13 config.health_threshold_dead
                occupantData["radiationLevel"] = CompOrNull<VgRadiationComponent>(occupant)?.Radiation ?? 0;
                if (TryComp<VgDnaComponent>(occupant, out var dna) && dna.UI.Count > 0 && dna.SE.Count > 0)
                {
                    occupantData["isViableSubject"] = true;
                    occupantData["uniqueEnzymes"] = dna.UniqueEnzymes;
                    occupantData["uniqueIdentity"] = Blocks(dna.UI, null);
                    occupantData["structuralEnzymes"] = Blocks(dna.SE, comp.Labels);
                }
            }
        }
        data["occupant"] = occupantData;

        args.Data = data;
    }

    /// <summary>vg13 Topic(): the template's links, turned into console actions.</summary>
    private void OnNanoAction(Entity<VgDnaConsoleComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        args.TryGetInt("value", out var value);
        switch (args.Action)
        {
            case "selectMenuKey" when args.TryGetString("key", out var key):
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.SelectMenu,
                    key switch { "se" => 1, "buffer" => 2, "rejuvenators" => 3, _ => 0 }));
                break;
            case "toggleLock":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.ToggleLock));
                break;
            case "pulseRadiation":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.PulseRadiation));
                break;
            case "radiationDuration":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.RadiationDuration, value));
                break;
            case "radiationIntensity":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.RadiationIntensity, value));
                break;
            case "changeUITarget":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.ChangeUITarget, value));
                break;
            case "selectUIBlock" or "selectSEBlock"
                when args.TryGetInt("block", out var block) && args.TryGetInt("subblock", out var sub):
                Handle(ent, user, new VgDnaConsoleMessage(
                    args.Action == "selectUIBlock" ? VgDnaConsoleAction.SelectUIBlock : VgDnaConsoleAction.SelectSEBlock,
                    block, sub));
                break;
            case "pulseUIRadiation":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.PulseUIRadiation));
                break;
            case "pulseSERadiation":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.PulseSERadiation));
                break;
            case "injectRejuvenators" when args.TryGetInt("amount", out var amount):
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.InjectRejuvenators, amount));
                break;
            case "ejectBeaker":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.EjectBeaker));
                break;
            case "changeBlockLabel" when args.TryGetInt("block", out var labelBlock):
                PromptBlockLabel(ent, user, labelBlock);
                break;
            case "copyLabelsFromDisk":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CopyLabelsFromDisk));
                break;
            case "copyLabelsToDisk":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CopyLabelsToDisk));
                break;
            case "ejectOccupant":
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.EjectOccupant));
                break;
            case "bufferOption" when args.TryGetString("option", out var option):
                args.TryGetInt("id", out var id);
                BufferTopic(ent, user, option, id, args.TryGetInt("block", out var blockInjector) && blockInjector == 1);
                break;
        }
    }

    /// <summary>vg13 bufferOption hrefs.</summary>
    private void BufferTopic(Entity<VgDnaConsoleComponent> ent, EntityUid user, string option, int id, bool blockInjector)
    {
        VgDnaConsoleAction? action = option switch
        {
            "saveUI" => VgDnaConsoleAction.SaveUI,
            "saveUIAndUE" => VgDnaConsoleAction.SaveUIAndUE,
            "saveSE" => VgDnaConsoleAction.SaveSE,
            "clear" => VgDnaConsoleAction.Clear,
            "transfer" => VgDnaConsoleAction.Transfer,
            "loadDisk" => VgDnaConsoleAction.LoadDisk,
            "saveDisk" => VgDnaConsoleAction.SaveDisk,
            "wipeDisk" => VgDnaConsoleAction.WipeDisk,
            "ejectDisk" => VgDnaConsoleAction.EjectDisk,
            _ => null,
        };
        if (action != null)
        {
            Handle(ent, user, new VgDnaConsoleMessage(action.Value, id));
            return;
        }

        if (id is < 1 or > 3)
            return;

        switch (option)
        {
            case "changeLabel":
                Prompt<string>(ent, user, Loc.GetString("vg-dna-console-new-label"), text =>
                    Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.ChangeLabel, id, text: text.Trim())));
                break;
            case "createInjector" when !blockInjector:
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CreateInjector, id));
                break;
            case "createInjector":
                // vg13: input("Select Block") from the buffer's blocks.
                var count = ent.Comp.Buffers[id - 1].Blocks.Count;
                if (count == 0)
                    return;
                Prompt<int>(ent, user, Loc.GetString("vg-dna-console-select-block-prompt", ("max", count)), block =>
                {
                    if (block >= 1 && block <= count)
                        Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CreateInjector, id, block));
                });
                break;
        }
    }

    /// <summary>vg13 changeBlockLabel: input() a new label, then a colour (#rrggbb here).</summary>
    private void PromptBlockLabel(Entity<VgDnaConsoleComponent> ent, EntityUid user, int block)
    {
        if (block is < 1 or > VgDna.SeLength || !TryComp<ActorComponent>(user, out var actor))
            return;

        _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("vg-dna-console-edit-label-title"),
            Loc.GetString("vg-dna-console-new-label"), Loc.GetString("vg-dna-console-label-color"),
            (string text, string color) =>
            {
                if (!StillUsing(ent, user))
                    return;
                Color? parsed = Color.TryFromHex(color.Trim(), out var hex) ? hex.WithAlpha(1f) : null;
                Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.ChangeBlockLabel, block,
                    text: text.Trim(), color: parsed));
            });
    }

    /// <summary>vg13 input(): a server-side prompt; the answer is dropped if they walked off meanwhile.</summary>
    private void Prompt<T>(Entity<VgDnaConsoleComponent> ent, EntityUid user, string prompt, Action<T> then)
    {
        if (!TryComp<ActorComponent>(user, out var actor))
            return;

        _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("vg-dna-console-edit-label-title"), prompt, (T value) =>
        {
            if (StillUsing(ent, user))
                then(value);
        });
    }

    /// <summary>vg13 after input(): Adjacent(usr) and not incapacitated, or the answer is dropped.</summary>
    private bool StillUsing(Entity<VgDnaConsoleComponent> ent, EntityUid user)
    {
        return !TerminatingOrDeleted(ent) && _actionBlocker.CanInteract(user, ent) &&
               _interaction.InRangeUnobstructed(user, ent.Owner);
    }

    #endregion

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }
}
