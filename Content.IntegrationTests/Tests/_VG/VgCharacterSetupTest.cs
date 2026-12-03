#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            editor = Find<HumanoidProfileEditor>(lobby.Lobby!.CharacterSetupState)!;
            Assert.That(editor, Is.Not.Null);
            Assert.That(editor.VgSetup.Visible, "vg13's window is what shows");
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
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var view = Find<HumanoidProfileEditor>(lobby.Lobby!.CharacterSetupState)!.VgSetup;
            var root = client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            var unworded = new HashSet<string>();

            void Check(Control control)
            {
                foreach (var child in All(control))
                {
                    var text = child switch { Button button => button.Text, Label label => label.Text, _ => null };
                    if (text != null && (text.StartsWith("vg-") || text.StartsWith("marking-")))
                        unworded.Add(text);
                }
            }

            void CloseWindows()
            {
                foreach (var window in root.Children.OfType<DefaultWindow>().ToList())
                {
                    window.Close();
                }
            }

            // Both pages; the options menu tabs and the links that replace the profile are left out.
            var skip = new[] { view.UndoButton, view.ResetButton, view.ReloadSlotButton, view.SaveButton, view.SaveSlotButton };
            foreach (var page in new[] { "Character Settings", "Special Roles" })
            {
                Press(All(view).OfType<Button>().Single(b => b.Text == page));
                Check(view);
                var count = All(view).OfType<Button>().Count();
                for (var i = 0; i < count; i++)
                {
                    // The page is rebuilt after a change: look the button up again.
                    var buttons = All(view).OfType<Button>().ToList();
                    if (i >= buttons.Count)
                        break;

                    var button = buttons[i];
                    if (button.Disabled || skip.Contains(button) || button.Text!.EndsWith("Settings") || button.Text == "Special Roles")
                        continue;

                    Press(button);
                    foreach (var window in root.Children.OfType<DefaultWindow>().ToList())
                    {
                        Check(window);
                        // Each popup's first choice, which may open a further window.
                        var first = All(window.Contents).OfType<Button>().FirstOrDefault(b => !b.Disabled);
                        if (first != null)
                            Press(first);
                    }

                    foreach (var window in root.Children.OfType<DefaultWindow>().ToList())
                    {
                        Check(window);
                    }

                    CloseWindows();
                }
            }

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
}
