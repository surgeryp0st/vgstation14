using Content.Server._VG.DoAfter;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VG.Tools;

/// <summary>
///     vg13's tool checks and timed tool use for code that builds and takes things apart: is_wrench() and friends,
///     playtoolsound(), and a welder's do_weld() (lit, with the fuel, after the time).
/// </summary>
public sealed class VgToolUseSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private VgDoAfterSystem _vgDoAfter = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public static readonly string Wrench = "Anchoring";
    public static readonly string Crowbar = "Prying";
    public static readonly string Screwdriver = "Screwing";
    public static readonly string Wirecutter = "Cutting";
    public static readonly string Welder = "Welding";

    public static readonly SoundSpecifier WelderSound = new SoundPathSpecifier("/Audio/_VG/Items/welder.ogg");
    public static readonly SoundSpecifier DeconstructSound = new SoundPathSpecifier("/Audio/_VG/Items/deconstruct.ogg");

    public bool Is(EntityUid used, string quality)
    {
        return TryComp<ToolComponent>(used, out var tool) && _tools.HasQuality(used, quality, tool);
    }

    /// <summary>vg13 playtoolsound(): the tool's own use sound.</summary>
    public void Sound(EntityUid used, EntityUid user)
    {
        if (TryComp<ToolComponent>(used, out var tool))
            _tools.PlayToolSound(used, tool, user);
    }

    public void Sound(SoundSpecifier sound, EntityUid at)
    {
        _audio.PlayPvs(sound, at);
    }

    /// <summary>A welder that is lit and has <paramref name="fuel"/> units (vg13 isOn() and get_fuel()).</summary>
    public bool Lit(EntityUid welder, int fuel = 1)
    {
        return Is(welder, Welder) && _toggle.IsActivated(welder) && Fuel(welder) >= fuel;
    }

    public FixedPoint2 Fuel(EntityUid welder)
    {
        if (!TryComp<WelderComponent>(welder, out var comp) ||
            !_solutions.TryGetSolution(welder, comp.FuelSolutionName, out _, out var solution))
            return 0;
        return solution.GetTotalPrototypeQuantity(comp.FuelReagent);
    }

    /// <summary>vg13 remove_fuel().</summary>
    public bool UseFuel(EntityUid welder, int units)
    {
        if (units <= 0)
            return true;
        if (!TryComp<WelderComponent>(welder, out var comp))
        {
            Log.Error($"{ToPrettyString(welder)} welds but isn't a welder.");
            return false;
        }

        if (!_solutions.TryGetSolution(welder, comp.FuelSolutionName, out var soln, out var solution) ||
            solution.GetTotalPrototypeQuantity(comp.FuelReagent) < units)
            return false;

        _solutions.RemoveReagent(soln.Value, comp.FuelReagent, FixedPoint2.New(units));
        return true;
    }

    /// <summary>
    ///     vg13 do_after(user, target, time) with a tool: the time is divided by the tool's speed, and
    ///     <paramref name="check"/> is asked again before <paramref name="done"/> runs.
    /// </summary>
    public bool Use(EntityUid user, EntityUid used, EntityUid target, float seconds, Func<bool> check, Action done,
        int fuel = 0,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        var speed = CompOrNull<ToolComponent>(used)?.SpeedModifier ?? 1f;
        if (speed <= 0)
            speed = 1f;
        return _vgDoAfter.Start(user, seconds / speed, target, () =>
            {
                if (!Exists(target) || !check())
                    return;
                if (fuel > 0 && !UseFuel(used, fuel))
                    return;
                done();
            },
            used: used,
            key: $"VgToolUse:{line}");
    }

    /// <summary>vg13 visible_message(others, self) with the user and the thing worked on.</summary>
    public void Say(EntityUid user, EntityUid target, string id, params (string, object)[] args)
    {
        var all = new List<(string, object)>(args) { ("user", user), ("target", target) };
        _vgPopup.Visible(user, Loc.GetString(id, all.ToArray()), Loc.GetString($"{id}-self", all.ToArray()), null);
    }
}
