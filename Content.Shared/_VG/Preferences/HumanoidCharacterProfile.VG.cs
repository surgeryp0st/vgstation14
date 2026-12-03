using Content.Shared._VG.Preferences;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>
    ///     vg13's character options. Treat as immutable: change a clone and use <see cref="WithVg"/>.
    /// </summary>
    [DataField]
    public VgCharacterSettings Vg { get; set; } = new();

    /// <summary>
    ///     vg13 copy_to() with "Always Random Name" or "Always Random Body": what the character joins as this time.
    /// </summary>
    public HumanoidCharacterProfile VgRandomised()
    {
        var profile = this;
        if (Vg.AlwaysRandomBody)
        {
            var random = RandomWithSpecies(Species);
            profile = profile.WithSex(random.Sex)
                .WithGender(random.Gender)
                .WithAge(random.Age)
                .WithCharacterAppearance(random.Appearance);
        }

        if (Vg.AlwaysRandomName)
            profile = profile.WithName(GetName(profile.Species, profile.Gender));

        return profile;
    }

    public HumanoidCharacterProfile WithVg(VgCharacterSettings vg)
    {
        return new(this) { Vg = vg };
    }
}
