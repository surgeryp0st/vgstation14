using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Content.Server._VG.Preferences;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Preferences;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13's DNA2 (dna2.dm, dna2_domutcheck.dm, dna2_helpers.dm, setupgame.dm): which SE block holds which gene is
///     picked each round, genes turn on and off with their block's value, and mutagen, radiation and character setup
///     act on the blocks rather than on the genes.
/// </summary>
public sealed partial class VgGeneticsSystem : EntitySystem
{
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private Content.Shared.Actions.SharedActionsSystem _actions = default!;
    [Dependency] private VgHandicapSystem _handicaps = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    /// <summary>vg13 setupgenetics() order: block name, activity bounds, good.</summary>
    private static readonly (string Name, VgDnaBounds Bounds, bool Good)[] BlockTable =
    {
        ("BLIND", VgDna.Default, false), ("DEAF", VgDna.Default, false),
        ("HULK", VgDna.Hard, true), ("TELE", VgDna.Hard, true),
        ("FIRE", VgDna.Harder, true), ("XRAY", VgDna.Harder, true),
        ("CLUMSY", VgDna.Default, false), ("FAKE", VgDna.Default, false), ("COUGH", VgDna.Default, false),
        ("GLASSES", VgDna.Default, false), ("EPILEPSY", VgDna.Default, false), ("TWITCH", VgDna.Default, false),
        ("NERVOUS", VgDna.Default, false),
        ("HEADACHE", VgDna.Default, false), ("NOBREATH", VgDna.Hard, true),
        ("REMOTEVIEW", VgDna.Harder, true), ("REGENERATE", VgDna.Harder, true), ("INCREASERUN", VgDna.Harder, true),
        ("TELEPATHY", VgDna.Harder, true), ("MORPH", VgDna.Harder, true), ("COLD", VgDna.Harder, true),
        ("HALLUCINATION", VgDna.Default, false), ("NOPRINTS", VgDna.Hard, true),
        ("SHOCKIMMUNITY", VgDna.Hard, true), ("SMALLSIZE", VgDna.Hard, true),
        ("ELECTROSENSE", VgDna.Default, false), ("ANEMIA", VgDna.Default, false), ("LISP", VgDna.Default, false),
        ("MUTE", VgDna.Default, false), ("RAD", VgDna.Default, false), ("FAT", VgDna.Default, false),
        ("CHAV", VgDna.Default, false), ("SWEDE", VgDna.Default, false), ("SCRAMBLE", VgDna.Default, false),
        ("TOXICFART", VgDna.Default, false), ("HORNS", VgDna.Default, false), ("SMILE", VgDna.Default, false),
        ("ELVIS", VgDna.Default, false),
        ("SOBER", VgDna.Hard, true), ("PSYRESIST", VgDna.Hard, true),
        ("FARSIGHT", VgDna.Harder, true), ("CHAMELEON", VgDna.Harder, true),
        ("CRYO", VgDna.Hard, true), ("EAT", VgDna.Hard, true), ("JUMP", VgDna.Hard, true),
        ("STRONG", VgDna.Hard, true), ("MELT", VgDna.Hard, true), ("IMMOLATE", VgDna.Hard, true),
        ("EMPATH", VgDna.Hard, true), ("SUPERFART", VgDna.Harder, true), ("POLYMORPH", VgDna.Harder, true),
        ("CHARGE", VgDna.Harder, true),
        ("LOUD", VgDna.Default, false), ("WHISPER", VgDna.Default, false), ("DIZZY", VgDna.Default, false),
        ("SANS", VgDna.Default, false), ("NOIR", VgDna.Default, false), ("VEGAN", VgDna.Default, false),
        ("ASTHMA", VgDna.Default, false), ("LACTOSE", VgDna.Default, false),
    };

    /// <summary>Character setup's handicaps and the gene each one turns on (vg13 new_player.dm).</summary>
    private static readonly (VgDisability Disability, ProtoId<VgGenePrototype> Gene)[] HandicapGenes =
    {
        (VgDisability.NeedsGlasses, "VgGeneNearsighted"), (VgDisability.Vegan, "VgGeneVeganism"),
        (VgDisability.Asthma, "VgGeneAsthma"), (VgDisability.Seizures, "VgGeneEpilepsy"),
        (VgDisability.Deaf, "VgGeneDeaf"), (VgDisability.Mute, "VgGeneMute"), (VgDisability.Lisp, "VgGeneLisp"),
        (VgDisability.Anemia, "VgGeneAnemia"), (VgDisability.Blind, "VgGeneBlindness"),
        (VgDisability.LactoseIntolerant, "VgGeneLactose"),
        (VgDisability.ElectromagneticHypersensitivity, "VgGeneEhs"),
    };

