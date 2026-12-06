namespace Content.Shared._VG.NanoUI;

/// <summary>
/// A machine with a vg NanoUI window (<c>enum.VgNanoUiKey.Key</c>). See docs/_VG/nanoui.md.
/// </summary>
[RegisterComponent]
public sealed partial class VgNanoUiComponent : Component
{
    /// <summary>Template name: Resources/_VG/NanoUI/&lt;template&gt;.nano.</summary>
    [DataField(required: true)]
    public string Template = string.Empty;

    /// <summary>Window title; the entity's name if empty.</summary>
    [DataField]
    public string Title = string.Empty;

    [DataField]
    public int Width = 480;

    [DataField]
    public int Height = 400;

    /// <summary>How often open windows refresh (vg13's nanomanager process).</summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    /// <summary>Skip vg13's distance rules (vg13's ignore_distance), e.g. for things held in hand.</summary>
    [DataField]
    public bool IgnoreDistance;

    /// <summary>Server only: what each viewer was last sent.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, VgNanoViewer> Viewers = new();
}

public sealed class VgNanoViewer
{
    public VgNanoValue? Data;
    public VgNanoStatus Status = VgNanoStatus.Close;
    public TimeSpan NextUpdate;
}

/// <summary>
/// Raised on the machine to get a window's data for <see cref="Actor"/>. Set <see cref="Data"/> to a
/// record, class, anonymous object, dictionary, list or plain value (or a <see cref="VgNanoValue"/>).
/// </summary>
[ByRefEvent]
public record struct VgNanoDataEvent(EntityUid Actor)
{
    public object? Data;
}

/// <summary>
/// Raised on the machine to work out <see cref="Actor"/>'s status, after vg13's default rules have
/// set it. Change <see cref="Status"/> for silicons, telekinesis and the like.
/// </summary>
[ByRefEvent]
public record struct VgNanoStatusEvent(EntityUid Actor, VgNanoStatus Status);

/// <summary>
/// Raised on the machine when an interactive user uses an input (vg13's Topic()). The arguments are
/// client strings: check everything.
/// </summary>
[ByRefEvent]
public record struct VgNanoActionEvent(EntityUid Actor, string Action, Dictionary<string, string> Args)
{
    /// <summary>Set to skip the update every action normally triggers.</summary>
    public bool NoUpdate;

    public bool TryGetString(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
    {
        return Args.TryGetValue(key, out value);
    }

    public bool TryGetFloat(string key, out float value)
    {
        value = 0;
        return Args.TryGetValue(key, out var s)
               && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)
               && float.IsFinite(value);
    }

    public bool TryGetInt(string key, out int value)
    {
        value = 0;
        return Args.TryGetValue(key, out var s)
               && int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    public bool TryGetBool(string key, out bool value)
    {
        value = false;
        if (!Args.TryGetValue(key, out var s))
            return false;
        switch (s)
        {
            case "1" or "true":
                value = true;
                return true;
            case "0" or "false":
                return true;
            default:
                return false;
        }
    }
}
