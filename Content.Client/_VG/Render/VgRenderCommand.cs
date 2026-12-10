// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
using Content.Shared._VG.NanoUI;
using Robust.Client;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._VG.Render;

/// <summary>
/// <c>vg_render &lt;job&gt; [quit]</c>: draws the windows, dialogs and sprites a job file lists into PNG files, with the
/// game's own renderer. The job and its outputs are in user data (<c>/vg_render/</c>). Run by
/// <c>Tools/_VG/render/render.ps1</c> in a client on a hidden desktop, so Claude can look at UI work in pixels.
/// See <see cref="VgRenderRunner"/> for the job format.
/// </summary>
public sealed partial class VgRenderCommand : LocalizedCommands
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override string Command => "vg_render";
    public override string Description => "Renders the windows and sprites a job file lists to PNGs in user data.";
    public override string Help => "vg_render <job file in user data, e.g. /vg_render/job.yml> [quit]";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }

        var path = new ResPath(args[0]).ToRootedPath();
        VgNanoValue job;
        try
        {
            using var reader = _resources.UserData.OpenText(path);
            job = VgNanoYaml.Parse(reader.ReadToEnd());
        }
        catch (Exception e)
        {
            shell.WriteError($"{path}: {e.Message}");
            if (args.Length > 1 && args[1] == "quit")
                shell.ExecuteCommand("quit");
            return;
        }

        // Windows and sprites need the entity systems, which only run in a game: with no server, start one alone.
        if (_client.RunLevel == ClientRunLevel.Initialize)
            _client.StartSinglePlayer();

        var runner = new VgRenderRunner(job, path.Directory, args.Length > 1 && args[1] == "quit");
        _ui.RootControl.AddChild(runner);
    }
}