    private static readonly string[] BloodTypes = { "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };
    private static readonly int[] BloodTypeWeights = { 34, 6, 9, 2, 3, 1, 38, 7 };

    /// <summary>This round's block for each block name (vg13 HULKBLOCK etc.), and the reverse.</summary>
    private readonly Dictionary<string, int> _blocks = new();
    private readonly Dictionary<int, VgDnaBounds> _bounds = new();
    private readonly List<int> _goodBlocks = new();
    private readonly List<int> _badBlocks = new();

    /// <summary>vg13 BLOCKADD and DIFFMUT: per-round offsets the DNA modifier uses.</summary>
    public int BlockAdd { get; private set; }
    public int DiffMut { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => SetupGenetics());
        // After the bloodstream and SS14's forensic DNA, so the unique enzymes reach the blood.
        SubscribeLocalEvent<VgDnaComponent, MapInitEvent>(OnMapInit,
            after: new[] { typeof(Content.Shared.Body.Systems.BloodstreamSystem), typeof(Content.Shared.Forensics.Systems.ForensicsSystem) });

        InitializeEffects();
        SetupGenetics();
    }

    /// <summary>vg13 setupgenetics(): deal the SE blocks out to the named genes for this round.</summary>
    public void SetupGenetics()
    {
        _blocks.Clear();
        _bounds.Clear();
        _goodBlocks.Clear();
        _badBlocks.Clear();

        BlockAdd = _random.Prob(0.5f) ? _random.Next(-300, 301) : 0;
        DiffMut = _random.Prob(0.75f) ? _random.Next(0, 21) : 0;

        var left = Enumerable.Range(1, VgDna.SeLength - 1).ToList();
        foreach (var (name, bounds, good) in BlockTable)
        {
            if (left.Count == 0)
                break;

            var block = _random.PickAndTake(left);
            _blocks[name] = block;
            _bounds[block] = bounds;
            (good ? _goodBlocks : _badBlocks).Add(block);
        }

        _blocks["MONKEY"] = VgDna.MonkeyBlock;
    }

    /// <summary>The block a gene's name was dealt this round, or 0 (vg13: unassigned genes are always off).</summary>
    public int GetBlock(string name)
    {
        return _blocks.GetValueOrDefault(name);
    }

    public int GetBlock(VgGenePrototype gene) => GetBlock(gene.Block);

    public IEnumerable<VgGenePrototype> Genes => _prototypes.EnumeratePrototypes<VgGenePrototype>();

    public VgDnaBounds GetBounds(int block) => _bounds.GetValueOrDefault(block, VgDna.Default);

    #region Blocks

    public int GetSEValue(VgDnaComponent dna, int block)
    {
        return block <= 0 || block > dna.SE.Count ? 0 : dna.SE[block - 1];
    }

    public void SetSEValue(Entity<VgDnaComponent> ent, int block, int value)
    {
        if (block <= 0 || block > ent.Comp.SE.Count)
            return;

        ent.Comp.SE[block - 1] = Math.Clamp(value, 0, VgDna.MaxValue);
        Dirty(ent);
    }

    /// <summary>vg13 GetSEState(): on at or above the block's on bound.</summary>
    public bool GetSEState(VgDnaComponent dna, int block)
    {
        return block > 0 && GetSEValue(dna, block) >= GetBounds(block).OnLower;
    }

    /// <summary>vg13 SetSEState(): a random value in the on or off range.</summary>
    public void SetSEState(Entity<VgDnaComponent> ent, int block, bool on)
    {
        if (block <= 0)
            return;

        var bounds = GetBounds(block);
        SetSEValue(ent, block, on ? _random.Next(bounds.OnLower, VgDna.MaxValue + 1) : _random.Next(1, bounds.OffUpper + 1));
    }

    public int GetUIValue(VgDnaComponent dna, int block)
    {
        return block <= 0 || block > dna.UI.Count ? 0 : dna.UI[block - 1];
    }

