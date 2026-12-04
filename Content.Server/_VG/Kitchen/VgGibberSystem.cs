using System.Linq;
using System.Numerics;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Events;
using Content.Shared.Power;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 gibber.dm.</summary>
public sealed class VgGibberSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly SoundSpecifier Blender = new SoundPathSpecifier("/Audio/Machines/blender.ogg", AudioParams.Default.WithVariation(0.05f));
    private static readonly SoundSpecifier Gib = new SoundPathSpecifier("/Audio/Effects/gib2.ogg", AudioParams.Default.WithVariation(0.05f));

    private const string Monkey = "MobMonkey";
    private const string Gibs = "VgGibs";

    /// <summary>vg13 species meat_type, by SS14 species. Anything else is human meat.</summary>
    private static readonly Dictionary<string, string> SpeciesMeat = new()
    {
        ["Moth"] = "VgFoodMeatInsectoid",
        ["Arachnid"] = "VgFoodMeatInsectoid",
        ["Diona"] = "VgFoodMeatDiona",
        ["Reptilian"] = "VgFoodMeatAnimalLizard",
        ["SlimePerson"] = "VgFoodMeatSlime",
        ["Vox"] = "VgFoodMeatRawchickenVox",
    };

    private const string HumanMeat = "VgFoodMeatHuman";
    private const string MonkeyMeat = "VgFoodMeatAnimalMonkey";

    /// <summary>vg13 abiotic(full_body): what the victim mustn't be wearing.</summary>
    private static readonly string[] AbioticSlots = { "back", "mask", "head", "shoes", "jumpsuit", "outerClothing", "eyes", "ears", "gloves" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGibberComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<ContainerSlot>(uid, comp.Container));
        SubscribeLocalEvent<VgGibberComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgGibberComponent, PowerChangedEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgGibberComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgGibberComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgGibberComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgGibberComponent, VgGibberInsertDoAfterEvent>(OnInsertDoAfter);
        SubscribeLocalEvent<VgGibberComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
        SubscribeLocalEvent<VgGibberComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<VgGibberComponent, StartCollideEvent>(OnCollide);
    }

    private ContainerSlot Slot(Entity<VgGibberComponent> ent) => _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.Container);

    public EntityUid? Occupant(Entity<VgGibberComponent> ent) => Slot(ent).ContainedEntity;

    private bool IsA(EntityUid uid, string type)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        return id == type || id != null && _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == type);
    }

    /// <summary>vg13 allowed_victims: humans and monkeys (aliens aren't ported).</summary>
    public bool Allowed(EntityUid uid) => HasComp<HumanoidProfileComponent>(uid) || IsA(uid, Monkey);

    /// <summary>vg13 abiotic(1): holding or wearing anything.</summary>
    public bool Abiotic(EntityUid uid)
    {
        if (_hands.EnumerateHeld(uid).Any())
            return true;
        foreach (var slot in AbioticSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out _))
                return true;
        }

        return false;
    }

    private void OnInteractUsing(Entity<VgGibberComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;
        if (ent.Comp.Auto)
        {
            Bumped(ent, user);
            return;
        }

        if (ent.Comp.Operating)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-busy", ("machine", ent.Owner)), null);
            return;
        }

        if (!TryComp<VgGrabItemComponent>(args.Used, out var grab))
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-unsuitable-item"), null);
            return;
        }

        // vg13 handleGrab().
        var victim = grab.Victim;
        if (!CanTake(ent, user, victim))
            return;

        _vgPopup.Visible(user, Loc.GetString("vg-gibber-starts-put", ("user", user), ("victim", victim)), null, null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3), new VgGibberInsertDoAfterEvent(), ent, victim, args.Used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private bool CanTake(Entity<VgGibberComponent> ent, EntityUid user, EntityUid victim)
    {
        if (!Transform(ent).Anchored)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-anchor", ("machine", ent.Owner)), null);
            return false;
        }

        if (Occupant(ent) != null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-full", ("machine", ent.Owner)), null);
            return false;
        }

        if (!Allowed(victim))
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-unsuitable", ("machine", ent.Owner)), null);
            return false;
        }

        if (Abiotic(victim))
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-abiotic"), null);
            return false;
        }

        return true;
    }

    private void OnInsertDoAfter(Entity<VgGibberComponent> ent, ref VgGibberInsertDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } victim || Occupant(ent) != null)
            return;
        args.Handled = true;

        if (args.Used is { } used && TryComp<VgGrabItemComponent>(used, out var grab))
        {
            if (grab.Victim != victim)
                return;
            _grab.Release(grab.Grabber);
            _vgPopup.Visible(args.User, Loc.GetString("vg-gibber-stuffs", ("user", args.User), ("victim", victim)), null, null);
        }
        else
        {
            _vgPopup.Visible(args.User, Loc.GetString("vg-gibber-climbs-others", ("user", args.User), ("machine", ent.Owner)),
                Loc.GetString("vg-gibber-climbs-self", ("machine", ent.Owner)), null);
        }

        _container.Insert(victim, Slot(ent));
        UpdateIcon(ent);
    }

    /// <summary>vg13 MouseDropTo(): climbing in yourself.</summary>
    private void OnDragDropTarget(Entity<VgGibberComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || args.Dragged != args.User || ent.Comp.Auto)
            return;
        args.Handled = true;
        var user = args.User;
        if (!CanTake(ent, user, user))
            return;

        _vgPopup.Visible(user, Loc.GetString("vg-gibber-starts-climb-others", ("user", user), ("machine", ent.Owner)),
            Loc.GetString("vg-gibber-starts-climb-self", ("machine", ent.Owner)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3), new VgGibberInsertDoAfterEvent(), ent, user)
        {
            BreakOnMove = true,
        });
    }

    /// <summary>vg13 relaymove(): moving inside climbs out.</summary>
    private void OnRelayMovement(Entity<VgGibberComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (!ent.Comp.Operating)
            GoOut(ent);
    }

    private void OnVerbs(Entity<VgGibberComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || Occupant(ent) == null || ent.Comp.Auto)
            return;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-gibber-empty-verb"),
            Category = VerbCategory.Eject,
            Act = () =>
            {
                if (!ent.Comp.Operating)
                    GoOut(ent);
            },
        });
    }

    public void GoOut(Entity<VgGibberComponent> ent)
    {
        if (Occupant(ent) is not { } occupant)
            return;
        _container.Remove(occupant, Slot(ent));
        UpdateIcon(ent);
    }

    /// <summary>vg13 attack_hand().</summary>
    private void OnInteractHand(Entity<VgGibberComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;
        if (ent.Comp.Auto)
        {
            Bumped(ent, user);
            return;
        }

        if (!_power.IsPowered(ent.Owner))
            return;
        if (!Transform(ent).Anchored)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-anchor", ("machine", ent.Owner)), null);
            return;
        }

        if (ent.Comp.Operating)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-locked", ("machine", ent.Owner)), null);
            return;
        }

        if (Occupant(ent) == null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-gibber-empty", ("machine", ent.Owner)), null);
            return;
        }

        StartGibbing(ent, user);
    }

    /// <summary>vg13 autogibber Bumped().</summary>
    private void OnCollide(Entity<VgGibberComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Auto)
            Bumped(ent, args.OtherEntity);
    }

    private void Bumped(Entity<VgGibberComponent> ent, EntityUid what)
    {
        if (!_power.IsPowered(ent.Owner) || ent.Comp.Operating || Occupant(ent) != null || !HasComp<VgStatusComponent>(what))
            return;
        _vgPopup.Visible(what, Loc.GetString("vg-gibber-sucked", ("mob", what), ("machine", ent.Owner)), null, null);
        if (_container.Insert(what, Slot(ent)))
            StartGibbing(ent, what);
    }

    /// <summary>vg13 startgibbing().</summary>
    public void StartGibbing(Entity<VgGibberComponent> ent, EntityUid user)
    {
        if (ent.Comp.Operating)
            return;
        if (Occupant(ent) is not { } occupant)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-gibber-grinding-empty"), null, null);
            return;
        }

        // vg13 Stun(gibtime + 10): we don't want people just walking out of the gibber.
        _status.Stun(occupant, ent.Comp.GibTime * 10 + 10);
        _vgPopup.Visible(ent, Loc.GetString("vg-gibber-grinding"), null, null);
        _audio.PlayPvs(Blender, ent);
        ent.Comp.Operating = true;
        ent.Comp.Done = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.GibTime);
        UpdateIcon(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgGibberComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Operating && now >= comp.Done)
                Finish((uid, comp));
        }
    }

    /// <summary>vg13 startgibbing()'s spawn(gibtime): the meat and gibs, thrown out to the west.</summary>
    private void Finish(Entity<VgGibberComponent> ent)
    {
        ent.Comp.Operating = false;
        UpdateIcon(ent);
        if (Occupant(ent) is not { } occupant)
            return;

        var monkey = IsA(occupant, Monkey);
        var meatType = monkey ? MonkeyMeat : HumanMeat;
        if (TryComp<HumanoidProfileComponent>(occupant, out var humanoid) && SpeciesMeat.TryGetValue(humanoid.Species, out var speciesMeat))
            meatType = speciesMeat;

        // vg13 size: monkeys are SIZE_SMALL, everything else SIZE_NORMAL.
        var slabs = monkey ? 2 : 3;
        var nutriment = TryComp<VgNutritionComponent>(occupant, out var nutrition) ? nutrition.Nutrition / 15f : 0f;
        var chemicals = Chemicals(occupant);
        var name = MeatName(occupant, humanoid);

        var coords = _transform.GetMoverCoordinates(ent);
        _audio.PlayPvs(Gib, ent);
        for (var i = 1; i <= slabs; i++)
        {
            var meat = Spawn(meatType, coords);
            if (name != null)
                _meta.SetEntityName(meat, name);
            if (_solutions.TryGetSolution(meat, "food", out var soln, out _))
            {
                if (nutriment > 0)
                    _solutions.TryAddReagent(soln.Value, "Nutriment", nutriment / slabs);
                if (chemicals != null)
                    _solutions.TryAddSolution(soln.Value, chemicals.SplitSolution(MathF.Round(chemicals.Volume.Float() / (slabs - i + 1))));
            }

            var gib = Spawn(Gibs, coords);
            _throwing.TryThrow(meat, new Vector2(-i, 0), 5f, recoil: false);
            _throwing.TryThrow(gib, new Vector2(-i, 0), 5f, recoil: false);
        }

        _container.Remove(occupant, Slot(ent));
        QueueDel(occupant);
        UpdateIcon(ent);
    }

    /// <summary>vg13 occupant.reagents: what's in their blood that isn't blood.</summary>
    private Content.Shared.Chemistry.Components.Solution? Chemicals(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood) ||
            !_solutions.ResolveSolution(uid, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
        {
            return null;
        }

        var reference = blood.BloodReferenceSolution;
        var chems = new Content.Shared.Chemistry.Components.Solution();
        foreach (var reagent in solution.Contents)
        {
            if (reference.ContainsReagent(reagent.Reagent))
                continue;
            chems.AddReagent(reagent.Reagent, reagent.Quantity);
        }

        return chems.Volume > 0 ? chems : null;
    }

    /// <summary>vg13 meat New(loc, mob): "[name] meat", or "[species] meat" for an unknown human.</summary>
    private string? MeatName(EntityUid uid, HumanoidProfileComponent? humanoid)
    {
        var name = Name(uid);
        if (!name.Equals("unknown", StringComparison.OrdinalIgnoreCase))
            return Loc.GetString("vg-gibber-meat-name", ("name", name));
        if (humanoid != null && _proto.TryIndex(humanoid.Species, out var species))
            return Loc.GetString("vg-gibber-meat-name", ("name", Loc.GetString(species.Name).ToLowerInvariant()));
        return null;
    }

    /// <summary>vg13 update_icon(): grjam empty, gridle loaded, gruse running; nothing without power.</summary>
    private void UpdateIcon(Entity<VgGibberComponent> ent)
    {
        string? overlay = ent.Comp.Auto || !_power.IsPowered(ent.Owner) ? null
            : Occupant(ent) == null ? "grjam"
            : ent.Comp.Operating ? "gruse"
            : "gridle";
        if (overlay == ent.Comp.Overlay)
            return;
        ent.Comp.Overlay = overlay;
        Dirty(ent);
    }
}
