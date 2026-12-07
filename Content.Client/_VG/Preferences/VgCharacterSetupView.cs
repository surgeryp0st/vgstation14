using System.Linq;
using System.Numerics;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client._VG.NanoUI;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared._VG.Jobs;
using Content.Shared._VG.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Client.Graphics;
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
///     The page of vg13's "Character Setup" window (preferences_ui.dm ShowChoices() and setup_character_options()),
///     laid out as vg13's HTML is and drawn in its browser look: the slot links, the tabs, the character settings and
///     special roles pages and the Undo / Save / Reset links, with vg13's pop-ups for jobs, handicaps, limbs, organs
///     and records.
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
    public event Action<float?, Color>? SkinChanged;
    public event Action<Color>? EyeColorChanged;
    public event Action<HumanoidVisualLayers, string?>? StyleChosen;
    public event Action<HumanoidVisualLayers, Color>? StyleColorChanged;
    public event Action? OptionsRequested;

    /// <summary>The player asked for SS14's editor (markings, voice, pronouns, traits, loadouts, import).</summary>
    public event Action? Ss14Requested;

    public readonly VgNanoButton LoadSlotButton = Link("vg-prefs-load-slot");
    public readonly VgNanoButton SaveSlotButton = Link("vg-prefs-save-slot");
    public readonly VgNanoButton ReloadSlotButton = Link("vg-prefs-reload-slot");
    public readonly VgNanoButton UndoButton = Link("vg-prefs-undo");
    public readonly VgNanoButton SaveButton = Link("vg-prefs-save");
    public readonly VgNanoButton ResetButton = Link("vg-prefs-reset");
    public readonly VgNanoButton RandomName = Link("vg-prefs-random-name");
    public readonly VgNanoButton RandomBody = Link("vg-prefs-random-body");

    private readonly Label _slot = Plain(string.Empty);
    private readonly BoxContainer _page = new() { Orientation = LayoutOrientation.Vertical };
    private readonly ProfilePreviewSpriteView _front = Preview(Direction.South);
    private readonly ProfilePreviewSpriteView _side = Preview(Direction.East);
    private readonly VgNanoButton _characterTab;
    private readonly VgNanoButton _specialRolesTab;

    private HumanoidProfileEditor? _editor;
    private VgBrowserWindow? _popup;
    private Action? _fillPopup;
    private bool _specialRoles;

    public VgCharacterSetupView()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;

        // Slot <b>name</b> - Load slot - Save slot - Reload slot
        AddChild(Centred(_slot, Plain("-"), LoadSlotButton, Plain("-"), SaveSlotButton, Plain("-"), ReloadSlotButton));
        AddChild(new VgNanoDivider());

        var tabs = Centred();
        tabs.SeparationOverride = 1;
        _characterTab = AddTab(tabs, "vg-prefs-tab-character", () => ShowPage(false));
        // SS14 keeps these settings in its options menu.
        foreach (var tab in new[] { "vg-prefs-tab-graphics", "vg-prefs-tab-ui", "vg-prefs-tab-audio", "vg-prefs-tab-general" })
        {
            tabs.AddChild(Plain("|"));
            AddTab(tabs, tab, () => OptionsRequested?.Invoke());
        }

        tabs.AddChild(Plain("|"));
        _specialRolesTab = AddTab(tabs, "vg-prefs-tab-special-roles", () => ShowPage(true));
        AddChild(tabs);
        AddChild(new Control { MinSize = new Vector2(0, 12) });

        AddChild(_page);

        AddChild(new Control { MinSize = new Vector2(0, 12) });
        AddChild(new VgNanoDivider());
        AddChild(Centred(UndoButton, Plain("|"), SaveButton, Plain("|"), ResetButton));

        var ss14 = Link("vg-prefs-ss14-options");
        ss14.HorizontalAlignment = HAlignment.Center;
        ss14.Margin = new Thickness(0, 10, 0, 0);
        ss14.OnPressed += _ => Ss14Requested?.Invoke();
        AddChild(ss14);
    }

    /// <summary>Closes the pop-ups this page opened.</summary>
    public void ClosePopups()
    {
        _popup?.Close();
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
        _front.Orphan();
        _side.Orphan();
        RandomName.Orphan();
        RandomBody.Orphan();
        _page.RemoveAllChildren();
        _characterTab.Selected = !_specialRoles;
        _specialRolesTab.Selected = _specialRoles;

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

        Heading("vg-prefs-occupation-choices", centred: true);
        var jobs = Link("vg-prefs-set-occupations");
        jobs.HorizontalAlignment = HAlignment.Center;
        jobs.OnPressed += _ => OpenPopup("vg-prefs-occupation-title", new Vector2(780, 470), FillJobs);
        _page.AddChild(jobs);

        // <table width='100%'><tr><td width='75%'> ... </td><td> the two previews </td></tr></table>
        Heading("vg-prefs-identity");
        var identity = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        var left = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SizeFlagsStretchRatio = 3 };
        left.AddChild(Line(RandomName, Toggle("vg-prefs-always-random-name", vg.AlwaysRandomName,
            () => ChangeSettings(s => s.AlwaysRandomName = !s.AlwaysRandomName))));
        left.AddChild(Row("vg-prefs-name", Value(profile.Name,
            () => OpenLine("vg-prefs-name-title", profile.Name, SetName))));
        left.AddChild(Row("vg-prefs-gender", Value(
            Loc.GetString(profile.Sex == Sex.Female ? "vg-prefs-female" : "vg-prefs-male"),
            () => SexChosen?.Invoke(profile.Sex == Sex.Female ? Sex.Male : Sex.Female))));
        left.AddChild(Row("vg-prefs-age", Value(profile.Age.ToString(),
            () => OpenLine("vg-prefs-age-title", profile.Age.ToString(), SetAge))));
        identity.AddChild(left);

        // <div class='statusDisplay' style="height: 64px; width: 128px">
        _front.LoadPreview(profile);
        _side.LoadPreview(profile);
        var display = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Black,
                BorderColor = VgNanoStyle.Link,
                BorderThickness = new Thickness(1),
            },
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Children =
            {
                new BoxContainer { Orientation = LayoutOrientation.Horizontal, Children = { _front, _side } },
            },
        };
        identity.AddChild(new Control { HorizontalExpand = true, SizeFlagsStretchRatio = 1, Children = { display } });
        _page.AddChild(identity);

        Heading("vg-prefs-body");
        _page.AddChild(Line(RandomBody, Toggle("vg-prefs-always-random-body", vg.AlwaysRandomBody,
            () => ChangeSettings(s => s.AlwaysRandomBody = !s.AlwaysRandomBody))));

        // <table width='100%'><tr><td width='37%'> <td width='21%'> <td width='21%'> <td width='21%'>
        var body = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var first = Column(37);
        var species = _prototypes.EnumeratePrototypes<SpeciesPrototype>()
            .Where(s => s.RoundStart)
            .OrderBy(s => Loc.GetString(s.Name))
            .ToList();
        first.AddChild(Row("vg-prefs-species", Value(
            Loc.GetString(_prototypes.Index<SpeciesPrototype>(profile.Species).Name),
            () => OpenList("vg-prefs-species-title",
                species.Select(s => (Loc.GetString(s.Name), (string?) s.ID)),
                id => SpeciesChosen?.Invoke(id!)))));

        var skin = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        skin.AddChild(Swatch(profile.Appearance.SkinColor));
        skin.AddChild(Value(
            editor.VgSkinSlider is { } tone ? Loc.GetString("vg-prefs-skin-tone-value", ("tone", (int) tone)) : Loc.GetString("vg-prefs-change"),
            () =>
            {
                if (editor.VgSkinSlider is { } value)
                    OpenSlider("vg-prefs-skin-tone-title", value, v => SkinChanged?.Invoke(v, default));
                else
                    OpenColor("vg-prefs-skin-tone-title", profile.Appearance.SkinColor, c => SkinChanged?.Invoke(null, c));
            }));
        first.AddChild(Row("vg-prefs-skin-tone", skin));
        body.AddChild(first);

        body.AddChild(StyleColumn(editor, "vg-prefs-hair-style", HumanoidVisualLayers.Hair));
        body.AddChild(StyleColumn(editor, "vg-prefs-facial-hair-style", HumanoidVisualLayers.FacialHair));

        var eyes = Column(21);
        eyes.AddChild(SubHeading("vg-prefs-eye-color"));
        eyes.AddChild(Centred(Swatch(profile.Appearance.EyeColor), Value(Loc.GetString("vg-prefs-change"),
            () => OpenColor("vg-prefs-eye-color", profile.Appearance.EyeColor, c => EyeColorChanged?.Invoke(c)))));
        body.AddChild(eyes);
        _page.AddChild(body);
        _page.AddChild(new Control { MinSize = new Vector2(0, 8) });

        _page.AddChild(Row("vg-prefs-handicaps", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-handicaps-title", new Vector2(350, 420), FillHandicaps))));
        _page.AddChild(Row("vg-prefs-limbs", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-limbs-title", new Vector2(560, 300), FillLimbs))));
        _page.AddChild(Row("vg-prefs-organs", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-organs-title", new Vector2(400, 220), FillOrgans))));

        _page.AddChild(Row("vg-prefs-underwear", Value(Underwear(profile, vg.Underwear),
            () => OpenList("vg-prefs-underwear-title",
                Enumerable.Range(0, VgCharacterSettings.UnderwearCount).Select(i => (Underwear(profile, i), (string?) i.ToString())),
                id => ChangeSettings(s => s.Underwear = int.Parse(id!))))));
        _page.AddChild(Row("vg-prefs-backpack", Choice(vg.Backpack, "vg-prefs-backpack", v => ChangeSettings(s => s.Backpack = v))));
        _page.AddChild(Row("vg-prefs-relation", Choice(vg.Relation, "vg-prefs-relation", v => ChangeSettings(s => s.Relation = v))));
        _page.AddChild(Row("vg-prefs-flavor-text", Value(Loc.GetString("vg-prefs-set"),
            () => OpenText("vg-prefs-flavor-text-title", profile.FlavorText, text => Change(p => p.WithFlavorText(text))))));
        _page.AddChild(Row("vg-prefs-records", Value(Loc.GetString("vg-prefs-set"),
            () => OpenPopup("vg-prefs-records-title", new Vector2(350, 320), FillRecords))));
        _page.AddChild(Row("vg-prefs-bank-security", Choice(vg.BankSecurity, "vg-prefs-bank", v => ChangeSettings(s => s.BankSecurity = v))));
        _page.AddChild(Row("vg-prefs-wage-ratio", Value(vg.WageRatio.ToString(),
            () => OpenLine("vg-prefs-wage-ratio-title", vg.WageRatio.ToString(), SetWage))));
    }

    // <h3>Hair Style</h3> [the style] / [<] [>] / swatch [Change]
    private BoxContainer StyleColumn(HumanoidProfileEditor editor, string label, HumanoidVisualLayers layer)
    {
        var column = Column(21);
        column.AddChild(SubHeading(label));
        if (editor.VgStyle(layer) is not { } choice)
        {
            column.AddChild(Centred(Plain(Loc.GetString("vg-prefs-none"))));
            return column;
        }

        var none = Loc.GetString("vg-prefs-none");
        var current = choice.Current is { } marking ? Loc.GetString($"marking-{marking.MarkingId}") : none;
        var index = choice.Current is { } selected ? choice.Styles.IndexOf(selected.MarkingId) : -1;

        column.AddChild(Centred(Value(current, () => OpenList(label + "-title",
            choice.Styles.Select(id => (Loc.GetString($"marking-{id}"), (string?) id)).Prepend((none, null))!,
            id => StyleChosen?.Invoke(layer, id)))));
        column.AddChild(Centred(
            Value("<", () => StyleChosen?.Invoke(layer, choice.Styles[(Math.Max(index, 0) + choice.Styles.Count - 1) % choice.Styles.Count])),
            Value(">", () => StyleChosen?.Invoke(layer, choice.Styles[(index + 1) % choice.Styles.Count]))));
        if (choice.Current is { MarkingColors.Count: > 0 } colored)
        {
            column.AddChild(Centred(Swatch(colored.MarkingColors[0]), Value(Loc.GetString("vg-prefs-change"),
                () => OpenColor(label + "-title", colored.MarkingColors[0], c => StyleColorChanged?.Invoke(layer, c)))));
        }

        return column;
    }

    private void SetName(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || _editor is not { } editor || name.Length > editor.VgMaxNameLength)
            return;

        Change(p => p.WithName(name));
    }

    // vg13 SetJobsChoice(): a table of three columns, each job on its department's colour; left-click raises a
    // preference, right-click lowers it.
    private void FillJobs(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        body.AddChild(Centred(Plain(Loc.GetString("vg-prefs-occupation-help"), bold: true)));
        var done = Value(Loc.GetString("vg-prefs-done"), () => _popup?.Close());
        body.AddChild(Centred(done));

        // Each job with the colour of its department, heads first as SS14 orders them.
        var rows = new List<(JobPrototype Job, Color Color, bool Head)>();
        var seen = new HashSet<string>();
        var departments = _prototypes.EnumeratePrototypes<DepartmentPrototype>().Where(d => !d.EditorHidden).ToList();
        departments.Sort(DepartmentUIComparer.Instance);
        var command = departments.FirstOrDefault(d => d.ID == "Command");
        JobUIComparer.TryCreate(_prototypes, null, out var comparer);
        foreach (var department in departments.OrderBy(d => !d.Primary))
        {
            var jobs = department.Roles.Select(id => _prototypes.Index(id)).Where(j => j.SetPreference).Where(VgJob).ToList();
            if (comparer != null)
                jobs.Sort(comparer);
            foreach (var job in jobs)
            {
                if (seen.Add(job.ID))
                    rows.Add((job, department.Color, command != null && command.Roles.Contains(job.ID)));
            }
        }

        // vg13's table starts with the Captain.
        if (command != null)
            rows = rows.OrderBy(r => r.Color != command.Color).ToList();

        var table = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var limit = (rows.Count + 2) / 3;
        for (var start = 0; start < rows.Count; start += Math.Max(limit, 1))
        {
            var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
            foreach (var (job, color, head) in rows.Skip(start).Take(limit))
            {
                var priority = profile.JobPriorities.GetValueOrDefault(job.ID, JobPriority.Never);
                var allowed = _requirements.IsAllowed(job, profile, out _);

                // A job with alt_titles is a link showing the chosen title (GetPlayerAltTitle).
                Control rank;
                if (allowed && _prototypes.TryIndex<VgJobPrototype>(job.ID, out var vgJob) && vgJob.AltTitles.Count > 0)
                {
                    var chosen = vgJob.TitleOf(profile);
                    var link = Value(chosen == null ? job.LocalizedName : VgJobPrototype.TitleName(chosen),
                        () => OpenList("vg-prefs-job-title",
                            vgJob.AltTitles.Select(t => (VgJobPrototype.TitleName(t), (string?) t))
                                .Prepend((job.LocalizedName, null)),
                            title => ChangeSettings(s =>
                            {
                                if (title == null)
                                    s.JobTitles.Remove(job.ID);
                                else
                                    s.JobTitles[job.ID] = title;
                            })));
                    link.Color = Color.Transparent;
                    link.Label.FontOverride = VgNanoStyle.Font(bold: head);
                    link.Label.FontColorOverride = Color.Black;
                    link.Label.Align = Label.AlignMode.Right;
                    link.Label.ClipText = true;
                    rank = link;
                }
                else
                {
                    var label = Plain(job.LocalizedName, bold: head, color: allowed ? Color.Black : Color.Red);
                    label.Align = Label.AlignMode.Right;
                    label.ClipText = true;
                    rank = label;
                }

                rank.HorizontalExpand = true;
                rank.SizeFlagsStretchRatio = 3;

                // <a class='white'><font color=...>
                var button = Value(Loc.GetString($"vg-prefs-priority-{priority.ToString().ToLowerInvariant()}"),
                    () => SetJob(job.ID, ((int) priority + 1) % 4));
                button.Color = Color.White;
                button.Label.FontOverride = VgNanoStyle.Font(bold: true);
                button.Label.FontColorOverride = priority switch
                {
                    JobPriority.High => Color.FromHex("#6A5ACD"),
                    JobPriority.Medium => Color.Green,
                    JobPriority.Low => Color.Orange,
                    _ => Color.Red,
                };
                button.Margin = new Thickness(6, 1, 2, 1);
                button.Disabled = !allowed;
                button.OnKeyBindDown += args =>
                {
                    if (args.Function != EngineKeyFunctions.UIRightClick || button.Disabled)
                        return;

                    SetJob(job.ID, ((int) priority + 3) % 4);
                    args.Handle();
                };

                column.AddChild(new PanelContainer
                {
                    PanelOverride = new StyleBoxFlat { BackgroundColor = color },
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = LayoutOrientation.Horizontal,
                            Children =
                            {
                                rank,
                                new Control { HorizontalExpand = true, SizeFlagsStretchRatio = 2, Children = { button } },
                            },
                        },
                    },
                });
                button.HorizontalAlignment = HAlignment.Left;
            }

            table.AddChild(column);
        }

        body.AddChild(table);
        body.AddChild(new Control { MinSize = new Vector2(0, 12) });

        var overflow = profile.PreferenceUnavailable == PreferenceUnavailableMode.SpawnAsOverflow;
        body.AddChild(Centred(Value(Loc.GetString(overflow ? "vg-prefs-be-assistant" : "vg-prefs-return-to-lobby"),
            () => Change(p => p.WithPreferenceUnavailable(overflow
                ? PreferenceUnavailableMode.StayInLobby
                : PreferenceUnavailableMode.SpawnAsOverflow)))));
        body.AddChild(Centred(Value(Loc.GetString("vg-prefs-jobs-reset"), () => Change(p =>
        {
            foreach (var (job, _, _) in rows)
            {
                p = p.WithJobPriority(job.ID, JobPriority.Never);
            }

            return p;
        }))));
    }

    // vg13's job list: SS14's own jobs are not offered (docs/_VG/port-decisions.md). The AI and cyborgs stay SS14's.
    private bool VgJob(JobPrototype job)
    {
        return _prototypes.HasIndex<VgJobPrototype>(job.ID) || job.ID is "StationAi" or "Borg";
    }

    private void SetJob(ProtoId<JobPrototype> job, int priority)
    {
        Change(p => p.WithJobPriority(job, (JobPriority) priority));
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

    // vg13 SetDisabilities().
    private void FillHandicaps(BoxContainer body)
    {
        if (_editor?.Profile is not { } profile)
            return;

        foreach (var flag in Enum.GetValues<VgDisability>().Where(f => f != VgDisability.None))
        {
            if (flag == VgDisability.Obese && profile.Species != "Human")
            {
                body.AddChild(Plain(Loc.GetString("vg-prefs-cannot-be-fat")));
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
            body.AddChild(Plain(text.Length <= 40 ? text : text[..36] + "..."));
        }
    }

    /// <summary>A pop-up that is filled again whenever the profile changes.</summary>
    private void OpenPopup(string title, Vector2 size, Action<BoxContainer> fill)
    {
        _popup?.Close();

        var window = new VgBrowserWindow { Title = Loc.GetString(title), MinSize = size, SetSize = size };
        var body = window.Contents;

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

    // BYOND's input() lists.
    private static void OpenList(string title, IEnumerable<(string Name, string? Id)> entries, Action<string?> chosen)
    {
        var window = new VgBrowserWindow { Title = Loc.GetString(title), MinSize = new Vector2(280, 420), SetSize = new Vector2(280, 420) };
        foreach (var (name, id) in entries)
        {
            var button = Value(name, () =>
            {
                window.Close();
                chosen(id);
            });
            button.HorizontalExpand = true;
            window.Contents.AddChild(button);
        }

        window.OpenCentered();
    }

    private static void OpenColor(string title, Color color, Action<Color> chosen)
    {
        var selector = new ColorSelectorSliders { Color = color, MinSize = new Vector2(320, 0) };
        OpenConfirm(title, selector, () => chosen(selector.Color), new Vector2(380, 300));
    }

    private static void OpenSlider(string title, float value, Action<float> chosen)
    {
        var slider = new Slider { MinValue = 0, MaxValue = 100, Value = value, MinWidth = 240 };
        OpenConfirm(title, slider, () => chosen(slider.Value), new Vector2(320, 130));
    }

    private static void OpenLine(string title, string text, Action<string> chosen)
    {
        var edit = new LineEdit { Text = text, MinWidth = 260 };
        var window = OpenConfirm(title, edit, () => chosen(edit.Text), new Vector2(320, 130));
        edit.OnTextEntered += args =>
        {
            chosen(args.Text);
            window.Close();
        };
        edit.GrabKeyboardFocus();
    }

    private static void OpenText(string title, string text, Action<string> chosen)
    {
        var edit = new TextEdit { MinSize = new Vector2(380, 220), VerticalExpand = true };
        edit.TextRope = new Rope.Leaf(text);
        OpenConfirm(title, edit, () => chosen(Rope.Collapse(edit.TextRope)), new Vector2(440, 340));
    }

    private static VgBrowserWindow OpenConfirm(string title, Control content, Action confirm, Vector2 size)
    {
        var window = new VgBrowserWindow { Title = Loc.GetString(title), MinSize = size, SetSize = size };
        var ok = Link("vg-prefs-done");
        ok.HorizontalAlignment = HAlignment.Center;
        ok.Margin = new Thickness(0, 8, 0, 0);
        ok.OnPressed += _ =>
        {
            confirm();
            window.Close();
        };
        window.Contents.AddChild(content);
        window.Contents.AddChild(ok);
        window.OpenCentered();
        return window;
    }

    private VgNanoButton Choice<T>(T current, string prefix, Action<T> chosen) where T : struct, Enum
    {
        string Name(T value) => Loc.GetString($"{prefix}-{value.ToString().ToLowerInvariant()}");

        return Value(Name(current), () => OpenList(prefix + "-title",
            Enum.GetValues<T>().Select(v => (Name(v), (string?) v.ToString())),
            id => chosen(Enum.Parse<T>(id!))));
    }

    // <h2>
    private void Heading(string text, bool centred = false)
    {
        var label = Plain(Loc.GetString(text), bold: true, px: 16, color: VgNanoStyle.Heading);
        label.Margin = new Thickness(0, 10, 0, 6);
        if (centred)
            label.HorizontalAlignment = HAlignment.Center;
        _page.AddChild(label);
    }

    // <h3>
    private static Label SubHeading(string text)
    {
        var label = Plain(Loc.GetString(text), bold: true, px: 14, color: VgNanoStyle.Heading);
        label.HorizontalAlignment = HAlignment.Center;
        label.Margin = new Thickness(0, 0, 0, 6);
        return label;
    }

    private static Label Plain(string text, bool bold = false, int px = 0, Color? color = null)
    {
        return new Label
        {
            Text = text,
            FontOverride = VgNanoStyle.Font(px, bold),
            FontColorOverride = color ?? VgNanoStyle.Text,
            VAlign = Label.VAlignMode.Center,
        };
    }

    // <b>label</b> <a>value</a><br>
    private static BoxContainer Row(string label, Control value, bool localized = false)
    {
        var name = Plain(localized ? label : Loc.GetString(label), bold: true);
        name.Margin = new Thickness(0, 0, 6, 2);
        return new BoxContainer { Orientation = LayoutOrientation.Horizontal, Children = { name, value } };
    }

    private static BoxContainer Line(params Control[] controls)
    {
        var line = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
        foreach (var control in controls)
        {
            line.AddChild(control);
        }

        return line;
    }

    private static BoxContainer Column(int percent)
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SizeFlagsStretchRatio = percent,
        };
    }

    private static VgNanoButton Link(string text)
    {
        var button = new VgNanoButton();
        button.Label.Text = Loc.GetString(text);
        return button;
    }

    private static VgNanoButton Value(string text, Action pressed)
    {
        var button = new VgNanoButton();
        button.Label.Text = text;
        button.OnPressed += _ => pressed();
        return button;
    }

    private static VgNanoButton Toggle(string label, bool value, Action pressed)
    {
        return Value(Loc.GetString(label, ("value", Loc.GetString(value ? "vg-prefs-yes" : "vg-prefs-no"))), pressed);
    }

    // <span style='border:1px solid #161616; background-color: #rrggbb;'>&nbsp;&nbsp;&nbsp;</span>
    private static Control Swatch(Color color)
    {
        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color.WithAlpha(1f),
                BorderColor = VgNanoStyle.LinkBorder,
                BorderThickness = new Thickness(1),
            },
            MinSize = new Vector2(18, 16),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 4, 2),
        };
    }

    private static BoxContainer Centred(params Control[] controls)
    {
        var box = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            SeparationOverride = 4,
        };
        foreach (var control in controls)
        {
            box.AddChild(control);
        }

        return box;
    }

    private static VgNanoButton AddTab(BoxContainer tabs, string name, Action pressed)
    {
        var button = Link(name);
        button.OnPressed += _ => pressed();
        tabs.AddChild(button);
        return button;
    }

    private static ProfilePreviewSpriteView Preview(Direction direction)
    {
        return new ProfilePreviewSpriteView
        {
            Scale = new Vector2(2, 2),
            OverrideDirection = direction,
            SetSize = new Vector2(64, 64),
        };
    }
}