    public void SetUIValue(Entity<VgDnaComponent> ent, int block, int value)
    {
        if (block <= 0 || block > ent.Comp.UI.Count)
            return;

        ent.Comp.UI[block - 1] = Math.Clamp(value, 0, VgDna.MaxValue);
        Dirty(ent);
    }

    /// <summary>vg13 GetUIState(): the gender block, on (female) at or above 2050.</summary>
    public bool GetUIState(VgDnaComponent dna, int block)
    {
        return GetUIValue(dna, block) >= VgDna.Default.OnLower;
    }

    #endregion

    #region Setup

    private void OnMapInit(Entity<VgDnaComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.Ready)
            ReadyDna(ent, null);
    }

    /// <summary>
    ///     vg13 ready_dna(): the identity from how the mob looks, structural enzymes all off, the unique enzymes from
    ///     the real name and a blood type.
    /// </summary>
    public void ReadyDna(Entity<VgDnaComponent> ent, HumanoidCharacterProfile? profile)
    {
        var dna = ent.Comp;
        if (dna.SE.Count != VgDna.SeLength)
        {
            // vg13 ResetSE(): every block well into its off range.
            dna.SE = Enumerable.Range(0, VgDna.SeLength).Select(_ => _random.Next(1, 1025)).ToList();
        }

        ResetUI(dna, profile);

        if (TryComp<HumanoidProfileComponent>(ent, out var humanoid))
        {
            dna.Species = humanoid.Species;
        }
        else if (!dna.Ready)
        {
            // vg13 monkey New(): a monkey's monkey block is on, and it knows what it would grow up to be.
            dna.Species = dna.GreaterForm ?? "Human";
            if (_blocks.TryGetValue("MONKEY", out var monkey))
                dna.SE[monkey - 1] = _random.Next(0xDAC, VgDna.MaxValue + 1);
        }

        if (!dna.Ready)
        {
            dna.BloodType = PickBloodType();
            dna.DormantGenes.Clear();
            dna.ActiveGenes.Clear();
            dna.Mutations.Clear();
        }

        SetRealName(ent, Name(ent));
        dna.Ready = true;
        Dirty(ent);

        if (!HasComp<HumanoidProfileComponent>(ent))
            ActivateMonkeyQuietly(ent);
    }

    /// <summary>vg13: unique_enzymes = md5(real_name). SS14's forensic DNA shows the same string.</summary>
    public void SetRealName(Entity<VgDnaComponent> ent, string name)
    {
        ent.Comp.RealName = name;
        ent.Comp.UniqueEnzymes = Md5(name);
        Dirty(ent);

        if (TryComp<DnaComponent>(ent, out var forensic))
        {
            forensic.DNA = ent.Comp.UniqueEnzymes;
            Dirty(ent, forensic);
            var ev = new GenerateDnaEvent { Owner = ent.Owner, DNA = forensic.DNA };
            RaiseLocalEvent(ent, ref ev);
        }
    }

    public static string Md5(string text)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>vg13 random_blood_type(): by how common each one is.</summary>
    private string PickBloodType()
    {
        var roll = _random.Next(BloodTypeWeights.Sum());
        for (var i = 0; i < BloodTypes.Length; i++)
        {
            roll -= BloodTypeWeights[i];
            if (roll < 0)
                return BloodTypes[i];
        }

        return BloodTypes[0];
    }

    /// <summary>vg13 ResetUIFrom(): hair, beard, eyes, skin tone, gender and styles as blocks; random if unknown.</summary>
    private void ResetUI(VgDnaComponent dna, HumanoidCharacterProfile? profile)
    {
        var ui = Enumerable.Range(0, VgDna.UiLength).Select(_ => _random.Next(0, VgDna.MaxValue + 1)).ToList();
        ui[VgDna.UiSkinTone - 1] = VgDna.FromRange(_random.Next(1, 221), 220);

        if (profile != null)
        {
            var appearance = profile.Appearance;
            var hair = FindMarking(appearance, HumanoidVisualLayers.Hair);
            var beard = FindMarking(appearance, HumanoidVisualLayers.FacialHair);

            SetColour(ui, VgDna.UiHairR, hair?.MarkingColors.FirstOrDefault() ?? Color.Black);
            SetColour(ui, VgDna.UiBeardR, beard?.MarkingColors.FirstOrDefault() ?? Color.Black);
            SetColour(ui, VgDna.UiEyesR, appearance.EyeColor);

            // vg13 s_tone runs from 35 (palest) down to -185; the block holds 35 - s_tone of 220.
            ui[VgDna.UiSkinTone - 1] = _prototypes.TryIndex(profile.Species, out var species) &&
                                       _prototypes.TryIndex(species.SkinColoration, out var coloration) &&
                                       coloration.Strategy.InputType == SkinColorationStrategyInput.Unary
                ? VgDna.FromRange(coloration.Strategy.ToUnary(appearance.SkinColor) * 2.2f, 220)
                : VgDna.FromRange((1 - Color.ToHsv(appearance.SkinColor).Z) * 220, 220);

            ui[VgDna.UiGender - 1] = profile.Sex == Sex.Female
                ? _random.Next(VgDna.Default.OnLower, VgDna.MaxValue + 1)
                : _random.Next(1, VgDna.Default.OffUpper + 1);

            ui[VgDna.UiHairStyle - 1] = StyleBlock(hair, HumanoidVisualLayers.Hair);
            ui[VgDna.UiBeardStyle - 1] = StyleBlock(beard, HumanoidVisualLayers.FacialHair);
        }

        dna.UI = ui;
    }

    private static Marking? FindMarking(HumanoidCharacterAppearance appearance, HumanoidVisualLayers layer)
    {
        foreach (var layers in appearance.Markings.Values)
        {
            if (layers.TryGetValue(layer, out var markings) && markings.Count > 0)
                return markings[0];
        }

        return null;
    }

    private static void SetColour(List<int> ui, int first, Color colour)
    {
        ui[first - 1] = VgDna.FromRange(colour.R, 1);
        ui[first] = VgDna.FromRange(colour.G, 1);
        ui[first + 1] = VgDna.FromRange(colour.B, 1);
    }

    /// <summary>vg13 SetUIValueRange(style index, style count).</summary>
    private int StyleBlock(Marking? marking, HumanoidVisualLayers layer)
    {
        var styles = _prototypes.EnumeratePrototypes<MarkingPrototype>()
            .Where(m => m.BodyPart == layer)
            .Select(m => m.ID)
            .OrderBy(id => id)
            .ToList();

        var index = marking == null ? 0 : styles.IndexOf(marking.Value.MarkingId) + 1;
        return VgDna.FromRange(Math.Max(index, 1), Math.Max(styles.Count, 1));
    }

    /// <summary>
    ///     vg13 new_player.dm: character setup's handicaps are their genes' blocks turned on, then a forced
    ///     mutation check.
    /// </summary>
    public void ApplyHandicaps(Entity<VgDnaComponent> ent, VgDisability disabilities)
    {
        foreach (var (disability, gene) in HandicapGenes)
        {
            if ((disabilities & disability) != 0 && _prototypes.TryIndex(gene, out var proto))
                SetSEState(ent, GetBlock(proto), true);
        }

        DomutCheck(ent, forced: true);
    }

    #endregion

    #region Mutations

    /// <summary>vg13 domutcheck(): every gene to the state its block says.</summary>
    public void DomutCheck(Entity<VgDnaComponent> ent, bool forced = false)
    {
        foreach (var gene in Genes)
        {
            Domutation(ent, gene, forced);
        }
    }

    /// <summary>vg13 genemutcheck(): one block's gene.</summary>
    public void GeneMutCheck(Entity<VgDnaComponent> ent, int block, bool forced = false)
    {
        foreach (var gene in Genes)
        {
            if (GetBlock(gene) == block)
                Domutation(ent, gene, forced);
        }
    }

    /// <summary>vg13 domutation(): turn a gene on or off if its block changed.</summary>
    public void Domutation(Entity<VgDnaComponent> ent, VgGenePrototype gene, bool forced = false)
    {
        var block = GetBlock(gene);
        if (block <= 0)
            return;

        var dna = ent.Comp;
        var always = (gene.Flags & VgGeneFlags.AlwaysActivate) != 0;
        var active = always || GetSEState(dna, block);
        var prior = dna.ActiveGenes.Contains(gene.ID);

        if (active == prior && !always)
            return;

        if (active)
        {
            if (!CanActivate(ent, gene, forced))
                return;

            if (dna.DormantGenes.Remove(block))
                Tell(ent, Loc.GetString("vg-gene-dormant-awakens"), "rose");

            Activate(ent, gene);
            dna.ActiveGenes.Add(gene.ID);
        }
        else
        {
            if ((gene.Flags & VgGeneFlags.Natural) != 0)
                return;

            Deactivate(ent, gene);
            dna.ActiveGenes.Remove(gene.ID);
        }

        Dirty(ent);
        var ev = new VgGenesChangedEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>vg13 can_activate(): disabilities always, basic genes on a roll unless forced.</summary>
    private bool CanActivate(Entity<VgDnaComponent> ent, VgGenePrototype gene, bool forced)
    {
        if (gene.Species.Count > 0 && !gene.Species.Contains(ent.Comp.Species))
            return false;

        foreach (var blocker in gene.BlockedBy)
        {
            if (ent.Comp.Mutations.Contains(blocker))
                return false;
        }

        if (gene.BlockedByDisability != VgDisability.None && TryComp<VgHandicapsComponent>(ent, out var handicaps) &&
            (handicaps.Disabilities & gene.BlockedByDisability) != 0)
        {
            return false;
        }

        var prob = gene.ActivationProb;
        if (gene.RivalMutation is { } rival && ent.Comp.Mutations.Contains(rival))
        {
            if (forced)
                return false;

            prob = gene.RivalActivationProb;
        }

        return gene.Kind == VgGeneKind.Disability || forced || _random.Prob(prob / 100f);
    }

    private static readonly Robust.Shared.Audio.SoundSpecifier NoirMusic =
        new Robust.Shared.Audio.SoundPathSpecifier("/Audio/_VG/Misc/noirdarkcoffee.ogg");

    private void Activate(Entity<VgDnaComponent> ent, VgGenePrototype gene)
    {
        if (gene.Mutation != null)
            ent.Comp.Mutations.Add(gene.Mutation);

        // vg13 noir activate(): the player hears the noir theme.
        if (gene.Mutation == VgMutations.Noir)
            EntityManager.System<Robust.Shared.Audio.Systems.SharedAudioSystem>().PlayGlobal(NoirMusic, Robust.Shared.Player.Filter.Entities(ent), false);

        if (gene.Disability != VgDisability.None)
            _handicaps.Add(ent, gene.Disability);

        foreach (var effect in gene.StatusEffects)
        {
            _statusEffects.TrySetStatusEffectDuration(ent, effect);
        }

        var added = new List<string>();
        foreach (var (name, entry) in gene.Components)
        {
            if (HasComp(ent, entry.Component.GetType()))
                continue;

            added.Add(name);
            var comp = (Component) _serialization.CreateCopy(entry.Component, notNullableOverride: true);
            AddComp(ent, comp);
        }
        ent.Comp.GrantedComponents[gene.ID] = added;

        foreach (var action in gene.Actions)
        {
            if (ent.Comp.GrantedActions.ContainsKey(action))
                continue;

            EntityUid? actionEnt = null;
            if (_actions.AddAction(ent, ref actionEnt, action) && actionEnt != null)
                ent.Comp.GrantedActions[action] = actionEnt.Value;
        }

        OnActivated(ent, gene);

        if (gene.ActivationMessages.Count > 0 && !_silent)
        {
            var message = Loc.GetString(_random.Pick(gene.ActivationMessages));
            Tell(ent, message, gene.Kind == VgGeneKind.Disability ? "warning" : "notice");
        }
    }

    private void Deactivate(Entity<VgDnaComponent> ent, VgGenePrototype gene)
    {
        if (gene.Mutation != null)
            ent.Comp.Mutations.Remove(gene.Mutation);

        if (gene.Disability != VgDisability.None)
            _handicaps.Remove(ent, gene.Disability);

        foreach (var effect in gene.StatusEffects)
        {
            _statusEffects.TryRemoveStatusEffect(ent, effect);
        }

        if (ent.Comp.GrantedComponents.Remove(gene.ID, out var granted))
        {
            foreach (var name in granted)
            {
                RemComp(ent, gene.Components[name].Component.GetType());
            }
        }

        foreach (var action in gene.Actions)
        {
            if (ent.Comp.GrantedActions.Remove(action, out var actionEnt))
                _actions.RemoveAction(ent.Owner, actionEnt);
        }

        OnDeactivated(ent, gene);

        if (gene.DeactivationMessages.Count > 0 && !_silent)
        {
            var message = Loc.GetString(_random.Pick(gene.DeactivationMessages));
            Tell(ent, message, gene.Kind == VgGeneKind.Disability ? "warning" : "notice");
        }
    }

    public bool HasGene(EntityUid uid, ProtoId<VgGenePrototype> gene)
    {
        return TryComp<VgDnaComponent>(uid, out var dna) && dna.ActiveGenes.Contains(gene);
    }

    public bool HasMutation(EntityUid uid, string mutation)
    {
        return TryComp<VgDnaComponent>(uid, out var dna) && dna.Mutations.Contains(mutation);
    }

    /// <summary>vg13 randmutb(): a random bad gene's block on.</summary>
    public void RandMutBad(Entity<VgDnaComponent> ent)
    {
        if (_badBlocks.Count > 0)
            SetSEState(ent, _random.Pick(_badBlocks), true);
    }

    /// <summary>vg13 randmutg(): a random good gene's block on.</summary>
    public void RandMutGood(Entity<VgDnaComponent> ent)
    {
        if (_goodBlocks.Count > 0)
            SetSEState(ent, _random.Pick(_goodBlocks), true);
    }

    /// <summary>vg13 randmuti(): a random identity block to a random value.</summary>
    public void RandMutIdentity(Entity<VgDnaComponent> ent)
    {
        SetUIValue(ent, _random.Next(1, VgDna.UiLength + 1), _random.Next(1, VgDna.MaxValue + 1));
    }

    /// <summary>vg13 scramble(): each block but the last re-rolled with this chance; SE then gets a mutation check.</summary>
    public void Scramble(Entity<VgDnaComponent> ent, bool identity, float chance)
    {
        var length = identity ? VgDna.UiLength : VgDna.SeLength;
        for (var i = 1; i <= length - 1; i++)
        {
            if (!_random.Prob(chance))
                continue;

            if (identity)
                SetUIValue(ent, i, _random.Next(1, VgDna.MaxValue + 1));
            else
                SetSEValue(ent, i, _random.Next(1, VgDna.MaxValue + 1));
        }

        if (!identity)
            DomutCheck(ent);
    }

    /// <summary>vg13 GiveRandomSE(): a random gene of the kind asked for, optionally asleep until a mutation check.</summary>
    public void GiveRandomGene(Entity<VgDnaComponent> ent, bool? good = null, bool dormant = false)
    {
        var blocks = Genes
            .Where(g => (g.Flags & VgGeneFlags.Unnatural) == 0 && (good == null || g.Good == good))
            .Select(GetBlock)
            .Where(b => b > 0)
            .ToList();

        if (blocks.Count == 0)
            return;

        var block = _random.Pick(blocks);
        if (dormant)
            ent.Comp.DormantGenes.Add(block);

        SetSEState(ent, block, true);
    }

    /// <summary>
    ///     vg13 DormantGenes(): now and then a crew member carries a gene that isn't on yet, and wakes (with a shiver)
    ///     at their next mutation check. Round-start odds: 2% a bad one, and of those 10% a good one too.
    /// </summary>
    public void DormantGenes(Entity<VgDnaComponent> ent, float badProb = 0.02f, float goodIfBad = 0.1f,
        float goodProb = 0f, float badIfGood = 0f)
    {
        if (_random.Prob(badProb))
        {
            GiveRandomGene(ent, good: false, dormant: true);
            if (_random.Prob(goodIfBad))
                GiveRandomGene(ent, good: true, dormant: true);
        }

        if (_random.Prob(goodProb))
        {
            GiveRandomGene(ent, good: true, dormant: true);
            if (_random.Prob(badIfGood))
                GiveRandomGene(ent, good: false, dormant: true);
        }
    }

    #endregion

    /// <summary>vg13 to_chat() with a span class.</summary>
    private void Tell(EntityUid uid, string message, string spanClass)
    {
        _popup.Self(uid, $"<span class='{spanClass}'>{message}</span>", null);
    }
}

/// <summary>Raised on a mob when one of its genes turned on or off.</summary>
[ByRefEvent]
public record struct VgGenesChangedEvent;
