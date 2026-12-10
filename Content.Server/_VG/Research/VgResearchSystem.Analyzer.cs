using System.Linq;
using Content.Shared._VG.Research;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.Containers;

namespace Content.Server._VG.Research;

public sealed partial class VgResearchSystem
{
    /// <summary>vg13 flick("_la"): the loading animation's length.</summary>
    private static readonly TimeSpan AnalyzerLoad = TimeSpan.FromSeconds(1);

    /// <summary>vg13 deconstruct_item() spawn(24).</summary>
    private static readonly TimeSpan AnalyzerProcess = TimeSpan.FromSeconds(2.4);

    private void InitializeAnalyzer()
    {
        SubscribeLocalEvent<VgDestructiveAnalyzerComponent, ComponentInit>((uid, _, _) =>
            _container.EnsureContainer<Container>(uid, VgDestructiveAnalyzerComponent.Container));
        SubscribeLocalEvent<VgDestructiveAnalyzerComponent, InteractUsingEvent>(OnAnalyzerInteractUsing);
        SubscribeLocalEvent<VgDestructiveAnalyzerComponent, ActivateInWorldEvent>(OnAnalyzerActivate);
        SubscribeLocalEvent<VgDestructiveAnalyzerComponent, ComponentShutdown>((uid, comp, _) => MachineUnlinked(uid, comp.Console));
    }

    private EntityUid? LoadedItem(EntityUid analyzer)
    {
        return _container.TryGetContainer(analyzer, VgDestructiveAnalyzerComponent.Container, out var c) && c.ContainedEntities.Count > 0
            ? c.ContainedEntities[0]
            : null;
    }

    /// <summary>vg13 attackby(): an item with an origin tech goes in, if the analyzer is linked, closed and empty.</summary>
    private void OnAnalyzerInteractUsing(Entity<VgDestructiveAnalyzerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var now = _timing.CurTime;
        if (now < ent.Comp.BusyUntil)
        {
            args.Handled = true;
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-machine-busy", ("machine", ent)), null);
            return;
        }

        if (_wires.IsPanelOpen(ent.Owner) || !_power.IsPowered(ent))
            return;

        args.Handled = true;
        if (ent.Comp.Console == null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-machine-unlinked", ("machine", ent)), null);
            return;
        }

        if (LoadedItem(ent) != null)
            return;

        var origin = OriginTech(args.Used);
        if (origin == null || origin.Tech.Count == 0)
        {
            _vgPopup.Self(args.User, Loc.GetString(origin == null ? "vg-rd-analyzer-no-origin" : "vg-rd-analyzer-cannot"), null);
            return;
        }

        if (!_container.Insert(args.Used, _container.GetContainer(ent, VgDestructiveAnalyzerComponent.Container)))
            return;

        _vgPopup.Self(args.User, Loc.GetString("vg-rd-analyzer-added", ("item", args.Used)), null);
        ent.Comp.BusyUntil = now + AnalyzerLoad;
        SetAnalyzerState(ent, "_la");
        Robust.Shared.Timing.Timer.Spawn(AnalyzerLoad, () =>
        {
            if (!Deleted(ent))
                SetAnalyzerState(ent, LoadedItem(ent) != null ? "_l" : "");
            if (ent.Comp.Console is { } console)
                _nano.Update(console);
        });
    }

    /// <summary>vg13 attack_hand(): takes the item out.</summary>
    private void OnAnalyzerActivate(Entity<VgDestructiveAnalyzerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        if (LoadedItem(ent) is not { } item || _wires.IsPanelOpen(ent.Owner) || _timing.CurTime < ent.Comp.BusyUntil)
            return;
        args.Handled = true;
        _container.TryRemoveFromContainer(item);
        _vgPopup.Self(args.User, Loc.GetString("vg-rd-analyzer-removed", ("item", item), ("machine", ent)), null);
        SetAnalyzerState(ent, "");
        if (ent.Comp.Console is { } console)
            _nano.Update(console);
    }

    private void EjectAnalyzerItem(EntityUid? analyzer, EntityUid user)
    {
        if (analyzer is not { } uid || !TryComp<VgDestructiveAnalyzerComponent>(uid, out var comp))
            return;
        if (_timing.CurTime < comp.BusyUntil)
        {
            _vgPopup.Self(user, Loc.GetString("vg-rd-analyzer-busy"), null);
            return;
        }
        if (LoadedItem(uid) is not { } item)
            return;
        _container.TryRemoveFromContainer(item);
        SetAnalyzerState(uid, "");
    }

    private void SetAnalyzerState(EntityUid analyzer, string state)
    {
        _appearance.SetData(analyzer, VgRdMachineVisuals.State, state);
    }

    /// <summary>
    ///     vg13 deconstruct_item(): after 2.4 s the item is destroyed, each of its origin techs raises the console's,
    ///     and its materials go to the linked protolathe (one sheet's worth off a stack).
    /// </summary>
    public void Deconstruct(Entity<VgRdConsoleComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Analyzer is not { } analyzer || !TryComp<VgDestructiveAnalyzerComponent>(analyzer, out var da))
            return;
        var now = _timing.CurTime;
        if (now < da.BusyUntil)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-rd-analyzer-busy"), null);
            return;
        }
        if (LoadedItem(analyzer) == null || ent.Comp.Screen == "locked" || !Working(analyzer) || !_power.IsPowered(ent))
            return;

        da.BusyUntil = now + AnalyzerProcess;
        SetAnalyzerState(analyzer, "_process");
        Busy(ent, "process", (float) AnalyzerProcess.TotalSeconds, "main", () =>
        {
            if (Deleted(analyzer))
                return;
            if (LoadedItem(analyzer) is not { } item)
            {
                if (user != null)
                    _vgPopup.Self(user.Value, Loc.GetString("vg-rd-analyzer-empty"), null);
                return;
            }

            if (OriginTech(item) is { } origin)
            {
                foreach (var (tech, level) in origin.Tech)
                {
                    UpdateTech(ent.Comp.Files, tech, level);
                }
                Refresh(ent.Comp.Files);
                UpdatedResearch(ent);

                var lathe = ent.Comp.Protolathe;
                if (TryComp<StackComponent>(item, out var stack) && _stack.GetCount((item, stack)) > 1)
                {
                    if (lathe != null)
                        _fabricators.AddMaterials(lathe.Value, origin.Materials, 1);
                    _stack.ReduceCount((item, stack), 1);
                }
                else
                {
                    if (lathe != null)
                        _fabricators.AddMaterials(lathe.Value, origin.Materials, 1);
                    QueueDel(item);
                }
            }

            SetAnalyzerState(analyzer, TryComp<StackComponent>(item, out var left) && !TerminatingOrDeleted(item) && left.Count > 0
                ? "_l"
                : "");
        });
    }

    /// <summary>vg13's deconstruction menu: the item's name, origin tech against the console's levels, materials.</summary>
    private object? AnalyzerData(VgRdConsoleComponent comp)
    {
        if (comp.Analyzer is not { } analyzer || LoadedItem(analyzer) is not { } item)
            return null;
        var origin = OriginTech(item);
        return new
        {
            Name = Name(item),
            Tech = origin?.Tech.Select(t => new { Name = TechName(t.Key), Level = t.Value, Current = comp.Files.Level(t.Key) }).ToList(),
            Materials = origin?.Materials.Where(m => m.Value > 0)
                .Select(m => new { Name = _proto.TryIndex(m.Key, out var mat) ? mat.Name : m.Key.Id, Amount = m.Value })
                .ToList(),
        };
    }
}
