using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared._VG.Genetics;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Polymorph;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13's monkey gene (genes/monkey.dm, transform_procs.dm monkeyize()): a human whose monkey block turns on becomes
///     their species' primitive, and a monkey whose block turns off grows into its greater form, keeping the DNA, the
///     mind and the damage and dropping what it carried.
/// </summary>
public sealed partial class VgGeneticsSystem
{
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private Content.Shared.Humanoid.NamingSystem _naming = default!;

    public static readonly ProtoId<VgGenePrototype> Monkey = "VgGeneMonkey";

    /// <summary>vg13 species primitive: most species' monkeys are plain monkeys here, as SS14 only has kobolds besides.</summary>
    private static readonly Dictionary<string, EntProtoId> Primitives = new()
    {
        { "Reptilian", "MobKobold" },
    };

    private static readonly EntProtoId PlainMonkey = "MobMonkey";

    /// <summary>Set while genes are carried over to a new body, so their messages don't show twice.</summary>
    private bool _silent;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Turning into something else can't happen while the genes are being checked, so it waits for here.
        var query = EntityQueryEnumerator<VgMonkeyingComponent, VgDnaComponent>();
        var pending = new List<(EntityUid, bool)>();
        while (query.MoveNext(out var uid, out var monkeying, out _))
        {
            pending.Add((uid, monkeying.ToMonkey));
        }

        foreach (var (uid, toMonkey) in pending)
        {
            RemComp<VgMonkeyingComponent>(uid);
            if (!TryComp<VgDnaComponent>(uid, out var dna))
                continue;

            var human = HasComp<HumanoidProfileComponent>(uid);
            if (toMonkey && human)
                Monkeyize((uid, dna));
            else if (!toMonkey && !human)
                Humanize((uid, dna));
        }
    }

    /// <summary>vg13 monkeyize(): the species' primitive, with this DNA (monkey block on).</summary>
    public EntityUid? Monkeyize(Entity<VgDnaComponent> ent)
    {
        var primitive = Primitives.GetValueOrDefault(ent.Comp.Species, PlainMonkey);
        if (TransformMob(ent, primitive) is not { } monkey)
            return null;

        var dna = Comp<VgDnaComponent>(monkey);
        CopyDna(ent.Comp, (monkey, dna));
        dna.GreaterForm = ent.Comp.Species;
        Dirty(monkey, dna);
        return monkey;
    }

    /// <summary>vg13 monkey gene deactivate(): the greater form, with this DNA, a new name and the look the UI blocks give.</summary>
    public EntityUid? Humanize(Entity<VgDnaComponent> ent)
    {
        var species = ent.Comp.GreaterForm ?? ent.Comp.Species;
        if (!_prototypes.TryIndex<SpeciesPrototype>(species, out var speciesProto) ||
            TransformMob(ent, speciesProto.Prototype) is not { } human)
        {
            return null;
        }

        var dna = Comp<VgDnaComponent>(human);
        CopyDna(ent.Comp, (human, dna));
        dna.Species = species;

        var female = GetUIState(dna, VgDna.UiGender);
        var name = _naming.GetName(species, female ? Robust.Shared.Enums.Gender.Female : Robust.Shared.Enums.Gender.Male);
        dna.RealName = name;
        _meta.SetEntityName(human, name);
        Dirty(human, dna);
        UpdateAppearance((human, dna));
        return human;
    }

    /// <summary>
    ///     vg13 set_species(species, transfer_damage = TRUE): a new body of that species with this DNA, name and damage,
    ///     dropping what it carried. Null if the species has no body or the mob is already one.
    /// </summary>
    public EntityUid? ChangeSpecies(Entity<VgDnaComponent> ent, string species)
    {
        if (ent.Comp.Species == species || !_prototypes.TryIndex<SpeciesPrototype>(species, out var speciesProto) ||
            TransformMob(ent, speciesProto.Prototype) is not { } body)
        {
            return null;
        }

        var dna = Comp<VgDnaComponent>(body);
        CopyDna(ent.Comp, (body, dna));
        dna.Species = species;
        dna.RealName = ent.Comp.RealName;
        _meta.SetEntityName(body, Name(ent));
        Dirty(body, dna);
        UpdateAppearance((body, dna));
        return body;
    }

    /// <summary>The mob becomes a new one of <paramref name="proto"/>: same mind and damage, everything dropped, the old one gone.</summary>
    public EntityUid? TransformMob(EntityUid uid, EntProtoId proto)
    {
        var config = new PolymorphConfiguration
        {
            Entity = proto,
            Forced = true,
            TransferDamage = true,
            Inventory = PolymorphInventoryChange.Drop,
            RevertOnCrit = false,
            RevertOnDeath = false,
            RevertOnDelete = false,
            AllowRepeatedMorphs = true,
            PolymorphPopup = null,
        };

        if (_polymorph.PolymorphEntity(uid, config) is not { } child)
            return null;

        // vg13 deletes the old mob: no way back but the genes.
        RemComp<PolymorphedEntityComponent>(child);
        QueueDel(uid);
        return child;
    }

    /// <summary>vg13 dna.Clone() into a new body: the blocks, enzymes and blood, then its genes worked out again quietly.</summary>
    public void CopyDna(VgDnaComponent from, Entity<VgDnaComponent> to)
    {
        to.Comp.UI = new(from.UI);
        to.Comp.SE = new(from.SE);
        to.Comp.UniqueEnzymes = from.UniqueEnzymes;
        to.Comp.RealName = from.RealName;
        to.Comp.BloodType = from.BloodType;
        to.Comp.Species = from.Species;
        to.Comp.GreaterForm = from.GreaterForm;
        to.Comp.DormantGenes = new(from.DormantGenes);
        to.Comp.Ready = true;
        Dirty(to);

        _silent = true;
        try
        {
            DomutCheck(to, forced: true);
        }
        finally
        {
            _silent = false;
        }

        // The new body is already what it is: no turning back on the spot.
        RemComp<VgMonkeyingComponent>(to);
    }

    /// <summary>A monkey whose new DNA hasn't been checked yet gets its monkey gene on, quietly.</summary>
    private void ActivateMonkeyQuietly(Entity<VgDnaComponent> ent)
    {
        if (!_prototypes.TryIndex(Monkey, out var gene) || ent.Comp.ActiveGenes.Contains(Monkey))
            return;

        _silent = true;
        try
        {
            Domutation(ent, gene, forced: true);
        }
        finally
        {
            _silent = false;
        }

        RemComp<VgMonkeyingComponent>(ent);
    }
}

/// <summary>Waiting to turn into a monkey (or out of one) once the gene check is done.</summary>
[RegisterComponent]
public sealed partial class VgMonkeyingComponent : Component
{
    [ViewVariables]
    public bool ToMonkey;
}
