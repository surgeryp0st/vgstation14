using System.Linq;
using System.Numerics;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared._VG.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BoxContainer;
using Direction = Robust.Shared.Maths.Direction;

namespace Content.Client._VG.Preferences;

public readonly record struct VgStyleChoice(
    ProtoId<Shared.Body.OrganCategoryPrototype> Organ,
    Marking? Current,
    List<string> Styles);

/// <summary>
///     The contents of vg13's "Character Setup" window: the slot links, the tabs, the character settings and special
///     roles pages and the Undo / Save / Reset links, with vg13's pop-ups for jobs, handicaps, limbs, organs and records.
/// </summary>
public sealed partial class VgCharacterSetupView : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private JobRequirementsManager _requirements = default!;

    public Action<Func<HumanoidCharacterProfile, HumanoidCharacterProfile>> Change = _ => { };
    public Action<Action<VgCharacterSettings>> ChangeSettings = _ => { };

    public event Action<string>? SpeciesChosen;
    public event Action<Sex>? SexChosen;
    public event Action<string>? NameChanged;
    public event Action<float?, Color>? SkinChanged;
    public event Action<Color>? EyeColorChanged;
    public event Action<HumanoidVisualLayers, string?>? StyleChosen;
    public event Action<HumanoidVisualLayers, Color>? StyleColorChanged;
    public event Action? OptionsRequested;

    public readonly Button LoadSlotButton = Link("vg-prefs-load-slot");
    public readonly Button SaveSlotButton = Link("vg-prefs-save-slot");
    public readonly Button ReloadSlotButton = Link("vg-prefs-reload-slot");
    public readonly Button UndoButton = Link("vg-prefs-undo");
    public readonly Button SaveButton = Link("vg-prefs-save");
    public readonly Button ResetButton = Link("vg-prefs-reset");
    public readonly Button RandomName = Link("vg-prefs-random-name");
    public readonly Button RandomBody = Link("vg-prefs-random-body");

    private readonly Label _slot = new() { VerticalAlignment = VAlignment.Center };
    private readonly BoxContainer _page = new() { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(8), SeparationOverride = 2 };
    private readonly LineEdit _name = new() { MinWidth = 240 };
    private readonly ProfilePreviewSpriteView _front = Preview(Direction.South);
    private readonly ProfilePreviewSpriteView _side = Preview(Direction.East);

    private HumanoidProfileEditor? _editor;
    private DefaultWindow? _popup;
    private Action? _fillPopup;
    private bool _specialRoles;

    public VgCharacterSetupView()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;

        var slots = Centred();
        slots.AddChild(_slot);
        slots.AddChild(LoadSlotButton);
        slots.AddChild(SaveSlotButton);
        slots.AddChild(ReloadSlotButton);
        AddChild(slots);

        var tabs = Centred();
        AddTab(tabs, "vg-prefs-tab-character", () => ShowPage(false));
        // SS14 keeps these settings in its options menu.
        foreach (var tab in new[] { "vg-prefs-tab-graphics", "vg-prefs-tab-ui", "vg-prefs-tab-audio", "vg-prefs-tab-general" })
        {
            AddTab(tabs, tab, () => OptionsRequested?.Invoke());
        }

        AddTab(tabs, "vg-prefs-tab-special-roles", () => ShowPage(true));
        AddChild(tabs);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_page);
        AddChild(scroll);

        var bottom = Centred();
        bottom.AddChild(UndoButton);
        bottom.AddChild(SaveButton);
        bottom.AddChild(ResetButton);
        AddChild(bottom);

        _name.OnTextChanged += args => NameChanged?.Invoke(args.Text);
    }

    private void ShowPage(bool specialRoles)
    {
        _specialRoles = specialRoles;
        if (_editor != null)
            Fill(_editor);
    }

    public void Fill(HumanoidProfileEditor editor)
    {
        _editor = editor;
        _name.Orphan();
        _front.Orphan();
        _side.Orphan();
        RandomName.Orphan();
        RandomBody.Orphan();
        _page.RemoveAllChildren();

        if (editor.Profile is not { } profile)
            return;

        SaveButton.Disabled = !editor.IsDirty;
        SaveSlotButton.Disabled = !editor.IsDirty;
        UndoButton.Disabled = !editor.IsDirty;
        _slot.Text = Loc.GetString("vg-prefs-slot", ("slot", (editor.CharacterSlot ?? 0) + 1));

        if (_specialRoles)
            FillSpecialRoles(profile);
        else
            FillCharacter(editor, profile);

        _fillPopup?.Invoke();
    }

    private void FillCharacter(HumanoidProfileEditor editor, HumanoidCharacterProfile profile)
    {
        var vg = profile.Vg;

        Heading("vg-prefs-occupation-choices");
        var jobs = Link("vg-prefs-set-occupations");
        jobs.HorizontalAlignment = HAlignment.Center;
        jobs.OnPressed += _ => OpenPopup("vg-prefs-occupation-title", new Vector2(420, 640), FillJobs);
        _page.AddChild(jobs);

        Heading("vg-prefs-identity");
        var identity = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        var left = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
        var names = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        names.AddChild(RandomName);
        names.AddChild(Toggle("vg-prefs-always-random-name", vg.AlwaysRandomName,
            () => ChangeSettings(s => s.AlwaysRandomName = !s.AlwaysRandomName)));
        left.AddChild(names);

        _name.SetText(profile.Name);
        left.AddChild(Row("vg-prefs-name", _name));
        left.AddChild(Row("vg-prefs-gender", Value(
            Loc.GetString(profile.Sex == Sex.Female ? "vg-prefs-female" : "vg-prefs-male"),
            () => SexChosen?.Invoke(profile.Sex == Sex.Female ? Sex.Male : Sex.Female))));

        var age = new LineEdit { Text = profile.Age.ToString(), MinWidth = 60 };
        age.OnTextEntered += args => SetAge(args.Text);
        age.OnFocusExit += args => SetAge(args.Text);
        left.AddChild(Row("vg-prefs-age", age));
        identity.AddChild(left);

        _front.LoadPreview(profile);
        _side.LoadPreview(profile);
        identity.AddChild(_front);
        identity.AddChild(_side);
        _page.AddChild(identity);

        Heading("vg-prefs-body");
        var random = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        random.AddChild(RandomBody);
        random.AddChild(Toggle("vg-prefs-always-random-body", vg.AlwaysRandomBody,
            () => ChangeSettings(s => s.AlwaysRandomBody = !s.AlwaysRandomBody)));
        _page.AddChild(random);

        var species = _prototypes.EnumeratePrototypes<SpeciesPrototype>()
            .Where(s => s.RoundStart)
            .OrderBy(s => Loc.GetString(s.Name))
            .ToList();
        _page.AddChild(Row("vg-prefs-species", Value(
            Loc.GetString(_prototypes.Index<SpeciesPrototype>(profile.Species).Name),
            () => OpenList("vg-prefs-species",
                species.Select(s => (Loc.GetString(s.Name), (string?) s.ID)),
                id => SpeciesChosen?.Invoke(id!)))));

        _page.AddChild(Row("vg-prefs-skin-tone", Swatch(profile.Appearance.SkinColor, () =>
        {
            if (editor.VgSkinSlider is { } value)
                OpenSlider("vg-prefs-skin-tone", value, v => SkinChanged?.Invoke(v, default));
            else
                OpenColor("vg-prefs-skin-tone", profile.Appearance.SkinColor, c => SkinChanged?.Invoke(null, c));
        })));

        AddStyle(editor, "vg-prefs-hair-style", HumanoidVisualLayers.Hair);
        AddStyle(editor, "vg-prefs-facial-hair-style", HumanoidVisualLayers.FacialHair);
        _page.AddChild(Row("vg-prefs-eye-color", Swatch(profile.Appearance.EyeColor,
            () => OpenColor("vg-prefs-eye-color", profile.Appearance.EyeColor, c => EyeColorChanged?.Invoke(c)))));

        _page.AddChild(Row("vg-prefs-handicaps", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-handicaps", new Vector2(350, 420), FillHandicaps))));
        _page.AddChild(Row("vg-prefs-limbs", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-limbs", new Vector2(520, 360), FillLimbs))));
        _page.AddChild(Row("vg-prefs-organs", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-organs", new Vector2(360, 240), FillOrgans))));

        _page.AddChild(Row("vg-prefs-underwear", Value(Underwear(profile, vg.Underwear),
            () => OpenList("vg-prefs-underwear",
                Enumerable.Range(0, VgCharacterSettings.UnderwearCount).Select(i => (Underwear(profile, i), (string?) i.ToString())),
                id => ChangeSettings(s => s.Underwear = int.Parse(id!))))));
        _page.AddChild(Row("vg-prefs-backpack", Choice(vg.Backpack, "vg-prefs-backpack", v => ChangeSettings(s => s.Backpack = v))));
        _page.AddChild(Row("vg-prefs-relation", Choice(vg.Relation, "vg-prefs-relation", v => ChangeSettings(s => s.Relation = v))));
        _page.AddChild(Row("vg-prefs-flavor-text", Value(Loc.GetString("vg-prefs-set"),
            () => OpenText("vg-prefs-flavor-text", profile.FlavorText, text => Change(p => p.WithFlavorText(text))))));
        _page.AddChild(Row("vg-prefs-records", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-records", new Vector2(350, 320), FillRecords))));
        _page.AddChild(Row("vg-prefs-bank-security", Choice(vg.BankSecurity, "vg-prefs-bank", v => ChangeSettings(s => s.BankSecurity = v))));

        var wage = new LineEdit { Text = vg.WageRatio.ToString(), MinWidth = 60 };
        wage.OnTextEntered += args => SetWage(args.Text);
        wage.OnFocusExit += args => SetWage(args.Text);
        _page.AddChild(Row("vg-prefs-wage-ratio", wage));
    }

    private void SetAge(string text)
    {
        if (_editor?.Profile is not { } profile || !int.TryParse(text, out var age) || age == profile.Age)
            return;

        var species = _prototypes.Index<SpeciesPrototype>(profile.Species);
        Change(p => p.WithAge(Math.Clamp(age, species.MinAge, species.MaxAge)));
    }

    private void SetWage(string text)
    {
        if (_editor?.Profile is not { } profile || !int.TryParse(text, out var wage) || wage == profile.Vg.WageRatio)
            return;

        ChangeSettings(s => s.WageRatio = Math.Clamp(wage, 0, 100));
    }

    private static string Underwear(HumanoidCharacterProfile profile, int index)
    {
        var sex = profile.Sex == Sex.Female ? "f" : "m";
        return Loc.GetString($"vg-prefs-underwear-{sex}-{index}");
    }

    private void AddStyle(HumanoidProfileEditor editor, string label, HumanoidVisualLayers layer)
    {
        if (editor.VgStyle(layer) is not { } choice)
            return;

        var none = Loc.GetString("vg-prefs-none");
        var current = choice.Current is { } marking ? Loc.GetString($"marking-{marking.MarkingId}") : none;
        var index = choice.Current is { } selected ? choice.Styles.IndexOf(selected.MarkingId) : -1;

        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
        row.AddChild(Value(current, () => OpenList(label,
            choice.Styles.Select(id => (Loc.GetString($"marking-{id}"), (string?) id)).Prepend((none, null))!,
            id => StyleChosen?.Invoke(layer, id))));
        row.AddChild(Value("<", () => StyleChosen?.Invoke(layer, choice.Styles[(Math.Max(index, 0) + choice.Styles.Count - 1) % choice.Styles.Count])));
        row.AddChild(Value(">", () => StyleChosen?.Invoke(layer, choice.Styles[(index + 1) % choice.Styles.Count])));
        if (choice.Current is { MarkingColors.Count: > 0 } colored)
        {
            row.AddChild(Swatch(colored.MarkingColors[0],
                () => OpenColor(label, colored.MarkingColors[0], c => StyleColorChanged?.Invoke(layer, c))));
        }

        _page.AddChild(Row(label, row));
    }

    private void FillSpecialRoles(HumanoidCharacterProfile profile)
    {
        Heading("vg-prefs-special-role-preferences");
        foreach (var antag in _prototypes.EnumeratePrototypes<AntagPrototype>().Where(a => a.SetPreference).OrderBy(a => Loc.GetString(a.Name)))
        {
            var wanted = profile.AntagPreferences.Contains(antag.ID);
            var allowed = _requirements.IsAllowed(antag, profile, out _);
            var button = Value(Loc.GetString(wanted ? "vg-prefs-yes" : "vg-prefs-no"),
                () => Change(p => p.WithAntagPreference(antag.ID, !wanted)));
            button.Disabled = !allowed;
            _page.AddChild(Row(Loc.GetString(antag.Name), button, localized: true));
        }
    }

    // vg13 SetJobsChoice(): left-click raises a preference, right-click lowers it.
    private void FillJobs(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        body.AddChild(new Label { Text = Loc.GetString("vg-prefs-occupation-help") });
        var jobs = _prototypes.EnumeratePrototypes<JobPrototype>().Where(j => j.SetPreference).OrderBy(j => j.LocalizedName).ToList();
        if (JobUIComparer.TryCreate(_prototypes, null, out var comparer))
            jobs.Sort(comparer);

        foreach (var job in jobs)
        {
            var priority = profile.JobPriorities.GetValueOrDefault(job.ID, JobPriority.Never);
            var button = Link($"vg-prefs-priority-{priority.ToString().ToLowerInvariant()}");
            button.ModulateSelfOverride = priority switch
            {
                JobPriority.High => Color.FromHex("#6A5ACD"),
                JobPriority.Medium => Color.Green,
                JobPriority.Low => Color.Orange,
                _ => Color.Red,
            };
            button.Disabled = !_requirements.IsAllowed(job, profile, out _);
            button.OnPressed += _ => SetJob(job.ID, ((int) priority + 1) % 4);
            button.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UIRightClick || button.Disabled)
                    return;

                SetJob(job.ID, ((int) priority + 3) % 4);
                args.Handle();
            };
            body.AddChild(Row(job.LocalizedName, button, localized: true));
        }

        var overflow = profile.PreferenceUnavailable == PreferenceUnavailableMode.SpawnAsOverflow;
        body.AddChild(Value(Loc.GetString(overflow ? "vg-prefs-be-assistant" : "vg-prefs-return-to-lobby"),
            () => Change(p => p.WithPreferenceUnavailable(overflow
                ? PreferenceUnavailableMode.StayInLobby
                : PreferenceUnavailableMode.SpawnAsOverflow))));
    }

    private void SetJob(ProtoId<JobPrototype> job, int priority)
    {
        Change(p => p.WithJobPriority(job, (JobPriority) priority));
    }

    // vg13 SetDisabilities().
    private void FillHandicaps(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        foreach (var flag in Enum.GetValues<VgDisability>().Where(f => f != VgDisability.None))
        {
            if (flag == VgDisability.Obese && profile.Species != "Human")
            {
                body.AddChild(new Label { Text = Loc.GetString("vg-prefs-cannot-be-fat") });
                continue;
            }

            var has = profile.Vg.Disabilities.HasFlag(flag);
            body.AddChild(Row($"vg-prefs-handicap-{flag.ToString().ToLowerInvariant()}",
                Value(Loc.GetString(has ? "vg-prefs-yes" : "vg-prefs-no"), () => ChangeSettings(s => s.Disabilities ^= flag))));
        }

        body.AddChild(Value(Loc.GetString("vg-prefs-reset"), () => ChangeSettings(s => s.Disabilities = VgDisability.None)));
    }

    // vg13 /datum/preferences_subsection/limbs.
    private void FillLimbs(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        foreach (var (limb, _, _) in VgCharacterSettings.Limbs)
        {
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
            foreach (var choice in Enum.GetValues<VgLimbChoice>())
            {
                // The wooden limb has a name of its own on each part.
                var key = choice == VgLimbChoice.Peg ? $"vg-prefs-peg-{limb[2..]}" : $"vg-prefs-limb-{choice.ToString().ToLowerInvariant()}";
                var button = Value(Loc.GetString(key), () => ChangeSettings(s => s.SetLimb(limb, choice)));
                button.Disabled = profile.Vg.GetLimb(limb) == choice;
                row.AddChild(button);
            }

            body.AddChild(Row($"vg-prefs-limb-{limb.Replace('_', '-')}", row));
        }
    }

    // vg13 /datum/preferences_subsection/organs.
    private void FillOrgans(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        foreach (var organ in VgCharacterSettings.Organs)
        {
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
            foreach (var choice in Enum.GetValues<VgOrganChoice>())
            {
                var button = Value(Loc.GetString($"vg-prefs-organ-{choice.ToString().ToLowerInvariant()}"),
                    () => ChangeSettings(s => s.SetOrgan(organ, choice)));
                button.Disabled = profile.Vg.GetOrgan(organ) == choice;
                row.AddChild(button);
            }

            body.AddChild(Row($"vg-prefs-organ-name-{organ}", row));
        }
    }

    // vg13 SetRecords().
    private void FillRecords(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        Add("vg-prefs-medical-records", profile.Vg.MedicalRecord, (s, t) => s.MedicalRecord = t);
        Add("vg-prefs-employment-records", profile.Vg.EmploymentRecord, (s, t) => s.EmploymentRecord = t);
        Add("vg-prefs-security-records", profile.Vg.SecurityRecord, (s, t) => s.SecurityRecord = t);

        void Add(string title, string text, Action<VgCharacterSettings, string> set)
        {
            var button = Link(title);
            button.OnPressed += _ => OpenText(title, text, value => ChangeSettings(s => set(s, value)));
            body.AddChild(button);
            body.AddChild(new Label { Text = text.Length <= 40 ? text : text[..36] + "..." });
        }
    }

    /// <summary>A pop-up that is filled again whenever the profile changes.</summary>
    private void OpenPopup(string title, Vector2 size, Action<BoxContainer> fill)
    {
        _popup?.Close();

        var window = new DefaultWindow { Title = Loc.GetString(title), MinSize = size, SetSize = size };
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        var scroll = new ScrollContainer();
        scroll.AddChild(body);
        window.Contents.AddChild(scroll);

        void Refill()
        {
            body.RemoveAllChildren();
            fill(body);
        }

        window.OnClose += () =>
        {
            if (_popup != window)
                return;

            _popup = null;
            _fillPopup = null;
        };
        _popup = window;
        _fillPopup = Refill;
        Refill();
        window.OpenCentered();
    }

    private static void OpenList(string title, IEnumerable<(string Name, string? Id)> entries, Action<string?> chosen)
    {
        var window = new DefaultWindow { Title = Loc.GetString(title), MinSize = new Vector2(280, 420), SetSize = new Vector2(280, 420) };
        var list = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        foreach (var (name, id) in entries)
        {
            var button = new Button { Text = name };
            button.OnPressed += _ =>
            {
                window.Close();
                chosen(id);
            };
            list.AddChild(button);
        }

        var scroll = new ScrollContainer();
        scroll.AddChild(list);
        window.Contents.AddChild(scroll);
        window.OpenCentered();
    }

    private static void OpenColor(string title, Color color, Action<Color> chosen)
    {
        var selector = new ColorSelectorSliders { Color = color };
        OpenConfirm(title, selector, () => chosen(selector.Color));
    }

    private static void OpenSlider(string title, float value, Action<float> chosen)
    {
        var slider = new Slider { MinValue = 0, MaxValue = 100, Value = value, MinWidth = 240 };
        OpenConfirm(title, slider, () => chosen(slider.Value));
    }

    private static void OpenText(string title, string text, Action<string> chosen)
    {
        var edit = new TextEdit { MinSize = new Vector2(380, 220), VerticalExpand = true };
        edit.TextRope = new Rope.Leaf(text);
        OpenConfirm(title, edit, () => chosen(Rope.Collapse(edit.TextRope)));
    }

    private static void OpenConfirm(string title, Control content, Action confirm)
    {
        var window = new DefaultWindow { Title = Loc.GetString(title) };
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6 };
        var ok = Link("vg-prefs-done");
        ok.OnPressed += _ =>
        {
            confirm();
            window.Close();
        };
        body.AddChild(content);
        body.AddChild(ok);
        window.Contents.AddChild(body);
        window.OpenCentered();
    }

    private Button Choice<T>(T current, string prefix, Action<T> chosen) where T : struct, Enum
    {
        string Name(T value) => Loc.GetString($"{prefix}-{value.ToString().ToLowerInvariant()}");

        return Value(Name(current), () => OpenList(prefix,
            Enum.GetValues<T>().Select(v => (Name(v), (string?) v.ToString())),
            id => chosen(Enum.Parse<T>(id!))));
    }

    private void Heading(string text)
    {
        _page.AddChild(new Label { Text = Loc.GetString(text), StyleClasses = { "LabelHeading" }, Margin = new Thickness(0, 6, 0, 2) });
    }

    private static BoxContainer Row(string label, Control value, bool localized = false)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8 };
        row.AddChild(new Label { Text = localized ? label : Loc.GetString(label), MinWidth = 180 });
        row.AddChild(value);
        return row;
    }

    private static Button Link(string text)
    {
        return new Button { Text = Loc.GetString(text) };
    }

    private static Button Value(string text, Action pressed)
    {
        var button = new Button { Text = text };
        button.OnPressed += _ => pressed();
        return button;
    }

    private static Button Toggle(string label, bool value, Action pressed)
    {
        return Value(Loc.GetString(label, ("value", Loc.GetString(value ? "vg-prefs-yes" : "vg-prefs-no"))), pressed);
    }

    private static Button Swatch(Color color, Action pressed)
    {
        var button = Value(Loc.GetString("vg-prefs-change"), pressed);
        button.ModulateSelfOverride = color;
        return button;
    }

    private static BoxContainer Centred()
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            SeparationOverride = 6,
            Margin = new Thickness(2),
        };
    }

    private static void AddTab(BoxContainer tabs, string name, Action pressed)
    {
        var button = Link(name);
        button.OnPressed += _ => pressed();
        tabs.AddChild(button);
    }

    private static ProfilePreviewSpriteView Preview(Direction direction)
    {
        return new ProfilePreviewSpriteView
        {
            Scale = new Vector2(3, 3),
            OverrideDirection = direction,
            MinSize = new Vector2(100, 100),
        };
    }
}
