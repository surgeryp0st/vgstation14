using Content.Shared.Humanoid;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Preferences;

/// <summary>
///     vg13's underwear, picked in character setup and drawn over the skin, under the clothes.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgUnderwearComponent : Component
{
    /// <summary>Index into vg13's underwear list; 0 is "None".</summary>
    [DataField, AutoNetworkedField]
    public int Underwear;

    [DataField, AutoNetworkedField]
    public bool Female;

    /// <summary>
    ///     vg13 HAS_UNDERWEAR species.
    /// </summary>
    public static readonly string[] Species = { "Human", "Reptilian", "Tajaran", "Skrell" };

    public static readonly string[] MaleNames =
    {
        "None", "White Briefs", "Green Briefs", "Blue Briefs", "Black Briefs", "Grey Briefs", "Mankini",
        "Love-Hearts Boxers", "Black Boxers", "Grey Boxers", "Stripey Boxers", "Kinky", "Freedom Boxers", "Tea Boxers",
        "Communist Boxers", "Cowprint Boxers", "Green Wifebeater", "White Wifebeater", "Black Wifebeater",
    };

    public static readonly string[] FemaleNames =
    {
        "None", "White", "Green", "Blue", "Black", "Yellow", "Thong", "Baby-Blue", "Babydoll", "Red", "Pink", "Kinky",
        "Freedom", "Tea", "Communist", "Cowprint", "Pink Husbandbeater", "White Husbandbeater", "Black Husbandbeater",
    };

    public static string[] Names(Sex sex)
    {
        return sex == Sex.Female ? FemaleNames : MaleNames;
    }
}
