using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Movement;
using Content.Shared.Abilities.Mime;
using Content.Shared.Buckle.Components;
using Content.Shared.Conveyor;
using Content.Shared._VG.Species;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Movement;

/// <summary>
///     vg13 footsteps (human_movement.dm Move(), footsteps.dm): a human on their feet with run intent makes a sound every
///     other step, the floor's for shoes, its barefoot or claw (Vox, Insectoid) sound for a bare organic foot, or the
///     shoes' own (clown shoes). Walking, mimes and silent shoes make none, nor does space or a conveyor. vg tile
///     movement doesn't go through SS14's footsteps, and steps happen on the server only, so everyone hears them from here.
/// </summary>
public sealed class VgFootstepSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgSpeciesSystem _species = default!;

    /// <summary>
    ///     vg13 human modulo_step: a sound every other step.
    /// </summary>
    private const int ModuloStep = 2;

    /// <summary>
    ///     vg13 world.view, which playsound()'s extrarange is added to.
    /// </summary>
    private const int View = 7;

    /// <summary>
    ///     vg13 step_volume 50 of 100.
    /// </summary>
    private static readonly float Volume = SharedAudioSystem.GainToVolume(0.5f);

    /// <summary>
    ///     vg13 playsound(vary = 1): get_rand_frequency(), 32 to 55 kHz on 44.1 kHz sounds (pitch 0.73 to 1.25).
    /// </summary>
    private const float Variation = 0.15f;

    private static readonly string[] CoverSlots = { "head", "mask", "outerClothing", "jumpsuit", "gloves", "shoes" };

    private readonly Dictionary<string, VgFootstepShoesPrototype?> _shoesCache = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBodyComponent, VgSteppedEvent>(OnStepped);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _shoesCache.Clear());
    }

    private void OnStepped(Entity<VgBodyComponent> ent, ref VgSteppedEvent args)
    {
        var uid = ent.Owner;

        // on_foot(): not lying, flying or buckled to something.
        if (_standing.IsDown(uid) || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            return;

        // m_intent == "run"
        if (!TryComp<InputMoverComponent>(uid, out var mover) || !mover.Sprinting)
            return;

        if (TryComp<MimePowersComponent>(uid, out var mime) && mime.Enabled && !mime.VowBroken)
            return;

        var steps = EnsureComp<VgFootstepsComponent>(uid);
        steps.StepsTaken++;

        _inventory.TryGetSlotEntity(uid, "shoes", out var shoes);
        var shoeData = shoes is { } s ? GetShoes(s) : null;
        var modulo = ModuloStep;
        if (shoes != null)
        {
            if (shoeData is { Silent: true })
                return;
            if (shoeData != null)
                modulo = Math.Min(shoeData.Every, modulo);
        }

        if (modulo < 1 || steps.StepsTaken % modulo != 0)
            return;

        var xform = Transform(uid);
        if (FloorSounds(xform) is not { } floor)
            return;

        foreach (var anchored in _map.GetAnchoredEntities(xform.GridUid!.Value, Comp<MapGridComponent>(xform.GridUid.Value), xform.Coordinates))
        {
            if (HasComp<ConveyorComponent>(anchored))
                return;
        }

        var range = -4;
        SoundSpecifier? sound;
        if (shoes != null)
        {
            if (shoeData?.Sound is { } own)
            {
                sound = own;
                range = shoeData.Range;
            }
            else
            {
                sound = floor.Shod;
            }
        }
        else if (HasVulnerableFoot(ent))
        {
            sound = Claws(uid) ? floor.Claw : floor.Barefoot;
        }
        else
        {
            sound = floor.Shod;
        }

        steps.StepsTaken = 0;
        if (sound == null)
            return;

        // Heard by hearers within world.view + extrarange tiles.
        var audible = Math.Max(View + range, 0);
        var audioParams = AudioParams.Default
            .WithVolume(Volume)
            .WithVariation(Variation)
            .WithMaxDistance(audible + 0.5f);
        _audio.PlayPvs(sound, uid, audioParams);
    }

    public VgFootstepShoesPrototype? GetShoes(EntityUid shoes)
    {
        if (MetaData(shoes).EntityPrototype is not { } entityProto)
            return null;

        if (_shoesCache.TryGetValue(entityProto.ID, out var cached))
            return cached;

        VgFootstepShoesPrototype? found = null;
        // Abstract parents too (ClothingShoesClownBase): EnumerateParents skips those.
        foreach (var (parentId, _) in _proto.EnumerateAllParents<EntityPrototype>(entityProto.ID, includeSelf: true))
        {
            if (_proto.TryIndex(parentId, out found))
                break;
        }

        _shoesCache[entityProto.ID] = found;
        return found;
    }

    /// <summary>
    ///     vg13 has_vulnerable_foot(): nothing worn covers the feet, and a foot is there, usable and organic.
    /// </summary>
    private bool HasVulnerableFoot(Entity<VgBodyComponent> ent)
    {
        foreach (var slot in CoverSlots)
        {
            if (!_inventory.TryGetSlotEntity(ent, slot, out var item))
                continue;
            if (_clothing.Get(item.Value) is { } clothing &&
                (clothing.CoverageFlags & (VgBodyParts.FootLeft | VgBodyParts.FootRight)) != 0)
                return false;
        }

        foreach (var id in new[] { VgLimbs.LeftFoot, VgLimbs.RightFoot })
        {
            if (_body.TryGetLimb((ent, ent.Comp), id, out var foot) && foot.IsUsable && foot.IsOrganic)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 FOOTSOUND_VOX: Vox and Insectoids click their claws.
    /// </summary>
    private bool Claws(EntityUid uid)
    {
        return _species.Get(uid)?.ID is "Vox" or "Insectoid";
    }

    private readonly record struct Floor(SoundSpecifier Shod, SoundSpecifier Barefoot, SoundSpecifier Claw);

    /// <summary>
    ///     vg13 turf footstep_sound, footstep_sound_barefoot and footstep_sound_claw: floors (plating too) sound like floor;
    ///     wood, carpet, grass, snow, sand and asteroid have their own. Space has none.
    /// </summary>
    private Floor? FloorSounds(TransformComponent xform)
    {
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp) ||
            !_map.TryGetTileRef(grid, gridComp, xform.Coordinates, out var tileRef) || tileRef.Tile.IsEmpty)
            return null;

        var id = ((ContentTileDefinition) _tileDefs[tileRef.Tile.TypeId]).ID;
        if (id is "Space" or "Lattice" or "TrainLattice")
            return null;

        static SoundSpecifier C(string name) => new SoundCollectionSpecifier("VgFootstep" + name);

        if (id.Contains("Wood"))
            return new Floor(C("Wood"), C("WoodBarefoot"), C("WoodClaw"));
        if (id.Contains("Carpet"))
            return new Floor(C("Carpet"), C("CarpetBarefoot"), C("CarpetBarefoot"));
        if (id.Contains("Grass"))
            return new Floor(C("Grass"), C("Grass"), C("Grass"));
        if (id.Contains("Snow") || id.Contains("Ice"))
            return new Floor(C("Snow"), C("Snow"), C("Snow"));
        if (id.Contains("Asteroid") || id.Contains("Basalt") || id.Contains("Basaslt") || id.Contains("Cave") ||
            id.Contains("Ironsand") || id.Contains("Dirt"))
            return new Floor(C("Asteroid"), C("Asteroid"), C("Asteroid"));
        if (id.Contains("Sand") || id.Contains("Desert"))
            return new Floor(C("Sand"), C("Sand"), C("Sand"));

        return new Floor(C("Floor"), C("FloorBarefoot"), C("FloorClaw"));
    }
}

/// <summary>
///     vg13 stepstaken: running steps since the last footstep.
/// </summary>
[RegisterComponent]
public sealed partial class VgFootstepsComponent : Component
{
    [ViewVariables]
    public int StepsTaken;
}
