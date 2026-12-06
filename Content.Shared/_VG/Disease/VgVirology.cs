using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 blood data["virus2"] and data["immunity"]: the pathogens a blood sample carries (strain keys, which the server
///     resolves to the strains it remembers) and its donor's immune system. Pathogens are server-side, so the client only
///     ever sees the keys.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgPathogenData : ReagentData
{
    /// <summary>
    ///     Strain keys, "uniqueID-subID".
    /// </summary>
    [DataField]
    public List<string> Strains = new();

    /// <summary>
    ///     vg13 immunity[2]: the donor's antibody concentrations, or null when the sample has no immune data.
    /// </summary>
    [DataField]
    public Dictionary<string, float>? Antibodies;

    /// <summary>
    ///     vg13 immunity[1]: the donor's immune strength.
    /// </summary>
    [DataField]
    public float ImmuneStrength;

    public override ReagentData Clone()
    {
        return new VgPathogenData
        {
            Strains = new List<string>(Strains),
            Antibodies = Antibodies == null ? null : new Dictionary<string, float>(Antibodies),
            ImmuneStrength = ImmuneStrength,
        };
    }

    public override bool Equals(ReagentData? other)
    {
        if (other is not VgPathogenData data)
            return false;

        if (!Strains.SequenceEqual(data.Strains) || !ImmuneStrength.Equals(data.ImmuneStrength))
            return false;

        if (Antibodies == null || data.Antibodies == null)
            return Antibodies == data.Antibodies;

        return Antibodies.Count == data.Antibodies.Count &&
               Antibodies.All(kv => data.Antibodies.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value));
    }

    public override int GetHashCode()
    {
        var hash = ImmuneStrength.GetHashCode();
        foreach (var strain in Strains)
        {
            hash = hash * 31 + strain.GetHashCode();
        }

        return hash;
    }
}

/// <summary>
///     vg13 vaccine data["antigen"]: the antigens a vaccine raises antibodies against.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgVaccineData : ReagentData
{
    [DataField]
    public List<string> Antigens = new();

    public override ReagentData Clone()
    {
        return new VgVaccineData { Antigens = new List<string>(Antigens) };
    }

    public override bool Equals(ReagentData? other)
    {
        return other is VgVaccineData data && Antigens.SequenceEqual(data.Antigens);
    }

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var antigen in Antigens)
        {
            hash = hash * 31 + antigen.GetHashCode();
        }

        return hash;
    }
}

/// <summary>
///     Raised on a mob when a syringe draws <see cref="Drawn"/> from its blood, before it goes into the syringe: vg13
///     take_blood() puts the donor's blood-borne pathogens and immune system into the sample.
/// </summary>
[ByRefEvent]
public readonly record struct VgBloodDrawnEvent(Solution Drawn);

/// <summary>
///     Which vg13 virology sprite <see cref="VgVirologyVisualsComponent"/> draws.
/// </summary>
public enum VgVirologyKind : byte
{
    Dish,
    Incubator,
    Centrifuge,
    Analyser,
    Splicer,
}

/// <summary>
///     vg13 virology update_icon()s, drawn on the client from appearance data.
/// </summary>
[RegisterComponent]
public sealed partial class VgVirologyVisualsComponent : Component
{
    [DataField(required: true)]
    public VgVirologyKind Kind;
}

[Serializable, NetSerializable]
public enum VgVirologyVisuals : byte
{
    /// <summary>
    ///     The machine's base icon state (vg13 icon_state), or the dish's <see cref="VgDishVisual"/>.
    /// </summary>
    State,
    Dish,
    Slots,
    Special,
}

/// <summary>
///     vg13 virusdish update_icon(): what grows in it, how much, whether it's open and what its sticker says.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct VgDishVisual(bool Virus, Color Color, int Pattern, Color PatternColor, float Growth, bool Open,
    bool Analysed, bool Outdated);

/// <summary>
///     One incubator slot's dish and lights, one centrifuge vial, or the analyser's dish.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct VgSlotVisual(bool Virus, Color Color, int Gauge, bool Grown, bool GrownUpdate, bool Dry,
    bool Major, bool Minor, float Fill);

/// <summary>
///     The slots of an incubator or centrifuge, an empty slot being null. A class so appearance compares it by value.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSlotVisuals(List<VgSlotVisual?> slots) : IEquatable<VgSlotVisuals>
{
    public readonly List<VgSlotVisual?> Slots = slots;

    // Serialization copies appearance data and needs an empty constructor.
    public VgSlotVisuals() : this(new List<VgSlotVisual?>())
    {
    }

    public bool Equals(VgSlotVisuals? other)
    {
        return other != null && Slots.SequenceEqual(other.Slots);
    }

    public override bool Equals(object? obj)
    {
        return obj is VgSlotVisuals other && Equals(other);
    }

    public override int GetHashCode()
    {
        return Slots.Count;
    }
}

[Serializable, NetSerializable]
public enum VgIncubatorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgCentrifugeUiKey : byte
{
    Key,
}

