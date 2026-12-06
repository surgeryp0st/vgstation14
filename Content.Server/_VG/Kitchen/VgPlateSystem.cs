using System.Linq;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 plates. See <see cref="VgPlateComponent"/>.</summary>
public sealed class VgPlateSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<TagPrototype> Soap = "Soap";
    private static readonly SoundSpecifier Smash = new SoundPathSpecifier("/Audio/_VG/Effects/hit_on_shattered_glass.ogg");
    private const string Plate = "VgTrashPlate";
    private const string BrokenPlate = "VgBrokenPlate";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPlateComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPlateComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(VgCustomizableSystem) });
        SubscribeLocalEvent<VgPlateComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgPlateComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<VgPlateComponent, Content.Shared.Chemistry.ReactionEntityEvent>(OnReaction);
    }

    /// <summary>vg13 New(): mapped stacks (new_stack) fill themselves.</summary>
    private void OnMapInit(Entity<VgPlateComponent> ent, ref MapInitEvent args)
    {
        var stack = Stack(ent);
        for (var i = 0; i < ent.Comp.NewStack; i++)
        {
            var plate = Spawn(Plate, Transform(ent).Coordinates);
            var comp = Comp<VgPlateComponent>(plate);
            comp.Clean = ent.Comp.Clean;
            _container.Insert(plate, stack);
        }
        Update(ent);
    }

    private Container Stack(Entity<VgPlateComponent> ent) => _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    public int Count(Entity<VgPlateComponent> ent) => 1 + Stack(ent).ContainedEntities.Count;

    private void OnInteractUsing(Entity<VgPlateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgPlateComponent>(args.Used, out var other))
        {
            args.Handled = true;
            StackOnto(ent, (args.Used, other), args.User);
            return;
        }

        if (_tag.HasTag(args.Used, Soap))
        {
            args.Handled = true;
            var stacked = Stack(ent).ContainedEntities.Count > 0;
            CleanAll(ent);
            _vgPopup.Visible(args.User,
                Loc.GetString(stacked ? "vg-plate-clean-stack-others" : "vg-plate-clean-others", ("user", args.User), ("soap", args.Used)),
                Loc.GetString(stacked ? "vg-plate-clean-stack-self" : "vg-plate-clean-self", ("soap", args.Used)), null);
        }
    }

    /// <summary>vg13 attackby() with a plate: it and its stack go on top, up to 10.</summary>
    public bool StackOnto(Entity<VgPlateComponent> ent, Entity<VgPlateComponent> other, EntityUid? user)
    {
        if (Count(ent) + Count(other) > ent.Comp.MaxStack)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-plate-too-high"), null);
            return false;
        }

        var theirs = Stack(other).ContainedEntities.ToList();
        var stack = Stack(ent);
        if (!_container.Insert(other.Owner, stack))
            return false;
        foreach (var plate in theirs)
        {
            _container.Insert(plate, stack);
        }

        Update(other);
        Update(ent);
        if (user != null)
            _vgPopup.Self(user.Value, Loc.GetString("vg-plate-stack"), null);
        return true;
    }

    /// <summary>vg13 clean_act(CLEANLINESS_SPACECLEANER): space cleaner (or bleach) sprayed or splashed on it.</summary>
    private void OnReaction(Entity<VgPlateComponent> ent, ref Content.Shared.Chemistry.ReactionEntityEvent args)
    {
        if (args.Method != Content.Shared.Chemistry.ReactionMethod.Touch || args.Reagent.ID is not ("SpaceCleaner" or "Bleach"))
            return;
        CleanAll(ent);
    }

    private void CleanAll(Entity<VgPlateComponent> ent)
    {
        foreach (var plate in Stack(ent).ContainedEntities)
        {
            if (TryComp<VgPlateComponent>(plate, out var comp))
            {
                comp.Clean = true;
                comp.TrashColor = null;
            }
        }
        ent.Comp.Clean = true;
        ent.Comp.TrashColor = null;
        Update(ent);
    }

    /// <summary>vg13 AltClick() and pick_a_plate(): the top plate comes off into your hands.</summary>
    private void OnAltVerbs(Entity<VgPlateComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Stack(ent).ContainedEntities.Count == 0)
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-plate-verb-take"),
            Act = () => TakeTop(ent, user),
        });
    }

    public EntityUid? TakeTop(Entity<VgPlateComponent> ent, EntityUid? user)
    {
        var stack = Stack(ent);
        if (stack.ContainedEntities.Count == 0)
            return null;

        var plate = stack.ContainedEntities[^1];
        _container.Remove(plate, stack, destination: Transform(ent).Coordinates);
        if (TryComp<VgPlateComponent>(plate, out var comp))
            Update((plate, comp));
        Update(ent);
        if (user != null)
        {
            _hands.PickupOrDrop(user.Value, plate);
            _vgPopup.Self(user.Value, Loc.GetString("vg-plate-take"), null);
        }
        return plate;
    }

    /// <summary>For a dish put on a stack: the top plate goes under it instead of this one.</summary>
    public bool UseTopPlate(Entity<VgPlateComponent> ent)
    {
        var stack = Stack(ent);
        if (stack.ContainedEntities.Count == 0)
            return false;
        var top = stack.ContainedEntities[^1];
        _container.Remove(top, stack);
        QueueDel(top);
        Update(ent);
        return true;
    }

    /// <summary>vg13 throw_impact(): each plate smashes 70% of the time; the rest scatter.</summary>
    private void OnLand(Entity<VgPlateComponent> ent, ref LandEvent args)
    {
        var coords = Transform(ent).Coordinates;
        var stack = Stack(ent);
        foreach (var plate in stack.ContainedEntities.ToList())
        {
            _container.Remove(plate, stack, destination: coords);
            if (_random.Prob(0.7f))
            {
                SmashEffects(ent);
                QueueDel(plate);
            }
            else
            {
                _transform.SetCoordinates(plate, coords.Offset(new System.Numerics.Vector2(_random.Next(-3, 4), _random.Next(-3, 4)) / 32f));
                if (TryComp<VgPlateComponent>(plate, out var comp))
                    Update((plate, comp));
            }
        }

        if (_random.Prob(0.7f))
        {
            SmashEffects(ent);
            QueueDel(ent);
            return;
        }
        Update(ent);
    }

    private void SmashEffects(EntityUid plate)
    {
        var coords = Transform(plate).Coordinates;
        _audio.PlayPvs(Smash, coords);
        Spawn(BrokenPlate, coords.Offset(new System.Numerics.Vector2(_random.Next(-3, 4), _random.Next(-3, 4)) / 32f));
        _vgPopup.Visible(plate, Loc.GetString("vg-plate-smashed", ("plate", plate)), null, null);
    }

    /// <summary>vg13 update_icon(): the name, and how the stack looks.</summary>
    private void Update(Entity<VgPlateComponent> ent)
    {
        var stacked = Stack(ent).ContainedEntities;
        ent.Comp.Stacked = stacked
            .Select(p => CompOrNull<VgPlateComponent>(p) is { } c ? new VgPlateLayer { Clean = c.Clean, TrashColor = c.TrashColor } : new VgPlateLayer())
            .ToList();
        _meta.SetEntityName(ent, Loc.GetString(stacked.Count > 0 ? "vg-plate-name-stack" : "vg-plate-name"));
        _meta.SetEntityDescription(ent, Loc.GetString(ent.Comp.Clean ? "vg-plate-desc-clean" : "vg-plate-desc-dirty"));
        Dirty(ent);
    }
}
