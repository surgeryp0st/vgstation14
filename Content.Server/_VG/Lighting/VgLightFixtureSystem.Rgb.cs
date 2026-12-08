// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Administration;
using Content.Server.Stack;
using Content.Shared._VG.Lighting;
using Content.Shared.Light.Components;
using Content.Shared.Stacks;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Lighting;

/// <summary>vg13's "RGB gamer lights": wired glass in a fixture lets a multitool program its light; a crowbar takes it
/// back out.</summary>
public sealed partial class VgLightFixtureSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private SharedPointLightSystem _pointLights = default!;
    [Dependency] private Content.Shared.Interaction.SharedInteractionSystem _interaction = default!;

    private const string PulsingQuality = "Pulsing";
    private const string PryingQuality = "Prying";
    private static readonly ProtoId<StackPrototype> WiredGlass = "VgWiredGlass";

    /// <summary>vg13's light_colors.</summary>
    public static readonly (string Name, Color Color)[] LightColors =
    [
        ("default", Color.FromHex("#FFF5E0")),
        ("default (HE)", Color.FromHex("#F0FAFA")),
        ("red", Color.FromHex("#FA8282")),
        ("green", Color.FromHex("#64C864")),
        ("blue", Color.FromHex("#6496FA")),
        ("cyan", Color.FromHex("#7DE1E1")),
        ("pink", Color.FromHex("#E17DE1")),
        ("yellow", Color.FromHex("#E1E17D")),
        ("brown", Color.FromHex("#966432")),
        ("orange", Color.FromHex("#FA9632")),
        ("purple", Color.FromHex("#99149B")),
        ("fire", Color.FromHex("#FAA019")),
        ("flare", Color.FromHex("#FA644B")),
        ("slime", Color.FromHex("#AFC84B")),
    ];

    /// <summary>vg13 attackby(): multitool, wired glass and crowbar, before anything else.</summary>
    private bool TryRgb(Entity<VgLightFixtureComponent> ent, EntityUid used, EntityUid user, EntityUid? bulb)
    {
        if (_tools.HasQuality(used, PulsingQuality))
        {
            if (!ent.Comp.RgbUpgrade)
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-rgb-nothing", ("tool", used), ("fixture", ent.Owner)), null);
                return true;
            }
            if (bulb is not { } b || !TryComp(b, out LightBulbComponent? comp))
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-fixture-no-light", ("fitting", Fitting(ent))), null);
                return true;
            }
            OpenProgram(ent, (b, comp), user);
            return true;
        }

        if (TryComp(used, out StackComponent? stack) && stack.StackTypeId == WiredGlass)
        {
            if (ent.Comp.RgbUpgrade)
            {
                _vgPopup.Self(user, Loc.GetString("vg-light-rgb-already"), null);
                return true;
            }
            if (!_stacks.TryUse((used, stack), 1))
                return true;
            ent.Comp.RgbUpgrade = true;
            _vgPopup.Self(user, Loc.GetString("vg-light-rgb-insert", ("item", used), ("fixture", ent.Owner)), null);
            return true;
        }

        if (ent.Comp.RgbUpgrade && _tools.HasQuality(used, PryingQuality))
        {
            if (TryComp(used, out Content.Shared.Tools.Components.ToolComponent? tool))
                _tools.PlayToolSound(used, tool, user);
            _vgPopup.Visible(user, Loc.GetString("vg-light-rgb-remove-others", ("user", user), ("fixture", ent.Owner)),
                Loc.GetString("vg-light-rgb-remove", ("fixture", ent.Owner)), null);
            ent.Comp.RgbUpgrade = false;
            if (bulb is { } b && TryComp(b, out LightBulbComponent? comp) && Initial(b) is { } initial)
            {
                _bulbs.SetColor(b, initial.Color, comp);
                Refresh(ent, comp);
            }
            _stacks.SpawnMultipleNextToOrDrop(WiredGlass, 1, ent);
            return true;
        }
        return false;
    }

    /// <summary>vg13's three alerts in one: colour (a name from light_colors or #rrggbb), power and range, each no more
    /// than the light's own; a blank keeps what it is.</summary>
    private void OpenProgram(Entity<VgLightFixtureComponent> ent, Entity<LightBulbComponent> bulb, EntityUid user)
    {
        if (!TryComp(user, out ActorComponent? actor) || Initial(bulb) is not { } initial)
            return;
        var colours = string.Join(", ", Array.ConvertAll(LightColors, c => c.Name));
        _dialog.OpenDialog<string, string, string>(actor.PlayerSession, Loc.GetString("vg-light-rgb-title"),
            Loc.GetString("vg-light-rgb-color", ("colors", colours)),
            Loc.GetString("vg-light-rgb-power", ("max", initial.LightEnergy)),
            Loc.GetString("vg-light-rgb-range", ("max", initial.LightRadius)),
            (colour, power, range) =>
            {
                if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(bulb) || _fixtures.GetBulb(ent) != bulb.Owner
                    || !ent.Comp.RgbUpgrade || !_interaction.InRangeUnobstructed(user, ent.Owner))
                    return;
                if (ParseColor(colour) is { } c)
                    _bulbs.SetColor(bulb, c, bulb.Comp);
                if (float.TryParse(power, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p))
                    bulb.Comp.LightEnergy = Math.Clamp(p, 0f, initial.LightEnergy);
                if (float.TryParse(range, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r))
                    bulb.Comp.LightRadius = Math.Clamp(r, 0f, initial.LightRadius);
                Dirty(bulb);
                Refresh(ent, bulb.Comp);
            });
    }

    public static Color? ParseColor(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return null;
        foreach (var (name, colour) in LightColors)
        {
            if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
                return colour;
        }
        return Color.TryFromHex(text.StartsWith('#') ? text : "#" + text, out var parsed) ? parsed.WithAlpha(1f) : null;
    }

    /// <summary>vg13 initial(): the light as its prototype made it.</summary>
    private LightBulbComponent? Initial(EntityUid bulb) =>
        MetaData(bulb).EntityPrototype is { } proto
        && proto.TryGetComponent(out LightBulbComponent? comp, EntityManager.ComponentFactory) ? comp : null;

    /// <summary>vg13 update(): a lit fixture shows the light's new settings at once.</summary>
    private void Refresh(EntityUid fixture, LightBulbComponent bulb)
    {
        if (!Lit(fixture) || !_pointLights.TryGetLight(fixture, out var light))
            return;
        _pointLights.SetColor(fixture, bulb.Color, light);
        _pointLights.SetEnergy(fixture, bulb.LightEnergy, light);
        _pointLights.SetRadius(fixture, bulb.LightRadius, light);
    }
}