/// <summary>
///     vg13 dish_incubator.tmpl's data.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgIncubatorState(bool on, bool canFocus, int focus, List<VgIncubatorDishState?> dishes) : BoundUserInterfaceState
{
    public readonly bool On = on;
    public readonly bool CanFocus = canFocus;
    public readonly int Focus = focus;
    public readonly List<VgIncubatorDishState?> Dishes = dishes;
}

[Serializable, NetSerializable]
public readonly record struct VgIncubatorDishState(string Name, float Growth, float Reagents, int Major, float Strength,
    float Robustness, float Effects);

[Serializable, NetSerializable]
public sealed class VgIncubatorPowerMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgIncubatorSlotMessage(int slot, VgIncubatorAction action) : BoundUserInterfaceMessage
{
    public readonly int Slot = slot;
    public readonly VgIncubatorAction Action = action;
}

[Serializable, NetSerializable]
public enum VgIncubatorAction : byte
{
    Insert,
    Eject,
    Examine,
    Flush,
}

/// <summary>
///     vg13 changefocus: the stage the incubator focuses effect mutations on, 0 for none.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgIncubatorFocusMessage(int stage) : BoundUserInterfaceMessage
{
    public readonly int Stage = stage;
}

/// <summary>
///     vg13 disease_isolation_centrifuge.tmpl's data.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgCentrifugeState(bool on, float imbalance, float efficiency, float baseEfficiency,
    List<VgCentrifugeVialState?> vials) : BoundUserInterfaceState
{
    public readonly bool On = on;
    public readonly float Imbalance = imbalance;
    public readonly float Efficiency = efficiency;
    public readonly float BaseEfficiency = baseEfficiency;
    public readonly List<VgCentrifugeVialState?> Vials = vials;
}

/// <summary>
///     One vial: what's in it, and its task if it has one. Where vg13 asked with an input() which pathogen to isolate
///     and which antibody to synthesize, the choices are listed with the vial.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgCentrifugeVialState
{
    public string Name = string.Empty;

    /// <summary>
    ///     "blood", "vaccine" or null.
    /// </summary>
    public string? Reagent;

    public string Vaccines = string.Empty;

    /// <summary>
    ///     Pathogen names by strain key.
    /// </summary>
    public List<VgCentrifugeChoice> Pathogens = new();

    /// <summary>
    ///     Antibodies at 30% or more, with their concentration.
    /// </summary>
    public List<VgCentrifugeChoice> Antibodies = new();

    public bool PoorImmunity;

    public bool? TaskDish;
    public string TaskTarget = string.Empty;
    public float TaskProgress;
}

/// <summary>
///     A pathogen to isolate (its strain key and name) or an antibody to synthesize (its antigen and concentration).
/// </summary>
[Serializable, NetSerializable]
public readonly record struct VgCentrifugeChoice(string Id, string Name, float Level);

[Serializable, NetSerializable]
public sealed class VgCentrifugePowerMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VgCentrifugeVialMessage(int slot, VgCentrifugeAction action, string target = "") : BoundUserInterfaceMessage
{
    public readonly int Slot = slot;
    public readonly VgCentrifugeAction Action = action;

    /// <summary>
    ///     The strain key to isolate or the antigen to synthesize.
    /// </summary>
    public readonly string Target = target;
}

[Serializable, NetSerializable]
public enum VgCentrifugeAction : byte
{
    Insert,
    Eject,
    Isolate,
    Vaccine,
    Interrupt,
}

/// <summary>
///     vg13 /datum/browser popups the server opens for one player: a dish's analysis, its sticker.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgBrowserPageEvent(string title, string html, int width, int height) : EntityEventArgs
{
    public readonly string Title = title;
    public readonly string Html = html;
    public readonly int Width = width;
    public readonly int Height = height;
}

/// <summary>
///     vg13 diseaseanalyser attack_hand()'s do_after(5 SECONDS).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgAnalyseDishDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum VgSplicerUiKey : byte
{
    Key,
}

/// <summary>
///     vg13 nano/templates/disease_splicer.tmpl's data.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSplicerState(bool splicing, bool scanning, bool burning, string? dishName, string? memory,
    string? dishError, List<VgSplicerEffect> effects) : BoundUserInterfaceState
{
    public readonly bool Splicing = splicing;
    public readonly bool Scanning = scanning;
    public readonly bool Burning = burning;
    public readonly string? DishName = dishName;
    public readonly string? Memory = memory;

    /// <summary>
    ///     A locale key, or null when the dish's symptoms can be worked on.
    /// </summary>
    public readonly string? DishError = dishError;

    public readonly List<VgSplicerEffect> Effects = effects;
}

[Serializable, NetSerializable]
public readonly record struct VgSplicerEffect(int Stage, string Name);

[Serializable, NetSerializable]
public sealed class VgSplicerMessage(VgSplicerAction action, int stage = 0) : BoundUserInterfaceMessage
{
    public readonly VgSplicerAction Action = action;
    public readonly int Stage = stage;
}

[Serializable, NetSerializable]
public enum VgSplicerAction : byte
{
    EraseBuffer,
    EjectDish,
    Extract,
    Splice,
    Burn,
}
