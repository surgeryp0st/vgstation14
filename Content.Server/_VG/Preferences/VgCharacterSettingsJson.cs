using System.Text.Json;
using Content.Shared._VG.Preferences;

namespace Content.Server._VG.Preferences;

/// <summary>
///     The profile's VgData column. Server-side, because the client sandbox doesn't allow System.Text.Json.
/// </summary>
public static class VgCharacterSettingsJson
{
    public static string ToJson(this VgCharacterSettings settings)
    {
        return JsonSerializer.Serialize(settings);
    }

    public static VgCharacterSettings FromJson(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return new VgCharacterSettings();

        try
        {
            return JsonSerializer.Deserialize<VgCharacterSettings>(json) ?? new VgCharacterSettings();
        }
        catch (JsonException)
        {
            return new VgCharacterSettings();
        }
    }
}
