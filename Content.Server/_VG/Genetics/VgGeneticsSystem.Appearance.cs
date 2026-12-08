using System.Linq;
using Content.Shared._VG.Genetics;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13 UpdateAppearance() and update_dna_from_appearance(): the UI blocks are how a mob looks (hair and beard
///     colour and style, skin tone, eye colour, gender), on SS14's visual body.
/// </summary>
public sealed partial class VgGeneticsSystem
{
    [Dependency] private SharedVisualBodySystem _visualBody = default!;

    /// <summary>vg13 update_body(): husk_color_mod, rgb(96,88,80).</summary>
    public static readonly Color HuskTone = Color.FromHex("#605850");

    /// <summary>vg13 update_body(): hulk_color_mod, rgb(48,224,40).</summary>
    public static readonly Color HulkTone = Color.FromHex("#30E028");

    private static readonly HashSet<HumanoidVisualLayers> HairLayers = new() { HumanoidVisualLayers.Hair, HumanoidVisualLayers.FacialHair };

    /// <summary>vg13 UpdateAppearance(): the mob takes on the look its UI blocks describe.</summary>
    public void UpdateAppearance(Entity<VgDnaComponent> ent)
    {
        var ui = ent.Comp.UI;
        if (ui.Count != VgDna.UiLength ||
            !_visualBody.TryGatherMarkingsData(ent.Owner, HairLayers, out var profiles, out var markingData, out var applied))
        {
            return;
        }

        var female = GetUIState(ent.Comp, VgDna.UiGender);
        var eyes = GetColour(ui, VgDna.UiEyesR);
        var strategy = SkinStrategy(ent);

        // vg13 update_body(): a husk's or a hulk's colour instead of the skin tone.
        Color? tone = null;
        if (TryComp<Content.Shared._VG.Body.VgBodyComponent>(ent, out var body) && body.Husk)
            tone = HuskTone;
        else if (ent.Comp.Mutations.Contains(VgMutations.Hulk))
            tone = HulkTone;

        var newProfiles = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, OrganProfileData>();
        foreach (var (category, profile) in profiles)
        {
            var skin = profile.SkinColor;
            if (strategy is { InputType: SkinColorationStrategyInput.Unary })
                skin = strategy.FromUnary(VgDna.ToRange(ui[VgDna.UiSkinTone - 1], 220) / 2.2f);
            if (tone is { } t)
                skin = t;

            newProfiles[category] = profile with
            {
                Sex = female ? Sex.Female : Sex.Male,
                EyeColor = eyes,
                SkinColor = skin,
            };
        }

        _visualBody.ApplyProfiles(ent, newProfiles);

        var newMarkings = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (category, data) in markingData)
        {
            var layers = applied.TryGetValue(category, out var current)
                ? current.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList())
                : new Dictionary<HumanoidVisualLayers, List<Marking>>();

            var changed = false;
            changed |= SetStyle(layers, data, HumanoidVisualLayers.Hair, ui[VgDna.UiHairStyle - 1], GetColour(ui, VgDna.UiHairR), female);
            changed |= SetStyle(layers, data, HumanoidVisualLayers.FacialHair, ui[VgDna.UiBeardStyle - 1], GetColour(ui, VgDna.UiBeardR), female);
            if (changed)
                newMarkings[category] = layers;
        }

        if (newMarkings.Count > 0)
            _visualBody.ApplyMarkings(ent, newMarkings);
    }

    /// <summary>vg13 my_appearance eye colour change then update_body(): returns the colour it had, or null without DNA.</summary>
    public Color? SetEyeColor(EntityUid uid, Color colour)
    {
        if (!TryComp<VgDnaComponent>(uid, out var dna) || dna.UI.Count != VgDna.UiLength)
            return null;

        var old = GetColour(dna.UI, VgDna.UiEyesR);
        SetColour(dna.UI, VgDna.UiEyesR, colour);
        Dirty(uid, dna);
        UpdateAppearance((uid, dna));
        return old;
    }

    /// <summary>vg13 update_dna_from_appearance(): the UI blocks follow how the mob looks now.</summary>
    public void UpdateDnaFromAppearance(Entity<VgDnaComponent> ent)
    {
        var ui = ent.Comp.UI;
        if (ui.Count != VgDna.UiLength ||
            !_visualBody.TryGatherMarkingsData(ent.Owner, HairLayers, out var profiles, out _, out var applied))
        {
            return;
        }

        Marking? hair = null, beard = null;
        foreach (var layers in applied.Values)
        {
            if (hair == null && layers.TryGetValue(HumanoidVisualLayers.Hair, out var h) && h.Count > 0)
                hair = h[0];
            if (beard == null && layers.TryGetValue(HumanoidVisualLayers.FacialHair, out var b) && b.Count > 0)
                beard = b[0];
        }

        SetColour(ui, VgDna.UiHairR, hair?.MarkingColors.FirstOrDefault() ?? Color.Black);
        SetColour(ui, VgDna.UiBeardR, beard?.MarkingColors.FirstOrDefault() ?? Color.Black);
        ui[VgDna.UiHairStyle - 1] = StyleBlock(hair, HumanoidVisualLayers.Hair);
        ui[VgDna.UiBeardStyle - 1] = StyleBlock(beard, HumanoidVisualLayers.FacialHair);

        if (profiles.Values.FirstOrDefault() is var profile && profiles.Count > 0)
        {
            SetColour(ui, VgDna.UiEyesR, profile.EyeColor);
            ui[VgDna.UiSkinTone - 1] = SkinBlock(ent, profile.SkinColor);
            ui[VgDna.UiGender - 1] = profile.Sex == Sex.Female
                ? Math.Max(ui[VgDna.UiGender - 1], VgDna.Default.OnLower)
                : Math.Min(ui[VgDna.UiGender - 1], VgDna.Default.OffUpper);
        }

        Dirty(ent);
    }

    private ISkinColorationStrategy? SkinStrategy(EntityUid uid)
    {
        if (!TryComp<HumanoidProfileComponent>(uid, out var humanoid) ||
            !_prototypes.TryIndex(humanoid.Species, out var species) ||
            !_prototypes.TryIndex(species.SkinColoration, out var coloration))
        {
            return null;
        }

        return coloration.Strategy;
    }

    /// <summary>vg13's skin tone block: 35 - s_tone of 220, 0 the palest; SS14's human tone runs 0 to 100 the same way.</summary>
    private int SkinBlock(EntityUid uid, Color skin)
    {
        if (SkinStrategy(uid) is { InputType: SkinColorationStrategyInput.Unary } strategy)
            return VgDna.FromRange(strategy.ToUnary(skin) * 2.2f, 220);

        return VgDna.FromRange((1 - Color.ToHsv(skin).Z) * 220, 220);
    }

    private static Color GetColour(List<int> ui, int first)
    {
        return new Color(ui[first - 1] / (float) VgDna.MaxValue, ui[first] / (float) VgDna.MaxValue, ui[first + 1] / (float) VgDna.MaxValue);
    }

    /// <summary>
    ///     vg13 multicolor_skin_r/g/b: the skin colour of a species that has one (slime people), or null without a
    ///     visual body.
    /// </summary>
    public Color? GetSkinColor(EntityUid uid)
    {
        if (!_visualBody.TryGatherMarkingsData(uid, HairLayers, out var profiles, out _, out _))
            return null;

        foreach (var profile in profiles.Values)
        {
            return profile.SkinColor;
        }

        return null;
    }

    /// <summary>
    ///     vg13 multicolor_skin_r/g/b = ..., update_body().
    /// </summary>
    public void SetSkinColor(EntityUid uid, Color colour)
    {
        if (!_visualBody.TryGatherMarkingsData(uid, HairLayers, out var profiles, out _, out _))
            return;

        var newProfiles = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, OrganProfileData>();
        foreach (var (category, profile) in profiles)
        {
            newProfiles[category] = profile with { SkinColor = colour };
        }

        _visualBody.ApplyProfiles(uid, newProfiles);
    }

    /// <summary>
    ///     The marking ID of a hair layer's style, or null if bald or clean-shaven.
    /// </summary>
    public string? GetHairStyle(EntityUid uid, HumanoidVisualLayers layer)
    {
        if (!_visualBody.TryGatherMarkingsData(uid, HairLayers, out _, out _, out var applied))
            return null;

        foreach (var layers in applied.Values)
        {
            if (layers.TryGetValue(layer, out var markings) && markings.Count > 0)
                return markings[0].MarkingId;
        }

        return null;
    }

    /// <summary>
    ///     Recolours one hair layer's style and updates the UI blocks to match. Returns the colour it had, or null if
    ///     the layer has no style.
    /// </summary>
    public Color? SetHairColor(EntityUid uid, HumanoidVisualLayers layer, Color colour)
    {
        if (!_visualBody.TryGatherMarkingsData(uid, HairLayers, out _, out var markingData, out var applied))
            return null;

        Color? old = null;
        var newMarkings = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (category, data) in markingData)
        {
            if (!data.Layers.Contains(layer) || !applied.TryGetValue(category, out var current) ||
                !current.TryGetValue(layer, out var existing) || existing.Count == 0)
            {
                continue;
            }

            var layers = current.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList());
            var style = existing[0];
            old ??= style.MarkingColors.FirstOrDefault();
            layers[layer] = new List<Marking> { new(style.MarkingId, Enumerable.Repeat(colour, Math.Max(style.MarkingColors.Count, 1))) };
            newMarkings[category] = layers;
        }

        if (newMarkings.Count > 0)
            _visualBody.ApplyMarkings(uid, newMarkings);
        if (TryComp<VgDnaComponent>(uid, out var dna))
            UpdateDnaFromAppearance((uid, dna));
        return old;
    }

    /// <summary>
    ///     Sets one hair layer's style (a marking ID; null for bald or clean-shaven), keeping its colour, and updates
    ///     the UI blocks to match. Returns the style it had, or null if it had none.
    /// </summary>
    public string? SetHairStyle(EntityUid uid, HumanoidVisualLayers layer, string? marking)
    {
        if (!_visualBody.TryGatherMarkingsData(uid, HairLayers, out _, out var markingData, out var applied))
            return null;

        string? old = null;
        var newMarkings = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (category, data) in markingData)
        {
            if (!data.Layers.Contains(layer))
                continue;

            var layers = applied.TryGetValue(category, out var current)
                ? current.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList())
                : new Dictionary<HumanoidVisualLayers, List<Marking>>();
            var colour = Color.Black;
            if (layers.TryGetValue(layer, out var existing) && existing.Count > 0)
            {
                old ??= existing[0].MarkingId;
                colour = existing[0].MarkingColors.FirstOrDefault();
            }

            if (marking == null || !_prototypes.TryIndex<MarkingPrototype>(marking, out var style))
                layers[layer] = new List<Marking>();
            else
                layers[layer] = new List<Marking> { new(style.ID, Enumerable.Repeat(colour, Math.Max(style.Sprites.Count, 1))) };
            newMarkings[category] = layers;
        }

        if (newMarkings.Count > 0)
            _visualBody.ApplyMarkings(uid, newMarkings);
        if (TryComp<VgDnaComponent>(uid, out var dna))
            UpdateDnaFromAppearance((uid, dna));
        return old;
    }

    private bool SetStyle(Dictionary<HumanoidVisualLayers, List<Marking>> layers, OrganMarkingData data, HumanoidVisualLayers layer,
        int block, Color colour, bool female)
    {
        if (!data.Layers.Contains(layer))
            return false;

        var styles = _prototypes.EnumeratePrototypes<MarkingPrototype>()
            .Where(m => m.BodyPart == layer)
            .OrderBy(m => m.ID)
            .ToList();
        if (styles.Count == 0)
            return false;

        var index = VgDna.ToRange(block, styles.Count);
        if (index < 1)
        {
            // Bald or clean-shaven.
            layers[layer] = new List<Marking>();
            return true;
        }

        var style = styles[Math.Min(index, styles.Count) - 1];
        if (style.GroupWhitelist is { } groups && !groups.Contains(data.Group) ||
            style.SexRestriction is { } sex && sex != (female ? Sex.Female : Sex.Male))
        {
            // Not one this species or sex can have: keep the colour, not the style.
            if (layers.TryGetValue(layer, out var current) && current.Count > 0)
            {
                layers[layer] = new List<Marking> { new(current[0].MarkingId, Enumerable.Repeat(colour, current[0].MarkingColors.Count)) };
                return true;
            }

            return false;
        }

        layers[layer] = new List<Marking> { new(style.ID, Enumerable.Repeat(colour, Math.Max(style.Sprites.Count, 1))) };
        return true;
    }
}
