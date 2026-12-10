namespace Content.Shared._VG.VGUI;

/// <summary>
/// A machine with a VGUI window (<c>enum.VgUiKey.Key</c>). See docs/_VG/vgui.md.
/// </summary>
[RegisterComponent]
public sealed partial class VgUiComponent : Component
{
    /// <summary>Template name: Resources/_VG/VGUI/&lt;template&gt;.vgui.</summary>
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
    public Dictionary<EntityUid, VgUiViewer> Viewers = new();
}

public sealed class VgUiViewer
{
    public VgUiValue? Data;
    public VgUiStatus Status = VgUiStatus.Close;
    public TimeSpan NextUpdate;
}

/// <summary>
/// Raised on the machine to get a window's data for <see cref="Actor"/>. Set <see cref="Data"/> to a
/// record, class, anonymous object, dictionary, list or plain value (or a <see cref="VgUiValue"/>).
/// </summary>
[ByRefEvent]
public record struct VgUiDataEvent(EntityUid Actor)
{
    public object? Data;
}

/// <summary>
/// Raised on the machine to work out <see cref="Actor"/>'s status, after vg13's default rules have
/// set it. Change <see cref="Status"/> for silicons, telekinesis and the like.
/// </summary>
[ByRefEvent]
public record struct VgUiStatusEvent(EntityUid Actor, VgUiStatus Status);

/// <summary>
/// Raised on the machine when an interactive user uses an input (vg13's Topic()). The arguments are
/// client strings: check everything.
/// </summary>
[ByRefEvent]
public record struct VgUiActionEvent(EntityUid Actor, string Action, Dictionary<string, string> Args)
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
