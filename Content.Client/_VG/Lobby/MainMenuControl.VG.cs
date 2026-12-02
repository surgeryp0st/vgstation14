using System.Linq;
using Content.Client._VG.Lobby;
using Content.Shared._VG.Lobby;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

// ReSharper disable once CheckNamespace
namespace Content.Client.MainMenu.UI;

public sealed partial class MainMenuControl
{
    /// <summary>
    ///     A random vg13 title screen behind the menu, in place of SS14's parallax and logo (vg13 has no menu of its
    ///     own: BYOND connects directly).
    /// </summary>
    private void SetupVgMainMenu()
    {
        var splashes = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<VgSplashPrototype>().ToList();
        if (splashes.Count == 0)
            return;

        var splash = new VgSplashControl();
        splash.SetSplash(_random.Pick(splashes));
        AddChild(splash);
        splash.SetPositionFirst();
        LayoutContainer.SetAnchorPreset(splash, LayoutContainer.LayoutPreset.Wide);

        BackgroundParallax.Visible = false;
        Logo.Visible = false;
    }
}
