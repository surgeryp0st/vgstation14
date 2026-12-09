using System.Linq;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Cleaning;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Painting;

/// <summary>
///     vg13 paint data["color"] (and flax oil's data["alpha"], as the colour's alpha): the colour a unit of paint has.
///     All paint data counts as equal, so a container holds one entry of each paint, as vg13 holds one reagent of each
///     id; <see cref="VgPaint.Merge"/> mixes the colours when more is added.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgPaintData : ReagentData
{
    [DataField]
    public Color Color = Color.White;

    public override ReagentData Clone()
    {
        return new VgPaintData { Color = Color };
    }

    public override bool Equals(ReagentData? other)
    {
        return other is VgPaintData;
    }

    public override int GetHashCode()
    {
        return 0x7A1E7;
    }
}

/// <summary>
///     vg13 paint_light: how much a pigment glows. Radium and anthracene glow on a canvas; nano paint lights up floors.
/// </summary>
public enum VgPaintLight : byte
{
    None,
    Limited,
    Full,
}

/// <summary>
///     vg13's paint chemistry (reagents_paint.dm, Chemistry-Colours.dm): the colour data paints carry and how it mixes,
///     the special_behaviour()s that turn glue and flax oil into paint, and the colour a brush picks up from a mix of
///     pigments. Pure functions of a <see cref="Solution"/>, so SS14's solution code can call them (<c>// VG</c> hooks).
/// </summary>
public static class VgPaint
{
    public const string Acrylic = "acrylic";
    public const string NanoPaint = "nanopaint";
    public const string FlaxOil = "flax_oil";
    public const string Glue = "SpaceGlue";
    public const string Blood = "Blood";
    public const string BlackColor = "blackcolor";
    public const string Acetone = "Acetone";

    /// <summary>vg13 PAINT_CLEANER_THRESHOLD.</summary>
    public const float CleanerThreshold = 0.7f;

    public static readonly Color FlaxOilColor = Color.FromHex("#E6C530").WithAlpha(50 / 255f);

    /// <summary>
    ///     vg13 CHEMFLAG_PIGMENT: what a brush picks up the colour of.
    /// </summary>
    public static readonly HashSet<string> Pigments =
    [
        Acrylic, NanoPaint, FlaxOil, "Radium", Blood, "pomegranatejuice", "pomegranatesyrup", "Grenadine", BlackColor,
        "Ketchup", "Mayo", "Mustard", "anthracene", "colorful_reagent", "zeaxanthin",
    ];

    /// <summary>
    ///     vg13 reagent alpha where it isn't 255: how see-through a reagent is (mix_alpha_from_reagents()).
    /// </summary>
    public static readonly Dictionary<string, byte> Alphas = new()
    {
        ["Water"] = 128, ["Holywater"] = 128, ["limejuice"] = 170, ["LimeJuice"] = 170, ["watermelonjuice"] = 240,
        ["applejuice"] = 150, ["JuiceApple"] = 150, ["lemonjuice"] = 170, ["JuiceLemon"] = 170, ["Milk"] = 240,
        ["MilkChoco"] = 240, ["greyvodka"] = 64, ["junglejuice"] = 64, ["Honey"] = 200, ["royaljelly"] = 220,
        ["chillwax"] = 250, ["maplesyrup"] = 200, ["trinitrine"] = 142, ["vaccine"] = 200, ["ethylcyanoacrylate"] = 50,
        ["saline"] = 64, [Acetone] = 100,
    };

    public static VgPaintLight Light(string reagent)
    {
        return reagent switch
        {
            NanoPaint => VgPaintLight.Full,
            "Radium" or "anthracene" => VgPaintLight.Limited,
            _ => VgPaintLight.None,
        };
    }

    public static bool IsPaint(string reagent)
    {
        return reagent is Acrylic or NanoPaint or FlaxOil;
    }

    /// <summary>
    ///     The colour paint has when nothing says otherwise: white paint, yellowish flax oil.
    /// </summary>
    public static Color? DefaultColor(string reagent)
    {
        return reagent switch
        {
            Acrylic or NanoPaint => Color.White,
            FlaxOil => FlaxOilColor,
            _ => null,
        };
    }

