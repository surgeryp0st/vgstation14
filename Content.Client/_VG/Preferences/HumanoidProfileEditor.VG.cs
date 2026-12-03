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
///     vg13's "Character Setup" window (preferences_ui.dm ShowChoices() and setup_character_options()), shown in place
///     of SS14's editor. It changes the editor's profile through the editor's own methods; SS14's editor, with the
///     options only SS14 has, is a button away.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    /// <summary>The character setup in vg13's layout.</summary>
    public VgCharacterSetupView VgSetup { get; private set; } = default!;

    private readonly List<Control> _vgSs14Controls = new();
    private Button _vgSs14Button = default!;
    private bool _vgShowSs14;

    /// <summary>Raised when the player switches between vg13's window and SS14's editor.</summary>
    public event Action<bool>? VgSs14Toggled;

    private void SetupVgCharacterSetup()
    {
        _vgSs14Controls.AddRange(Children);
        Orientation = LayoutOrientation.Vertical;

        // SS14's editor lays its columns side by side.
        var ss14 = new BoxContainer { Orientation = LayoutOrientation.Horizontal, VerticalExpand = true, Visible = false };
        foreach (var child in _vgSs14Controls)
        {
            child.Orphan();
            ss14.AddChild(child);
        }

        _vgSs14Controls.Clear();
        _vgSs14Controls.Add(ss14);

        _vgSs14Button = new Button
        {
            Text = Loc.GetString("vg-prefs-ss14-options"),
            HorizontalAlignment = HAlignment.Right,
            Margin = new Thickness(4),
        };
        _vgSs14Button.OnPressed += _ => VgShowSs14(!_vgShowSs14);

        VgSetup = new VgCharacterSetupView { VerticalExpand = true, HorizontalExpand = true };
        AddChild(_vgSs14Button);
        AddChild(VgSetup);
        AddChild(ss14);
        HookVgSetup();
    }

    private void VgShowSs14(bool show)
    {
        _vgShowSs14 = show;
        VgSetup.Visible = !show;
        foreach (var control in _vgSs14Controls)
        {
            control.Visible = show;
        }

        _vgSs14Button.Text = Loc.GetString(show ? "vg-prefs-back" : "vg-prefs-ss14-options");
        // SS14's controls may be showing what vg13's window changed.
        if (show)
            VgReload();

        RefreshVgSetup();
        VgSs14Toggled?.Invoke(show);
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
        if (VgSetup is not { } view || !view.Visible)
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
        view.NameChanged += name =>
        {
            if (name.Length > _maxNameLength || Profile == null)
                return;

            Profile = Profile.WithName(name);
            SetDirty();
        };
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

        var window = new DefaultWindow { Title = Loc.GetString("vg-prefs-select-slot"), MinSize = new Vector2(300, 340) };
        var list = new BoxContainer { Orientation = LayoutOrientation.Vertical };

        foreach (var (slot, character) in preferences.Characters.OrderBy(p => p.Key))
        {
            var button = new Button { Text = character.Name, Disabled = slot == preferences.SelectedCharacterIndex };
            button.OnPressed += _ =>
            {
                _preferencesManager.SelectCharacter(slot);
                _controller.ReloadCharacterSetup();
                window.Close();
            };
            list.AddChild(button);
        }

        var create = new Button
        {
            Text = Loc.GetString("vg-prefs-new-character"),
            Disabled = preferences.Characters.Count >= _cfgManager.GetCVar(Shared.CCVar.CCVars.GameMaxCharacterSlots),
        };
        create.OnPressed += _ =>
        {
            _preferencesManager.CreateCharacter(HumanoidCharacterProfile.Random());
            _controller.ReloadCharacterSetup();
            window.Close();
        };
        list.AddChild(create);

        window.Contents.AddChild(list);
        window.OpenCentered();
    }
}
