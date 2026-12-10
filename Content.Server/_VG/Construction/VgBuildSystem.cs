using System.Linq;
using Content.Server._VG.DoAfter;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Stacks;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's /datum/construction/reversible (code/datums/helper_datums/construction_datum.dm) for anything with a
///     <see cref="VgBuildComponent"/>: parts in any order, then stages forward and back, each step a tool, a stack or
///     an item. The steps are data (<see cref="VgBuildPrototype"/>); what a step does with what it's given is here.
/// </summary>
public sealed class VgBuildSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private VgDoAfterSystem _vgDoAfter = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>
    ///     vg13 welders hold 20 units of fuel, ours 100: a step's vg13 fuel units are worth this many of ours.
    /// </summary>
    private const int FuelScale = 5;

    private static readonly SoundSpecifier PartSound = new SoundPathSpecifier("/Audio/_VG/items/deconstruct.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBuildComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgBuildComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBuildComponent, ExaminedEvent>(OnExamined);
    }

    private VgBuildPrototype? Proto(Entity<VgBuildComponent> ent)
    {
        if (_proto.TryIndex(ent.Comp.Build, out var proto))
            return proto;
        Log.Error($"{ToPrettyString(ent)} has a build that doesn't exist: {ent.Comp.Build}");
        return null;
    }

    private static bool PartsDone(VgBuildComponent comp, VgBuildPrototype proto)
    {
        return comp.Parts.Count >= proto.Parts.Count;
    }

    private void OnMapInit(Entity<VgBuildComponent> ent, ref MapInitEvent args)
    {
        if (Proto(ent) is { } proto)
            UpdateLook(ent, proto);
    }

    #region Steps

    private void OnInteractUsing(Entity<VgBuildComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || Proto(ent) is not { } proto)
            return;

        if (ent.Comp.Busy)
        {
            args.Handled = true;
            return;
        }

        if (!PartsDone(ent.Comp, proto))
        {
            args.Handled = TryAddPart(ent, proto, args.User, args.Used);
            return;
        }

        if (ent.Comp.Stage < 0 || ent.Comp.Stage >= proto.Stages.Count)
        {
            Log.Error($"{ToPrettyString(ent)} is at stage {ent.Comp.Stage} of {proto.ID}, which has {proto.Stages.Count}.");
            return;
        }

        var stage = proto.Stages[ent.Comp.Stage];
        if (stage.Next is { } next && Matches(args.Used, next))
            args.Handled = TryStep(ent, args.User, args.Used, next, 1);
        else if (stage.Back is { } back && Matches(args.Used, back))
            args.Handled = TryStep(ent, args.User, args.Used, back, -1);
    }

    /// <summary>vg13 /datum/construction/mecha_chassis custom_action().</summary>
    private bool TryAddPart(Entity<VgBuildComponent> ent, VgBuildPrototype proto, EntityUid user, EntityUid used)
    {
        var id = MetaData(used).EntityPrototype?.ID;
        var part = proto.Parts.FirstOrDefault(p => p.Id.Id == id && !ent.Comp.Parts.Contains(p.Id));
        if (part == null)
            return false;

        _vgPopup.Visible(user,
            Loc.GetString("vg-build-part", ("user", user), ("used", used), ("holder", ent.Owner)),
            Loc.GetString("vg-build-part-self", ("used", used), ("holder", ent.Owner)),
            null);
        QueueDel(used);
        ent.Comp.Parts.Add(part.Id);
        _audio.PlayPvs(PartSound, ent);
        UpdateLook(ent, proto);
        return true;
    }

    private bool Matches(EntityUid used, VgBuildStep step)
    {
        if (step.Tool is { } tool)
            return _tools.HasQuality(used, tool);
        if (step.Stack is { } stack)
            return TryComp<StackComponent>(used, out var comp) && comp.StackTypeId == stack;
        if (step.Item is { } item)
        {
            return MetaData(used).EntityPrototype is { } proto &&
                   (proto.ID == item || _proto.EnumerateParents<EntityPrototype>(proto.ID).Any(p => p.ID == item));
        }

        Log.Error("A build step names no tool, stack or item.");
        return false;
    }

    /// <summary>vg13 try_consume(): the checks, the do_after, then <see cref="Finish"/>.</summary>
    private bool TryStep(Entity<VgBuildComponent> ent, EntityUid user, EntityUid used, VgBuildStep step, int dir)
    {
        if (IsWelding(step) && !_toggle.IsActivated(used))
        {
            _vgPopup.Self(user, Loc.GetString("vg-build-unlit-welder", ("holder", ent.Owner),
                ("sound", _random.Pick(new[] { "Ding", "Dong" }))), null);
            return true;
        }

        if (step.Delay <= 0)
        {
            Finish(ent, user, used, step, dir);
            return true;
        }

        Say(user, ent, step.StartMessage);
        var speed = CompOrNull<ToolComponent>(used)?.SpeedModifier ?? 1f;
        var uid = ent.Owner;
        var stage = ent.Comp.Stage;
        ent.Comp.Busy = true;
        var started = _vgDoAfter.Start(user, step.Delay / speed, uid, () =>
            {
                if (!TryComp<VgBuildComponent>(uid, out var comp))
                    return;
                comp.Busy = false;
                if (comp.Stage == stage)
                    Finish((uid, comp), user, used, step, dir);
            },
            used: used,
            cancelled: () =>
            {
                if (TryComp<VgBuildComponent>(uid, out var comp))
                    comp.Busy = false;
            });
        if (!started)
            ent.Comp.Busy = false;
        return true;
    }

    private bool IsWelding(VgBuildStep step)
    {
        return step.Tool == "Welding" && step.Amount > 0;
    }

    private void Finish(Entity<VgBuildComponent> ent, EntityUid user, EntityUid used, VgBuildStep step, int dir)
    {
        if (Proto(ent) is not { } proto || !Take(ent, user, used, step, dir))
            return;

        if (dir < 0)
        {
            // What the step forward from here had taken so far, then what the stage before's step forward took.
            if (proto.Stages[ent.Comp.Stage].Next is { } partial)
                Refund(ent, partial, ent.Comp.Progress);
            if (proto.Stages[ent.Comp.Stage - 1].Next is { } undone)
                Refund(ent, undone, undone.Amount);
        }
        ent.Comp.Progress = 0;

        Say(user, ent, step.Message);
        if ((step.Sound ?? CompOrNull<ToolComponent>(used)?.UseSound) is { } sound)
            _audio.PlayPvs(sound, ent);

        ent.Comp.Stage += dir;
        if (ent.Comp.Stage >= proto.Stages.Count)
        {
            // vg13 spawn_result().
            Spawn(proto.Result, Transform(ent).Coordinates);
            QueueDel(ent);
            return;
        }

        UpdateLook(ent, proto);
    }

    /// <summary>
    ///     Uses up what the step takes. False if there wasn't enough yet: some of a stack or one of several items went
    ///     in, and the rest is still to come.
    /// </summary>
    private bool Take(Entity<VgBuildComponent> ent, EntityUid user, EntityUid used, VgBuildStep step, int dir)
    {
        if (step.Amount <= 0)
            return true;

        if (step.Tool != null)
        {
            if (!IsWelding(step))
                return true;
            if (TryUseFuel(used, step.Amount * FuelScale))
                return true;
            _vgPopup.Self(user, Loc.GetString("vg-build-no-fuel"), null);
            return false;
        }

        // Only a step forward is put in a bit at a time; vg13's steps back never take more than one of anything.
        var have = dir > 0 ? ent.Comp.Progress : 0;
        if (TryComp<StackComponent>(used, out var stack))
        {
            var count = _stacks.GetCount((used, stack));
            var need = step.Amount - have;
            if (count < need)
            {
                _stacks.TryUse((used, stack), count);
                if (dir > 0)
                    ent.Comp.Progress += count;
                _vgPopup.Self(user, Loc.GetString("vg-build-stack-more", ("used", used), ("holder", ent.Owner),
                    ("amount", need - count), ("name", Loc.GetString(_proto.Index(stack.StackTypeId).Name))), null);
                return false;
            }
            _stacks.TryUse((used, stack), need);
            return true;
        }

        var name = Name(used);
        QueueDel(used);
        if (have + 1 >= step.Amount)
            return true;
        if (dir > 0)
            ent.Comp.Progress++;
        _vgPopup.Self(user, Loc.GetString("vg-build-item-more", ("name", name), ("holder", ent.Owner),
            ("amount", step.Amount - have - 1)), null);
        return false;
    }

    private bool TryUseFuel(EntityUid welder, int units)
    {
        if (!TryComp<WelderComponent>(welder, out var comp))
        {
            Log.Error($"{ToPrettyString(welder)} welds but isn't a welder.");
            return false;
        }

        if (!_solutions.TryGetSolution(welder, comp.FuelSolutionName, out var soln, out var solution) ||
            solution.GetTotalPrototypeQuantity(comp.FuelReagent) < units)
            return false;

        _solutions.RemoveReagent(soln.Value, comp.FuelReagent, FixedPoint2.New(units));
        return true;
    }

    /// <summary>Gives back what a step forward took: its sheets, cable or items, never fuel.</summary>
    private void Refund(Entity<VgBuildComponent> ent, VgBuildStep step, int amount)
    {
        if (amount <= 0 || step.Tool != null)
            return;

        var coords = Transform(ent).Coordinates;
        if (step.Stack is { } stack)
        {
            _stacks.SpawnAtPosition(amount, stack, coords);
            return;
        }

        if (step.Item is { } item)
        {
            for (var i = 0; i < amount; i++)
                Spawn(item, coords);
        }
    }

    private void Say(EntityUid user, EntityUid holder, LocId? message)
    {
        if (message is not { } id)
            return;
        _vgPopup.Visible(user,
            Loc.GetString(id, ("user", user), ("holder", holder)),
            Loc.GetString($"{id}-self", ("user", user), ("holder", holder)),
            null);
    }

    #endregion

    #region Look

    /// <summary>vg13 set_desc() and update_icon(), and the chassis' part overlays.</summary>
    private void UpdateLook(Entity<VgBuildComponent> ent, VgBuildPrototype proto)
    {
        var overlays = string.Join(',', proto.Parts
            .Where(p => p.Overlay != null && ent.Comp.Parts.Contains(p.Id))
            .Select(p => p.Overlay));
        _appearance.SetData(ent, VgBuildVisuals.Overlays, overlays);

        if (!PartsDone(ent.Comp, proto))
            return;

        // vg13 mecha_chassis spawn_result(): the parts make the frame, which is dense from then on.
        _appearance.SetData(ent, VgBuildVisuals.Overlays, "");
        if (proto.Sprite is { } sprite)
            _appearance.SetData(ent, VgBuildVisuals.Sprite, sprite.ToString());
        if (TryComp<Robust.Shared.Physics.FixturesComponent>(ent, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
                _physics.SetHard(ent, fixture, true, fixtures);
        }

        var stage = proto.Stages[Math.Clamp(ent.Comp.Stage, 0, proto.Stages.Count - 1)];
        if (stage.State != null)
            _appearance.SetData(ent, VgBuildVisuals.State, stage.State);
        if (stage.Desc is { } desc)
            _meta.SetEntityDescription(ent, Loc.GetString(desc));
    }

    private void OnExamined(Entity<VgBuildComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || Proto(ent) is not { } proto)
            return;

        if (!PartsDone(ent.Comp, proto))
        {
            var missing = proto.Parts.Where(p => !ent.Comp.Parts.Contains(p.Id))
                .Select(p => _proto.Index(p.Id).Name);
            args.PushMarkup(Loc.GetString("vg-build-examine-parts", ("parts", string.Join(", ", missing))));
            return;
        }

        if (ent.Comp.Stage >= proto.Stages.Count || proto.Stages[ent.Comp.Stage].Next is not { } next)
            return;

        var what = next.Tool is { } tool ? Loc.GetString(_proto.Index(tool).ToolName)
            : next.Stack is { } stack ? Loc.GetString(_proto.Index(stack).Name)
            : next.Item is { } item ? _proto.Index(item).Name
            : "?";
        var amount = next.Tool != null ? 0 : next.Amount - ent.Comp.Progress;
        args.PushMarkup(Loc.GetString("vg-build-examine-next", ("what", what), ("amount", amount)));
    }

    #endregion
}
