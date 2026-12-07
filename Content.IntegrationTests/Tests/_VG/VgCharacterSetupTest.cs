#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._VG.NanoUI;
using Content.Client._VG.Preferences;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Shared._VG.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's character setup window in the lobby.</summary>
[TestFixture]
public sealed class VgCharacterSetupTest
{
    private static T? Find<T>(Control control) where T : Control
    {
        return control as T ?? control.Children.Select(Find<T>).FirstOrDefault(found => found != null);
    }

    private static void Press(BaseButton button)
    {
        var field = typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((Action<BaseButton.ButtonEventArgs>?) field.GetValue(button))?.Invoke(null!);
    }

    [Test]
    public async Task ChangesAreSavedWithTheCharacter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            DummyTicker = false,
            Dirty = true,
        });
        var client = pair.Client;
        await pair.RunTicksSync(30);

        HumanoidProfileEditor editor = default!;
        await client.WaitAssertion(() =>
        {
            var lobby = (LobbyState) client.ResolveDependency<IStateManager>().CurrentState;
            client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>().VgOpenCharacterSetup();
            editor = Find<HumanoidProfileEditor>(lobby.Lobby!.CharacterSetupState)!;
            Assert.That(editor, Is.Not.Null);
            Assert.That(editor.VgSetup.IsInsideTree, "vg13's window is what shows");
            Assert.That(lobby.Lobby.CharacterSetupState.Visible, Is.False, "over the lobby, not in place of it");
            Assert.That(editor.VgSetup.SaveButton.Disabled, "nothing to save yet");
        });

        var before = false;
        await client.WaitAssertion(() =>
        {
            before = editor.Profile!.Sex == Sex.Female;
            editor.VgSetup.ChangeSettings(vg =>
            {
                vg.Disabilities |= VgDisability.Vegan;
                vg.Backpack = VgBackpackChoice.Satchel;
                vg.MedicalRecord = "Fine.";
            });
            editor.VgSetup.Change(p => p.WithName("Setup Tester").WithSex(before ? Sex.Male : Sex.Female));
            Press(editor.VgSetup.RandomBody);

            // Hair cycles through the species' styles.
            if (editor.VgStyle(HumanoidVisualLayers.Hair) is { } hair)
                Assert.That(hair.Styles, Is.Not.Empty);

            Assert.That(editor.VgSetup.SaveButton.Disabled, Is.False);
            Press(editor.VgSetup.SaveButton);
        });
        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            var saved = (HumanoidCharacterProfile) client.ResolveDependency<IClientPreferencesManager>().Preferences!.SelectedCharacter;
            Assert.Multiple(() =>
            {
                Assert.That(saved.Name, Is.EqualTo("Setup Tester"));
                Assert.That(saved.Vg.Disabilities, Is.EqualTo(VgDisability.Vegan));
                Assert.That(saved.Vg.Backpack, Is.EqualTo(VgBackpackChoice.Satchel));
                Assert.That(saved.Vg.MedicalRecord, Is.EqualTo("Fine."));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> All(Control control)
    {
        return control.Children.SelectMany(All).Prepend(control);
    }

    [Test]
    public async Task EveryButtonAndPopupWorksAndIsWorded()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            DummyTicker = false,
            Dirty = true,
        });
        var client = pair.Client;
        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            var lobby = (LobbyState) client.ResolveDependency<IStateManager>().CurrentState;
            client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>().VgOpenCharacterSetup();
            var view = Find<HumanoidProfileEditor>(lobby.Lobby!.CharacterSetupState)!.VgSetup;
            var root = client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            var unworded = new HashSet<string>();

            void Check(Control control)
            {
                foreach (var child in All(control))
                {
                    var text = child switch { Button button => button.Text, Label label => label.Text, VgBrowserWindow window => window.Title, _ => null };
                    if (text != null && (text.StartsWith("vg-") || text.StartsWith("marking-")))
                        unworded.Add(text);
                }
            }

            List<VgBrowserWindow> Popups() => root.Children.OfType<VgBrowserWindow>().Where(w => !All(w).Contains(view)).ToList();

            void CloseWindows()
            {
                foreach (var window in Popups())
                {
                    window.Close();
                }
            }

            // Both pages; the options menu tabs and the links that replace the profile or leave the window are left out.
            var skip = new[] { view.UndoButton, view.ResetButton, view.ReloadSlotButton, view.SaveButton, view.SaveSlotButton };
            foreach (var page in new[] { "Character Settings", "Special Roles" })
            {
                Press(All(view).OfType<VgNanoButton>().Single(b => b.Label.Text == page));
                Check(view);
                var count = All(view).OfType<VgNanoButton>().Count();
                for (var i = 0; i < count; i++)
                {
                    // The page is rebuilt after a change: look the button up again.
                    var buttons = All(view).OfType<VgNanoButton>().ToList();
                    if (i >= buttons.Count)
                        break;

                    var button = buttons[i];
                    var text = button.Label.Text!;
                    if (button.Disabled || skip.Contains(button) || text.EndsWith("Settings") || text == "Special Roles" || text.StartsWith("SS14 editor"))
                        continue;

                    Press(button);
                    foreach (var window in Popups())
                    {
                        Check(window);
                        // Each popup's first choice, which may open a further window.
                        var first = All(window.Contents).OfType<VgNanoButton>().FirstOrDefault(b => !b.Disabled);
                        if (first != null)
                            Press(first);
                    }

                    foreach (var window in Popups())
                    {
                        Check(window);
                    }

                    CloseWindows();
                }
            }

            Assert.That(view.IsInsideTree, "the window is still open");
            Assert.That(unworded, Is.Empty);
        });

        await pair.RunTicksSync(30);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AlwaysRandomNameChangesTheNameJoinedWith()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var profile = new HumanoidCharacterProfile().WithName("Same Name");
            Assert.That(profile.VgRandomised().Name, Is.EqualTo("Same Name"));

            var random = profile.WithVg(new VgCharacterSettings { AlwaysRandomName = true });
            Assert.That(random.VgRandomised().Name, Is.Not.EqualTo("Same Name"));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Hair and facial hair are vg13's styles, each on the species vg13 allows; human skin is vg13's tone.</summary>
    [Test]
    public async Task HairAndSkinToneAreVg13s()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var markings = server.ResolveDependency<Content.Shared.Humanoid.Markings.MarkingManager>();
            var human = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.Hair, "Human", Sex.Male);
            Assert.That(human, Has.Count.GreaterThan(100));
            Assert.That(human.Keys, Is.All.StartsWith("VgHair"));
            Assert.That(human.Keys, Does.Contain("VgHairLonger"));
            Assert.That(human.Keys, Has.None.StartsWith("VgHairVox"));

            var beards = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.FacialHair, "Human", Sex.Male);
            Assert.That(beards.Keys, Does.Contain("VgFacialHairFullbeard"));
            Assert.That(beards.Keys, Is.All.StartsWith("VgFacialHair"));

            // vg13 species_allowed: a Tajaran takes Tajaran styles, not a human's; a vox its quills.
            var tajaran = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.Hair, "VgTajaran", Sex.Male);
            Assert.That(tajaran, Is.Not.Empty);
            Assert.That(tajaran.Keys, Has.None.EqualTo("VgHairLonger"));
            var vox = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.Hair, "Vox", Sex.Male);
            Assert.That(vox.Keys, Is.All.StartsWith("VgHair"));
            Assert.That(vox, Is.Not.Empty);

            // vg13 s_tone: 35 at the lightest down to -185, added to vg13's flesh colour.
            var tone = new Content.Shared._VG.Species.VgTonedSkinColoration();
            Assert.That((int) tone.FromUnary(0).GByte, Is.EqualTo(237).Within(1));
            Assert.That((int) tone.FromUnary(100).GByte, Is.EqualTo(17).Within(1));
            Assert.That(tone.ToUnary(tone.FromUnary(40)), Is.EqualTo(40f).Within(0.5f));
            Assert.That(tone.VerifySkinColor(tone.FromUnary(73), out _));
            Assert.That(tone.VerifySkinColor(Robust.Shared.Maths.Color.Green, out _), Is.False);

            // A random human gets vg13's hair, if any, and a vg13 skin tone.
            for (var i = 0; i < 10; i++)
            {
                var profile = HumanoidCharacterProfile.RandomWithSpecies("Human");
                Assert.That(tone.VerifySkinColor(profile.Appearance.SkinColor, out var reason), reason);
            }
        });
        await pair.CleanReturnAsync();
    }
}
