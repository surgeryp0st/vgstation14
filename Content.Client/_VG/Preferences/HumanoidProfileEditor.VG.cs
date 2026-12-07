using System.Linq;
using System.Numerics;
using Content.Client._VG.Preferences;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Shared._VG.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;
using Direction = Robust.Shared.Maths.Direction;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

/// <summary>
///     vg13's "Character Setup" page (preferences_ui.dm ShowChoices() and setup_character_options()). It changes the
///     editor's profile through the editor's own methods; SS14's editor, with the options only SS14 has, is a link away.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    /// <summary>The character setup in vg13's layout.</summary>
    public VgCharacterSetupView VgSetup { get; private set; } = default!;

    /// <summary>The longest name the server takes.</summary>
    public int VgMaxNameLength => _maxNameLength;

    private void SetupVgCharacterSetup()
    {
        // The page is shown in a window of its own over the lobby (VgLobbyView); SS14's editor stays as it is.
        VgSetup = new VgCharacterSetupView { HorizontalExpand = true };
        HookVgSetup();
    }

    /// <summary>Reloads the editor around its current profile, keeping unsaved changes.</summary>
    private void VgReload()
    {
        SetProfile(Profile, CharacterSlot);
        SetDirty();
        UpdateSaveButton();
    }

    private void VgChange(Func<HumanoidCharacterProfile, HumanoidCharacterProfile> change)
    {
        if (Profile == null)
            return;

        Profile = change(Profile);
        SetDirty();
        RefreshVgSetup();
    }

    private void VgChangeSettings(Action<VgCharacterSettings> change)
    {
        VgChange(profile =>
        {
            var vg = profile.Vg.Clone();
            change(vg);
            return profile.WithVg(vg);
        });
    }

    private void RefreshVgSetup()
    {
        if (VgSetup is not { } view || !view.IsInsideTree)
            return;

        view.Fill(this);
    }

    private void HookVgSetup()
    {
        var view = VgSetup;
        view.Change = VgChange;
        view.ChangeSettings = VgChangeSettings;

        view.SaveButton.OnPressed += _ => Save?.Invoke();
        view.SaveSlotButton.OnPressed += _ => Save?.Invoke();
        view.UndoButton.OnPressed += _ =>
        {
            ResetToDefault();
            RefreshVgSetup();
        };
        view.ResetButton.OnPressed += _ =>
        {
            Profile = HumanoidCharacterProfile.Random();
            VgReload();
        };
        view.LoadSlotButton.OnPressed += _ => VgOpenSlots();
        view.ReloadSlotButton.OnPressed += _ =>
        {
            ResetToDefault();
            RefreshVgSetup();
        };

        view.Ss14Requested += () => _controller.VgOpenSs14Editor();
        view.OptionsRequested += () => UserInterfaceManager.GetUIController<OptionsUIController>().OpenWindow();

        view.SpeciesChosen += species =>
        {
            SetSpecies(species);
            VgReload();
        };
        view.SexChosen += sex =>
        {
            SetSex(sex);
            VgReload();
        };
        view.RandomName.OnPressed += _ =>
            VgChange(p => p.WithName(HumanoidCharacterProfile.GetName(p.Species, p.Gender)));
        view.RandomBody.OnPressed += _ =>
        {
            if (Profile == null)
                return;

            var random = HumanoidCharacterProfile.RandomWithSpecies(Profile.Species);
            Profile = Profile.WithSex(random.Sex)
                .WithGender(random.Gender)
                .WithAge(random.Age)
                .WithCharacterAppearance(random.Appearance);
            VgReload();
        };

        view.SkinChanged += (slider, color) =>
        {
            if (slider is { } value)
                Skin.Value = value;
            else
                _rgbSkinColorSelector.Color = color;

            OnSkinColorOnValueChanged();
            RefreshVgSetup();
        };
        view.EyeColorChanged += color =>
        {
            _markingsModel.SetOrganEyeColor(color);
            VgChange(p => p.WithCharacterAppearance(p.Appearance.WithEyeColor(color)));
        };
        view.StyleChosen += VgSetStyle;
        view.StyleColorChanged += (layer, color) =>
        {
            if (VgStyle(layer) is not { Organ: var organ, Current: { } current })
                return;

            _markingsModel.TrySetMarkingColor(organ, layer, current.MarkingId, 0, color);
            RefreshVgSetup();
        };
    }

    /// <summary>
    ///     The hair or facial hair on the profile, and the styles it could be instead; null for species without any.
    /// </summary>
    public VgStyleChoice? VgStyle(HumanoidVisualLayers layer)
    {
        if (Profile == null)
            return null;

        foreach (var (organ, data) in _markingsModel.OrganData)
        {
            if (!data.Layers.Contains(layer))
                continue;

            var styles = _markingManager.MarkingsByLayerAndGroupAndSex(layer, data.Group, Profile.Sex)
                .Keys
                .OrderBy(id => Loc.GetString($"marking-{id}"), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (styles.Count == 0)
                continue;

            var current = _markingsModel.SelectedMarkings(organ, layer) is { Count: > 0 } selected ? selected[0] : (Shared.Humanoid.Markings.Marking?) null;
            return new VgStyleChoice(organ, current, styles);
        }

        return null;
    }

    private void VgSetStyle(HumanoidVisualLayers layer, string? style)
    {
        if (VgStyle(layer) is not { } choice)
            return;

        var color = choice.Current is { MarkingColors.Count: > 0 } old ? old.MarkingColors[0] : (Color?) null;
        if (choice.Current is { } current)
            _markingsModel.TryDeselectMarking(choice.Organ, layer, current.MarkingId);

        if (style != null && _markingsModel.TrySelectMarking(choice.Organ, layer, style) && color is { } kept)
            _markingsModel.TrySetMarkingColor(choice.Organ, layer, style, 0, kept);

        RefreshVgSetup();
    }

    /// <summary>The skin slider's value, or null when the species takes any colour.</summary>
    public float? VgSkinSlider => Skin.Visible ? Skin.Value : null;

    /// <summary>vg13's "Load slot" dialog (open_load_dialog()).</summary>
    private void VgOpenSlots()
    {
        if (_preferencesManager.Preferences is not { } preferences)
            return;

        var window = new Content.Client._VG.NanoUI.VgBrowserWindow
        {
            Title = Loc.GetString("vg-prefs-select-slot"),
            MinSize = new Vector2(300, 340),
            SetSize = new Vector2(300, 340),
        };

        foreach (var (slot, character) in preferences.Characters.OrderBy(p => p.Key))
        {
            var button = new Content.Client._VG.NanoUI.VgNanoButton { Selected = slot == preferences.SelectedCharacterIndex, HorizontalExpand = true };
            button.Label.Text = character.Name;
            button.OnPressed += _ =>
            {
                _preferencesManager.SelectCharacter(slot);
                _controller.ReloadCharacterSetup();
                window.Close();
            };
            window.Contents.AddChild(button);
        }

        var create = new Content.Client._VG.NanoUI.VgNanoButton
        {
            Disabled = preferences.Characters.Count >= _cfgManager.GetCVar(Shared.CCVar.CCVars.GameMaxCharacterSlots),
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        };
        create.Label.Text = Loc.GetString("vg-prefs-new-character");
        create.OnPressed += _ =>
        {
            _preferencesManager.CreateCharacter(HumanoidCharacterProfile.Random());
            _controller.ReloadCharacterSetup();
            window.Close();
        };
        window.Contents.AddChild(create);
        window.OpenCentered();
    }
}