    public static VgPaintData? Data(ReagentId reagent)
    {
        if (reagent.Data == null)
            return null;

        foreach (var data in reagent.Data)
        {
            if (data is VgPaintData paint)
                return paint;
        }

        return null;
    }

    /// <summary>
    ///     The paint's colour, or null for something that isn't paint.
    /// </summary>
    public static Color? ColorOf(ReagentId reagent)
    {
        return Data(reagent)?.Color ?? DefaultColor(reagent.Prototype);
    }

    public static ReagentId With(string reagent, Color color)
    {
        return new ReagentId(reagent, new List<ReagentData> { new VgPaintData { Color = color } });
    }

    /// <summary>
    ///     Paint added without colour data (from a recipe, a map, a dispenser) gets its default colour, so it mixes
    ///     with the paint already there.
    /// </summary>
    public static ReagentId Normalize(ReagentId reagent)
    {
        if (DefaultColor(reagent.Prototype) is not { } color || Data(reagent) != null)
            return reagent;

        var data = reagent.Data == null ? new List<ReagentData>() : new List<ReagentData>(reagent.Data);
        data.Add(new VgPaintData { Color = color });
        return new ReagentId(reagent.Prototype, data);
    }

    /// <summary>
    ///     vg13 handle_data_mix(): <paramref name="added"/> poured onto <paramref name="existing"/>. Acrylic and flax oil
    ///     blend in the RYB colour space, nano paint adds its light.
    /// </summary>
    public static ReagentId Merge(ReagentId existing, FixedPoint2 existingQuantity, ReagentId added, FixedPoint2 addedQuantity)
    {
        if (Data(existing) is not { } baseData || Data(added) is not { } addedData)
            return existing;

        var volume = existingQuantity.Float();
        var amount = addedQuantity.Float();
        var baseColor = baseData.Color;
        var addedColor = addedData.Color;
        Color mixed;
        switch (existing.Prototype.Id)
        {
            case NanoPaint:
                mixed = volume <= 0 ? addedColor : AddRgb(baseColor, addedColor, amount / volume);
                break;
            case FlaxOil:
                mixed = VgRyb.Blend(addedColor, baseColor, amount / (amount + volume));
                mixed = mixed.WithAlpha((baseColor.A * volume + addedColor.A * amount) / (amount + volume));
                break;
            default:
                mixed = VgRyb.Blend(addedColor, baseColor, amount / (amount + volume));
                break;
        }

        var data = existing.Data!.Select(d => d is VgPaintData ? new VgPaintData { Color = mixed } : d.Clone()).ToList();
        return new ReagentId(existing.Prototype, data);
    }

    /// <summary>
    ///     vg13 AddRGB(rgb1, rgb2, amount): each channel of <paramref name="b"/> brighter than <paramref name="a"/>'s
    ///     moves <paramref name="amount"/> of the way to it.
    /// </summary>
    public static Color AddRgb(Color a, Color b, float amount)
    {
        static float Channel(float x, float y, float amount)
        {
            return y <= x ? x : Math.Clamp(x + (y - x) * amount, 0, 1);
        }

        return new Color(Channel(a.R, b.R, amount), Channel(a.G, b.G, amount), Channel(a.B, b.B, amount));
    }

    #region special_behaviour()

    /// <summary>
    ///     vg13 handle_special_behaviours(), called whenever something was added: glue turns the pigments it's with into
    ///     acrylic, nano paint takes acrylic and flax oil into itself, flax oil takes the colour of what it's mixed with.
    /// </summary>
    public static void SpecialBehaviours(Solution solution)
    {
        if (solution.Contents.Count < 2)
            return;

        var any = false;
        foreach (var (reagent, _) in solution.Contents)
        {
            any |= reagent.Prototype.Id is Glue or NanoPaint or FlaxOil;
        }

        if (!any)
            return;

        var protoMan = IoCManager.Resolve<IPrototypeManager>();

        GlueIntoPaint(solution, protoMan);
        NanoPaintAbsorbs(solution);
        FlaxOilTakesColor(solution, protoMan);
    }

    private static int IndexOf(Solution solution, string reagent)
    {
        for (var i = 0; i < solution.Contents.Count; i++)
        {
            if (solution.Contents[i].Reagent.Prototype == reagent)
                return i;
        }

        return -1;
    }

