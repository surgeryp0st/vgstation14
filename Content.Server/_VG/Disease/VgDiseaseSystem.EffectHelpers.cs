using System.Linq;
using Content.Server._VG.Genetics;
using Content.Shared._VG.Body;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease;

/// <summary>
///     More helpers vg13 effects use.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedVgBodySystem _vgBody = default!;

    private readonly HashSet<EntityUid> _inRange = new();

    public bool IsSpecies(EntityUid uid, string species)
    {
        return _species.Get(uid)?.ID == species;
    }

    /// <summary>
    ///     vg13 IS_PLANT species.
    /// </summary>
    public bool IsPlantPerson(EntityUid uid)
    {
        return _species.Get(uid)?.IsPlant == true;
    }

    /// <summary>
    ///     Whether the entity is one of these prototypes or inherits from one.
    /// </summary>
    public bool IsA(EntityUid uid, IReadOnlyCollection<string> parents)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;

        return _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => parents.Contains(p.ID));
    }

    /// <summary>
    ///     vg13 <c>reagents.reaction(loc, TOUCH)</c> on a container breaking: its contents onto the floor.
    /// </summary>
    public void SpillAll(EntityUid container)
    {
        if (!TryComp<Content.Shared.Chemistry.Components.SolutionManager.SolutionManagerComponent>(container, out var manager))
            return;

        foreach (var (_, soln) in _solutions.EnumerateSolutions((container, manager)))
        {
            var solution = _solutions.SplitSolution(soln, soln.Comp.Solution.Volume);
            if (solution.Volume > 0)
                _puddle.TrySpillAt(container, solution, out _, sound: false);
        }
    }

    /// <summary>
    ///     vg13 organ rejuvenate(): a limb back to perfect health.
    /// </summary>
    public void HealLimb(EntityUid uid, string limbId)
    {
        if (!TryComp<VgBodyComponent>(uid, out var body) || !body.Limbs.TryGetValue(limbId, out var limb))
            return;

        _vgBody.HealLimbDamage((uid, body), limb, 1000, 1000, internalDamage: true);
    }

    /// <summary>
    ///     A random limb that isn't robotic or a peg (vg13 spiky skin's pick), or null.
    /// </summary>
    public string? RandomOrganicLimb(EntityUid uid)
    {
        if (!TryComp<VgBodyComponent>(uid, out var body))
            return null;

        var organic = body.Limbs.Where(kv => kv.Value.IsOrganic && kv.Value.IsExisting).Select(kv => kv.Key).ToList();
        return organic.Count == 0 ? null : _random.Pick(organic);
    }

    /// <summary>
    ///     vg13 <c>dna.SetSEState(BLOCK, 1); domutcheck()</c>.
    /// </summary>
    public void ActivateGeneBlock(EntityUid uid, string blockName)
    {
        if (!TryComp<VgDnaComponent>(uid, out var dna))
            return;

        var genetics = EntityManager.System<VgGeneticsSystem>();
        var block = genetics.GetBlock(blockName);
        if (block <= 0)
            return;

        genetics.SetSEState((uid, dna), block, true);
        genetics.GeneMutCheck((uid, dna), block, forced: true);
    }

    /// <summary>
    ///     Entities with <typeparamref name="T"/> within <paramref name="range"/> tiles (vg13 range()).
    /// </summary>
    public List<Entity<T>> InRange<T>(EntityUid uid, float range) where T : IComponent
    {
        var found = new HashSet<Entity<T>>();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, range, found);
        return found.ToList();
    }

    /// <summary>
    ///     vg13 mix_color_from_reagents() over the mob's chemicals.
    /// </summary>
    public Color? ChemicalColor(EntityUid uid)
    {
        if (!TryChemicals(uid, out _, out var solution) || solution.Volume <= 0)
            return null;

        return solution.GetColorWithout(_proto, "Blood");
    }

    /// <summary>
    ///     vg13 Anima Syndrome's cough: a cloud of every pathogen carried, unless internals, a mask or helmet that blocks
    ///     breathing or smoke, or a sterile mask is in the way. One cloud per 30 average infection chance, at most 9.
    /// </summary>
    public void AnimaCough(EntityUid mob)
    {
        Emote(mob, "Cough");

        if (_internals.AreInternalsWorking(mob))
            return;

        foreach (var slot in new[] { "head", "mask", "eyes" })
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var item) &&
                HasComp<Content.Shared.Nutrition.Components.IngestionBlockerComponent>(item))
            {
                return;
            }
        }

        if (AirborneSterile(mob))
            return;

        var diseases = Diseases(mob).Values.ToList();
        if (diseases.Count == 0)
            return;

        var strength = MathF.Round(diseases.Sum(d => d.InfectionChance) / diseases.Count);
        for (var i = 1; strength > 0 && i < 10; i++)
        {
            SpawnCloud(Transform(mob).Coordinates, mob, diseases);
            strength -= 30;
        }
    }
}
