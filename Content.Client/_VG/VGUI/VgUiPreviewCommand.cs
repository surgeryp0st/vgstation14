using System.IO;
using Content.Shared._VG.VGUI;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._VG.VGUI;

/// <summary>
/// <c>vgui_preview &lt;template&gt; [sample]</c>: opens a VGUI template with sample data and no machine.
/// The sample is Resources/_VG/VGUI/samples/&lt;sample or template&gt;.yml if it exists.
/// </summary>
public sealed partial class VgUiPreviewCommand : LocalizedCommands
{
    [Dependency] private IResourceManager _resources = default!;

    public override string Command => "vgui_preview";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }

        var template = args[0];
        var sample = args.Length > 1 ? args[1] : template;
        var data = VgUiValue.Map(new Dictionary<string, VgUiValue>());
        var path = VgUiTemplateSystem.Root / "samples" / $"{sample}.yml";
        if (_resources.TryContentFileRead(path, out var stream))
        {
            using var reader = new StreamReader(stream);
            try
            {
                data = VgUiYaml.Parse(reader.ReadToEnd());
            }
            catch (Exception e)
            {
                shell.WriteError($"{path}: {e.Message}");
                return;
            }
        }
        else if (args.Length > 1)
        {
            shell.WriteError($"No sample data at {path}");
            return;
        }

        var window = new VgUiWindow();
        window.OpenCentered();
        window.ShowPreview(template, data);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length is 1 or 2)
        {
            var dir = args.Length == 1 ? VgUiTemplateSystem.Root : VgUiTemplateSystem.Root / "samples";
            var ext = args.Length == 1 ? ".vgui" : ".yml";
            var options = new List<string>();
            foreach (var file in _resources.ContentFindFiles(dir))
            {
                if (file.Directory == dir && file.Filename.EndsWith(ext))
                    options.Add(file.FilenameWithoutExtension);
            }
            return CompletionResult.FromHintOptions(options, args.Length == 1 ? "<template>" : "[sample]");
        }
        return CompletionResult.Empty;
    }
}
