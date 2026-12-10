using System.IO;
using Content.Shared._VG.VGUI.Templates;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._VG.VGUI;

/// <summary>
/// Loads and caches VGUI templates (Resources/_VG/VGUI/&lt;name&gt;.vgui). In development builds it
/// rereads the templates of open windows every second and redraws them when one changes.
/// </summary>
public sealed partial class VgUiTemplateSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public static readonly ResPath Root = new("/_VG/VGUI");

    private readonly Dictionary<string, (string? Source, VgUiTemplate? Template, string? Error)> _cache = new();

    /// <summary>Raised when a template file changed (development builds only).</summary>
    public event Action? TemplatesChanged;

#if DEBUG
    private float _sinceCheck;
#endif

    public (VgUiTemplate? Template, string? Error) Get(string name)
    {
        if (_cache.TryGetValue(name, out var cached))
            return (cached.Template, cached.Error);

        var entry = Load(name);
        _cache[name] = entry;
        return (entry.Template, entry.Error);
    }

    private static bool ValidName(string name)
    {
        if (name.Length == 0 || name.Length > 64)
            return false;
        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
                return false;
        }
        return true;
    }

    private (string? Source, VgUiTemplate? Template, string? Error) Load(string name)
    {
        var source = Read(name);
        if (source == null)
            return (null, null, ValidName(name) ? $"no template '{name}'" : $"bad template name '{name}'");
        return Parse(name, source);
    }

    private static (string?, VgUiTemplate?, string?) Parse(string name, string source)
    {
        try
        {
            return (source, VgUiTemplate.Parse(source, name), null);
        }
        catch (VgUiTemplateException e)
        {
            return (source, null, $"{name}.vgui: {e.Message}");
        }
    }

    private string? Read(string name)
    {
        if (!ValidName(name))
            return null;
        if (!_resources.TryContentFileRead(Root / $"{name}.vgui", out var stream))
            return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
#if DEBUG
        _sinceCheck += frameTime;
        if (_sinceCheck < 1f || TemplatesChanged == null)
            return;
        _sinceCheck = 0;

        var changed = false;
        foreach (var name in new List<string>(_cache.Keys))
        {
            var source = Read(name);
            if (source == _cache[name].Source)
                continue;
            _cache[name] = source == null ? (null, null, $"no template '{name}'") : Parse(name, source);
            changed = true;
        }

        if (changed)
            TemplatesChanged?.Invoke();
#endif
    }
}