    /// <summary>vg13 /datum/reagent/glue/special_behaviour().</summary>
    private static void GlueIntoPaint(Solution solution, IPrototypeManager protoMan)
    {
        var glue = IndexOf(solution, Glue);
        if (glue < 0)
            return;

        var others = solution.Contents
            .Where(r => r.Reagent.Prototype.Id is not (Acrylic or NanoPaint) && Pigments.Contains(r.Reagent.Prototype))
            .ToList();
        var volume = solution.Contents[glue].Quantity;
        if (MixColor(others, protoMan) is { } color)
        {
            solution.RemoveReagent(solution.Contents[glue].Reagent, volume);
            solution.AddReagent(With(Acrylic, color), volume);
            return;
        }

        // No pigments: glue only thickens the paint already there.
        var paint = solution.Contents.FindIndex(r => r.Reagent.Prototype.Id is Acrylic or NanoPaint);
        if (paint < 0)
            return;

        var target = solution.Contents[paint].Reagent;
        solution.RemoveReagent(solution.Contents[glue].Reagent, volume);
        solution.AddReagent(target, volume);
    }

    /// <summary>vg13 /datum/reagent/paint/nanopaint/special_behaviour().</summary>
    private static void NanoPaintAbsorbs(Solution solution)
    {
        var nano = IndexOf(solution, NanoPaint);
        if (nano < 0)
            return;

        foreach (var kind in new[] { Acrylic, FlaxOil })
        {
            var other = IndexOf(solution, kind);
            if (other < 0)
                continue;

            nano = IndexOf(solution, NanoPaint);
            var (nanoId, nanoVolume) = solution.Contents[nano];
            var (otherId, otherVolume) = solution.Contents[other];
            var color = AddRgb(ColorOf(otherId)!.Value, ColorOf(nanoId)!.Value, nanoVolume.Float() / otherVolume.Float());
            solution.RemoveReagent(otherId, otherVolume);
            solution.RemoveReagent(nanoId, nanoVolume);
            solution.AddReagent(With(NanoPaint, color), nanoVolume + otherVolume);
        }
    }

    /// <summary>vg13 /datum/reagent/flaxoil/special_behaviour().</summary>
    private static void FlaxOilTakesColor(Solution solution, IPrototypeManager protoMan)
    {
        var flax = IndexOf(solution, FlaxOil);
        if (flax < 0)
            return;

        // Glue turns flax oil into acrylic; the oil doesn't take glue's colour.
        var others = solution.Contents.Where(r => r.Reagent.Prototype.Id is not (FlaxOil or Glue)).ToList();
        if (others.Count == 0 || MixColor(others, protoMan, pigmentsOnly: false) is not { } target)
            return;

        var (id, quantity) = solution.Contents[flax];
        var own = ColorOf(id)!.Value;
        var color = VgRyb.Blend(own, target, 0.5f).WithAlpha((own.A + MixAlpha(others) / 255f) / 2);
        solution.Contents[flax] = new ReagentQuantity(With(FlaxOil, color), quantity);
    }

    #endregion

    #region Colours of a mix

