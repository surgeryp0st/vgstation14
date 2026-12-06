using System.IO;
using Content.Shared._VG.NanoUI;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// <c>vgnano_preview &lt;template&gt; [sample]</c>: opens a NanoUI template with sample data and no machine.
/// The sample is Resources/_VG/NanoUI/samples/&lt;sample or template&gt;.yml if it exists.
/// </summary>
public sealed partial class VgNanoPreviewCommand : LocalizedCommands
{
    [Dependency] private IResourceManager _resources = default!;

    public override string Command => "vgnano_preview";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }

        var template = args[0];
        var sample = args.Length > 1 ? args[1] : template;
        var data = VgNanoValue.Map(new Dictionary<string, VgNanoValue>());
        var path = VgNanoTemplateSystem.Root / "samples" / $"{sample}.yml";
        if (_resources.TryContentFileRead(path, out var stream))
        {
            using var reader = new StreamReader(stream);
            try
            {
                data = VgNanoYaml.Parse(reader.ReadToEnd());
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

        var window = new VgNanoWindow();
        window.OpenCentered();
        window.ShowPreview(template, data);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length is 1 or 2)
        {
            var dir = args.Length == 1 ? VgNanoTemplateSystem.Root : VgNanoTemplateSystem.Root / "samples";
            var ext = args.Length == 1 ? ".nano" : ".yml";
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