    /// <summary>
    ///     The colour a reagent shows: its paint's, else its prototype's.
    /// </summary>
    public static Color ReagentColor(ReagentId reagent, IPrototypeManager protoMan)
    {
        if (ColorOf(reagent) is { } paint)
            return paint;
        return protoMan.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto) ? proto.SubstanceColor : Color.White;
    }

    /// <summary>
    ///     vg13 mix_color_from_reagents(): the reagents' colours blended by volume in the RYB colour space, or with
    ///     <paramref name="pigmentsOnly"/> only the pigments'; black food colouring makes it all black. Null when
    ///     there's nothing to colour with.
    /// </summary>
    public static Color? MixColor(IEnumerable<ReagentQuantity> reagents, IPrototypeManager protoMan, bool pigmentsOnly = true)
    {
        Color? color = null;
        var counter = 0f;
        foreach (var (reagent, quantity) in reagents)
        {
            if (reagent.Prototype == BlackColor)
                return Color.Black;
            if (pigmentsOnly && !Pigments.Contains(reagent.Prototype))
                continue;

            var reagentColor = ReagentColor(reagent, protoMan).WithAlpha(1f);
            var volume = quantity.Float();
            counter += volume;
            color = color == null || counter <= 0 ? reagentColor : VgRyb.Blend(reagentColor, color.Value, volume / counter);
        }

        return color;
    }

    /// <inheritdoc cref="MixColor(IEnumerable{ReagentQuantity},IPrototypeManager,bool)"/>
    public static Color? PigmentColor(Solution solution, IPrototypeManager protoMan)
    {
        return MixColor(solution.Contents, protoMan);
    }

    /// <summary>
    ///     A reagent's vg13 alpha: flax oil's own, else 255 unless <see cref="Alphas"/> says otherwise.
    /// </summary>
    /// <summary>vg13 get_pigment_names(): what a painting made with this is made of.</summary>
    public static List<string> PigmentNames(Solution solution, IPrototypeManager protoMan)
    {
        var names = new List<string>();
        foreach (var (reagent, _) in solution.Contents)
        {
            var id = reagent.Prototype.Id;
            if (id == Acrylic)
                names.Add("acrylic");
            else if (id == NanoPaint)
                names.Add("nano");
            else if (id == FlaxOil)
                names.Add("oil");
            else if (Pigments.Contains(id) && protoMan.TryIndex<ReagentPrototype>(id, out var proto))
                names.Add(proto.LocalizedName.ToLowerInvariant());
        }

        return names;
    }

    public static float ReagentAlpha(ReagentId reagent)
    {
        if (reagent.Prototype == FlaxOil)
            return (ColorOf(reagent)?.A ?? FlaxOilColor.A) * 255;
        return Alphas.GetValueOrDefault(reagent.Prototype, (byte) 255);
    }

    /// <summary>
    ///     vg13 mix_alpha_from_reagents(): the reagents' alphas averaged by volume (0 to 255).
    /// </summary>
    public static float MixAlpha(IEnumerable<ReagentQuantity> reagents)
    {
        float total = 0, volume = 0;
        foreach (var (reagent, quantity) in reagents)
        {
            if (reagent.Prototype == BlackColor)
                return 255;
            total += ReagentAlpha(reagent) * quantity.Float();
            volume += quantity.Float();
        }

        return volume <= 0 ? 255 : total / volume;
    }

    /// <summary>
    ///     vg13 get_max_paint_light().
    /// </summary>
    public static VgPaintLight MaxLight(Solution solution)
    {
        var light = VgPaintLight.None;
        foreach (var (reagent, _) in solution.Contents)
        {
            var own = Light(reagent.Prototype);
            if (own > light)
                light = own;
        }

        return light;
    }

    /// <summary>
    ///     vg13 get_reagent_paint_cleaning_percent(): how much of a mix is water or a cleaner (bleach and acetone count
    ///     twice).
    /// </summary>
    public static float CleaningPercent(Solution solution)
    {
        if (solution.Volume <= 0)
            return 0;

        var cleaner = solution.GetTotalPrototypeQuantity("Water").Float()
                      + solution.GetTotalPrototypeQuantity("SpaceCleaner").Float()
                      + 2 * solution.GetTotalPrototypeQuantity("Bleach").Float()
                      + 2 * solution.GetTotalPrototypeQuantity(Acetone).Float();
        return cleaner / solution.Volume.Float();
    }

    #endregion
}

/// <summary>
///     vg13 get_paint_state() for the port's floors and walls: which state of <c>_VG/turf/paint.rsi</c> paint on a tile
///     or a wall sprite state takes. Generated by <c>Tools/_VG/painting/gen_paint.py</c>.
/// </summary>
[Prototype("vgPaintLooks")]
public sealed partial class VgPaintLooksPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string DefaultFloor = "floor";

    [DataField]
    public Dictionary<string, string> Floors = new();

    [DataField]
    public Dictionary<string, string> Walls = new();
}

/// <summary>
///     vg13 colors_all: the names paint colours go by (a bucket of "#D52127" is a paint bucket (Red)).
/// </summary>
[Prototype("vgPaintColors")]
public sealed partial class VgPaintColorsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<string, string> Colors = new();
}
